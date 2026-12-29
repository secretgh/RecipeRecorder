using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeRecorder.Application.Services;
using RecipeRecorder.Application.Sync;
using RecipeRecorder.Domain;
using RecipeRecorder.Domain.Interfaces;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Local;

/// <summary>
/// One sync operation, working against one database context. The rules:
/// <list type="bullet">
/// <item>A <see cref="SyncLink"/> says a phone item and a server item are the same thing, and stores the
/// content hash of each side at the last sync.</item>
/// <item>A side "changed" if its current hash differs from the stored one.</item>
/// <item>Only one side changed: the change moves across. Both changed and they differ: a conflict for the user.</item>
/// <item>No link but the same name on both sides: identical content is linked silently, different content is a
/// "possible duplicate" the user decides on.</item>
/// <item>Items downloaded from the server keep the server id on the phone. Items created on the phone get ids
/// from <see cref="LocalIds.Start"/> up.</item>
/// </list>
/// </summary>
internal sealed class SyncSession
{
    private enum Cmp { InSync, PhoneChanged, ServerChanged, Conflict, Converged }

    private readonly LocalDbContext _ctx;
    private readonly RecipeAPIService _localRecipes;
    private readonly RecipeBookAPIService _localBooks;
    private readonly IIngredientRepo _ingredients;
    private readonly IRemoteServer _remote;

    public SyncSession(IServiceProvider sp, IRemoteServer remote)
    {
        _ctx = sp.GetRequiredService<LocalDbContext>();
        _localRecipes = sp.GetRequiredService<RecipeAPIService>();
        _localBooks = sp.GetRequiredService<RecipeBookAPIService>();
        _ingredients = sp.GetRequiredService<IIngredientRepo>();
        _remote = remote;
    }

    // ------------------------------------------------------------------ helpers

    private static bool SameName(string? a, string? b) =>
        string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

    private static Cmp Compare(SyncLink link, string localHash, string serverHash)
    {
        var phoneChanged = localHash != link.LocalHash;
        var serverChanged = serverHash != link.ServerHash;
        if (!phoneChanged && !serverChanged) return Cmp.InSync;
        if (phoneChanged && !serverChanged) return Cmp.PhoneChanged;
        if (!phoneChanged) return Cmp.ServerChanged;
        return localHash == serverHash ? Cmp.Converged : Cmp.Conflict;
    }

    private Task<List<SyncLink>> LoadLinksAsync(SyncEntityType type) =>
        _ctx.SyncLinks.Where(l => l.EntityType == type).ToListAsync();

    private async Task<SyncLink> AddLinkAsync(SyncEntityType type, int localId, int serverId)
    {
        var link = new SyncLink { EntityType = type, LocalId = localId, ServerId = serverId, LastSyncedUtc = DateTime.UtcNow };
        _ctx.SyncLinks.Add(link);
        await _ctx.SaveChangesAsync();
        return link;
    }

    private async Task RemoveLinkAsync(SyncLink link)
    {
        _ctx.SyncLinks.Remove(link);
        await _ctx.SaveChangesAsync();
    }

    private async Task RebaseRecipeAsync(SyncLink link)
    {
        var local = await _localRecipes.GetByIdAsync(link.LocalId);
        var server = await _remote.Recipes.GetByIdAsync(link.ServerId);
        if (local == null || server == null) return;

        link.LocalHash = ContentHasher.Hash(local);
        link.ServerHash = ContentHasher.Hash(server);
        link.LastSyncedUtc = DateTime.UtcNow;
        await _ctx.SaveChangesAsync();
    }

    private async Task RebaseBookAsync(SyncLink link)
    {
        var local = await _localBooks.GetByIdAsync(link.LocalId);
        var server = await _remote.Books.GetByIdAsync(link.ServerId);
        if (local == null || server == null) return;

        var (toShared, fromServer) = await RecipeIdMapsAsync();
        link.LocalHash = ContentHasher.Hash(local, toShared);
        link.ServerHash = ContentHasher.Hash(server, fromServer);
        link.LastSyncedUtc = DateTime.UtcNow;
        await _ctx.SaveChangesAsync();
    }

    /// <summary>Local recipe id to server id, and a check that a server recipe id exists on the phone.</summary>
    private async Task<(Func<int, int?> localToShared, Func<int, int?> serverToShared)> RecipeIdMapsAsync()
    {
        var links = await LoadLinksAsync(SyncEntityType.Recipe);
        var byLocal = links.ToDictionary(l => l.LocalId, l => l.ServerId);
        var serverIds = links.Select(l => l.ServerId).ToHashSet();
        return (id => byLocal.TryGetValue(id, out var s) ? s : null,
                id => serverIds.Contains(id) ? id : null);
    }

    /// <summary>Creates a phone recipe that keeps the server's id.</summary>
    private async Task<int> CreateLocalRecipeAsync(RecipeDto dto, int id)
    {
        var recipe = new Recipe(dto.RecipeName, dto.RecipeDesc);
        foreach (var ri in dto.Ingredients)
        {
            var ingredient = await _ingredients.GetOrCreateAsync(ri.Ingredient.IngredientName);
            recipe.AddIngredient(new RecipeIngredient(ingredient, ri.Quantity, ri.QuantityDesc, ri.IngredientNameModifier));
        }
        foreach (var rs in dto.Steps) recipe.AddStep(new RecipeStep(rs.Instruction, rs.SubText));
        foreach (var rt in dto.Tags) recipe.AddTag(new RecipeTag(rt.Tag));

        _ctx.Recipes.Add(recipe);
        _ctx.Entry(recipe).Property(r => r.Id).CurrentValue = id;
        await _ctx.SaveChangesAsync();
        return recipe.Id;
    }

    /// <summary>Creates a phone book that keeps the server's id. Recipe ids must already be phone ids.</summary>
    private async Task<int> CreateLocalBookAsync(RecipeBookDto dto, int id)
    {
        var book = new RecipeBook(dto.Name, dto.Description, dto.CoverColor);
        book.SetTags(dto.Tags);
        book.SetTagRules(dto.UseLiveTagRules, dto.RequireAllTags);
        book.SetRecipeEntries(dto.IncludedRecipeIds, dto.ExcludedRecipeIds);

        _ctx.RecipeBooks.Add(book);
        _ctx.Entry(book).Property(b => b.Id).CurrentValue = id;
        await _ctx.SaveChangesAsync();
        return book.Id;
    }

    private static RecipeDto WithName(RecipeDto dto, string name) => new()
    {
        Id = dto.Id, RecipeName = name, RecipeDesc = dto.RecipeDesc,
        Ingredients = dto.Ingredients, Steps = dto.Steps, Tags = dto.Tags
    };

    private static string ValidName(string? name) =>
        string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A new name is required.") : name.Trim();

    // ------------------------------------------------------------------ overview

    public async Task<SyncOverview> GetOverviewAsync()
    {
        var overview = new SyncOverview();

        List<RecipeDto>? serverRecipes = null;
        List<RecipeBookDto>? serverBooks = null;
        try
        {
            serverRecipes = await _remote.Recipes.GetAllAsync();
            serverBooks = await _remote.Books.GetAllAsync();
        }
        catch (Exception ex)
        {
            overview.ServerError = ex.Message;
        }

        var localRecipes = await _localRecipes.GetAllAsync();
        var recipeLinks = await LoadLinksAsync(SyncEntityType.Recipe);
        overview.Recipes = BuildRecipeRows(localRecipes, serverRecipes, recipeLinks);

        var localBooks = await _localBooks.GetAllAsync();
        var bookLinks = await LoadLinksAsync(SyncEntityType.Book);
        var (toShared, fromServer) = await RecipeIdMapsAsync();
        overview.Books = BuildBookRows(localBooks, serverBooks, bookLinks, toShared, fromServer);
        return overview;
    }

    private static List<SyncItem> BuildRecipeRows(List<RecipeDto> local, List<RecipeDto>? server, List<SyncLink> links)
    {
        var rows = new List<SyncItem>();
        var serverById = server?.ToDictionary(r => r.Id) ?? new Dictionary<int, RecipeDto>();
        var linkByLocal = links.ToDictionary(l => l.LocalId);
        var linkedServerIds = links.Select(l => l.ServerId).ToHashSet();
        var used = new HashSet<int>();

        foreach (var l in local.OrderBy(r => r.RecipeName, StringComparer.OrdinalIgnoreCase))
        {
            var row = new SyncItem { LocalId = l.Id, Name = l.RecipeName };
            var localHash = ContentHasher.Hash(l);

            if (linkByLocal.TryGetValue(l.Id, out var link))
            {
                if (server == null)
                {
                    row.ServerId = link.ServerId;
                    row.Status = localHash != link.LocalHash ? SyncStatus.PhoneChanged : SyncStatus.InSync;
                }
                else if (serverById.TryGetValue(link.ServerId, out var sv))
                {
                    row.ServerId = sv.Id;
                    used.Add(sv.Id);
                    row.Status = Compare(link, localHash, ContentHasher.Hash(sv)) switch
                    {
                        Cmp.InSync or Cmp.Converged => SyncStatus.InSync,
                        Cmp.PhoneChanged => SyncStatus.PhoneChanged,
                        Cmp.ServerChanged => SyncStatus.ServerChanged,
                        _ => SyncStatus.Conflict
                    };
                }
                else
                {
                    row.Status = SyncStatus.NotOnServer;
                    row.Detail = "Deleted on the server";
                }
            }
            else
            {
                var dup = server?.FirstOrDefault(s => !linkedServerIds.Contains(s.Id) && !used.Contains(s.Id) && SameName(s.RecipeName, l.RecipeName));
                if (dup != null)
                {
                    row.ServerId = dup.Id;
                    used.Add(dup.Id);
                    row.Status = SyncStatus.PossibleDuplicate;
                    row.Detail = ContentHasher.Hash(dup) == localHash ? "Same name and same content" : "Same name, different content";
                }
                else row.Status = SyncStatus.NotOnServer;
            }
            rows.Add(row);
        }

        foreach (var s in (server ?? new()).Where(s => !used.Contains(s.Id)).OrderBy(r => r.RecipeName, StringComparer.OrdinalIgnoreCase))
            rows.Add(new SyncItem { ServerId = s.Id, Name = s.RecipeName, Status = SyncStatus.NotOnPhone });

        return rows;
    }

    private static List<SyncItem> BuildBookRows(List<RecipeBookDto> local, List<RecipeBookDto>? server, List<SyncLink> links,
                                                Func<int, int?> toShared, Func<int, int?> fromServer)
    {
        var rows = new List<SyncItem>();
        var serverById = server?.ToDictionary(b => b.Id) ?? new Dictionary<int, RecipeBookDto>();
        var linkByLocal = links.ToDictionary(l => l.LocalId);
        var linkedServerIds = links.Select(l => l.ServerId).ToHashSet();
        var used = new HashSet<int>();

        foreach (var l in local.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase))
        {
            var row = new SyncItem { LocalId = l.Id, Name = l.Name };
            var localHash = ContentHasher.Hash(l, toShared);

            if (linkByLocal.TryGetValue(l.Id, out var link))
            {
                if (server == null)
                {
                    row.ServerId = link.ServerId;
                    row.Status = localHash != link.LocalHash ? SyncStatus.PhoneChanged : SyncStatus.InSync;
                }
                else if (serverById.TryGetValue(link.ServerId, out var sv))
                {
                    row.ServerId = sv.Id;
                    used.Add(sv.Id);
                    row.Status = Compare(link, localHash, ContentHasher.Hash(sv, fromServer)) switch
                    {
                        Cmp.InSync or Cmp.Converged => SyncStatus.InSync,
                        Cmp.PhoneChanged => SyncStatus.PhoneChanged,
                        Cmp.ServerChanged => SyncStatus.ServerChanged,
                        _ => SyncStatus.Conflict
                    };
                }
                else
                {
                    row.Status = SyncStatus.NotOnServer;
                    row.Detail = "Deleted on the server";
                }
            }
            else
            {
                var dup = server?.FirstOrDefault(s => !linkedServerIds.Contains(s.Id) && !used.Contains(s.Id) && SameName(s.Name, l.Name));
                if (dup != null)
                {
                    row.ServerId = dup.Id;
                    used.Add(dup.Id);
                    row.Status = SyncStatus.PossibleDuplicate;
                    row.Detail = ContentHasher.Hash(dup, fromServer) == localHash ? "Same name and same content" : "Same name, different content";
                }
                else row.Status = SyncStatus.NotOnServer;
            }
            rows.Add(row);
        }

        foreach (var s in (server ?? new()).Where(s => !used.Contains(s.Id)).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase))
            rows.Add(new SyncItem { ServerId = s.Id, Name = s.Name, Status = SyncStatus.NotOnPhone });

        return rows;
    }

    // ------------------------------------------------------------------ recipes: download

    public async Task<SyncResult> DownloadRecipesAsync(List<int> serverIds)
    {
        var result = new SyncResult();
        var server = (await _remote.Recipes.GetAllAsync()).ToDictionary(r => r.Id);
        var local = (await _localRecipes.GetAllAsync()).ToDictionary(r => r.Id);
        var links = await LoadLinksAsync(SyncEntityType.Recipe);

        foreach (var sid in serverIds.Distinct())
        {
            try
            {
                if (!server.TryGetValue(sid, out var sv))
                {
                    result.Errors.Add($"Server recipe {sid} no longer exists.");
                    continue;
                }
                await DownloadOneAsync(sv, server, local, links, result);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Could not download recipe {sid}: {ex.Message}");
            }
        }
        return result;
    }

    private async Task DownloadOneAsync(RecipeDto sv, Dictionary<int, RecipeDto> server, Dictionary<int, RecipeDto> local,
                                        List<SyncLink> links, SyncResult result)
    {
        var link = links.FirstOrDefault(l => l.ServerId == sv.Id);
        RecipeDto? lv = null;
        if (link != null && !local.TryGetValue(link.LocalId, out lv))
        {
            // The phone copy was deleted. Forget the link so the server recipe counts as new again.
            links.Remove(link);
            await RemoveLinkAsync(link);
            link = null;
        }

        if (link != null && lv != null)
        {
            switch (Compare(link, ContentHasher.Hash(lv), ContentHasher.Hash(sv)))
            {
                case Cmp.InSync:
                    result.Skipped++;
                    break;
                case Cmp.PhoneChanged:
                    result.Skipped++;
                    result.Messages.Add($"\"{lv.RecipeName}\" has changes on the phone. Upload it to send them.");
                    break;
                case Cmp.ServerChanged:
                    await _localRecipes.UpdateAsync(lv.Id, sv);
                    local[lv.Id] = (await _localRecipes.GetByIdAsync(lv.Id))!;
                    await RebaseRecipeAsync(link);
                    result.Updated++;
                    break;
                case Cmp.Converged:
                    await RebaseRecipeAsync(link);
                    result.Skipped++;
                    break;
                default:
                    result.RecipeConflicts.Add(new RecipeConflict
                    {
                        Kind = ConflictKind.Changed, Direction = SyncDirection.Download,
                        LocalId = lv.Id, ServerId = sv.Id, Local = lv, Server = sv
                    });
                    break;
            }
            return;
        }

        var linkedLocal = links.Select(l => l.LocalId).ToHashSet();
        var dup = local.Values.FirstOrDefault(r => !linkedLocal.Contains(r.Id) && SameName(r.RecipeName, sv.RecipeName));
        if (dup != null)
        {
            if (ContentHasher.Hash(dup) == ContentHasher.Hash(sv))
            {
                var newLink = await AddLinkAsync(SyncEntityType.Recipe, dup.Id, sv.Id);
                links.Add(newLink);
                await RebaseRecipeAsync(newLink);
                result.Messages.Add($"\"{dup.RecipeName}\" was already on the phone with the same content. Linked it.");
                result.Skipped++;
            }
            else
            {
                result.RecipeConflicts.Add(new RecipeConflict
                {
                    Kind = ConflictKind.PossibleDuplicate, Direction = SyncDirection.Download,
                    LocalId = dup.Id, ServerId = sv.Id, Local = dup, Server = sv
                });
            }
            return;
        }

        if (local.ContainsKey(sv.Id))
        {
            result.Errors.Add($"Phone id {sv.Id} is already used by another recipe, so \"{sv.RecipeName}\" was not downloaded.");
            return;
        }

        var newId = await CreateLocalRecipeAsync(sv, sv.Id);
        var created = await AddLinkAsync(SyncEntityType.Recipe, newId, sv.Id);
        links.Add(created);
        local[newId] = (await _localRecipes.GetByIdAsync(newId))!;
        await RebaseRecipeAsync(created);
        result.Created++;
    }

    // ------------------------------------------------------------------ recipes: upload

    public async Task<SyncResult> UploadRecipesAsync(List<int> localIds)
    {
        var result = new SyncResult();
        var server = (await _remote.Recipes.GetAllAsync()).ToDictionary(r => r.Id);
        var local = (await _localRecipes.GetAllAsync()).ToDictionary(r => r.Id);
        var links = await LoadLinksAsync(SyncEntityType.Recipe);

        foreach (var lid in localIds.Distinct())
        {
            try
            {
                if (!local.TryGetValue(lid, out var lv))
                {
                    result.Errors.Add($"Phone recipe {lid} no longer exists.");
                    continue;
                }
                await UploadOneAsync(lv, server, local, links, result);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Could not upload recipe {lid}: {ex.Message}");
            }
        }
        return result;
    }

    private async Task UploadOneAsync(RecipeDto lv, Dictionary<int, RecipeDto> server, Dictionary<int, RecipeDto> local,
                                      List<SyncLink> links, SyncResult result)
    {
        var link = links.FirstOrDefault(l => l.LocalId == lv.Id);
        RecipeDto? sv = null;
        if (link != null && !server.TryGetValue(link.ServerId, out sv))
        {
            links.Remove(link);
            await RemoveLinkAsync(link);
            link = null;
            result.Messages.Add($"\"{lv.RecipeName}\" was deleted on the server. Uploading it again as a new recipe.");
        }

        if (link != null && sv != null)
        {
            switch (Compare(link, ContentHasher.Hash(lv), ContentHasher.Hash(sv)))
            {
                case Cmp.InSync:
                    result.Skipped++;
                    break;
                case Cmp.ServerChanged:
                    result.Skipped++;
                    result.Messages.Add($"\"{lv.RecipeName}\" has changes on the server. Download it to get them.");
                    break;
                case Cmp.PhoneChanged:
                    if (!await _remote.Recipes.UpdateAsync(link.ServerId, lv))
                        throw new InvalidOperationException("The server did not accept the update.");
                    server[link.ServerId] = (await _remote.Recipes.GetByIdAsync(link.ServerId))!;
                    await RebaseRecipeAsync(link);
                    result.Updated++;
                    break;
                case Cmp.Converged:
                    await RebaseRecipeAsync(link);
                    result.Skipped++;
                    break;
                default:
                    result.RecipeConflicts.Add(new RecipeConflict
                    {
                        Kind = ConflictKind.Changed, Direction = SyncDirection.Upload,
                        LocalId = lv.Id, ServerId = sv.Id, Local = lv, Server = sv
                    });
                    break;
            }
            return;
        }

        var linkedServer = links.Select(l => l.ServerId).ToHashSet();
        var dup = server.Values.FirstOrDefault(s => !linkedServer.Contains(s.Id) && SameName(s.RecipeName, lv.RecipeName));
        if (dup != null)
        {
            if (ContentHasher.Hash(dup) == ContentHasher.Hash(lv))
            {
                var newLink = await AddLinkAsync(SyncEntityType.Recipe, lv.Id, dup.Id);
                links.Add(newLink);
                await RebaseRecipeAsync(newLink);
                result.Messages.Add($"\"{lv.RecipeName}\" was already on the server with the same content. Linked it.");
                result.Skipped++;
            }
            else
            {
                result.RecipeConflicts.Add(new RecipeConflict
                {
                    Kind = ConflictKind.PossibleDuplicate, Direction = SyncDirection.Upload,
                    LocalId = lv.Id, ServerId = dup.Id, Local = lv, Server = dup
                });
            }
            return;
        }

        var created = await _remote.Recipes.CreateAsync(lv);
        server[created.Id] = created;
        var createdLink = await AddLinkAsync(SyncEntityType.Recipe, lv.Id, created.Id);
        links.Add(createdLink);
        await RebaseRecipeAsync(createdLink);
        result.Created++;
    }

    // ------------------------------------------------------------------ recipes: delete on server, resolve

    public async Task<bool> DeleteServerRecipeAsync(int serverId)
    {
        var deleted = await _remote.Recipes.DeleteAsync(serverId);
        await _ctx.SyncLinks.Where(l => l.EntityType == SyncEntityType.Recipe && l.ServerId == serverId).ExecuteDeleteAsync();
        return deleted;
    }

    public async Task<SyncResult> ResolveRecipeConflictAsync(RecipeConflict c, ConflictResolution r)
    {
        var result = new SyncResult();

        switch (r.Action)
        {
            case ConflictAction.Skip:
                result.Skipped++;
                return result;

            case ConflictAction.UseLocal:
            case ConflictAction.UseServer:
            case ConflictAction.Merge:
            {
                var final = r.Action switch
                {
                    ConflictAction.UseLocal => c.Local,
                    ConflictAction.UseServer => c.Server,
                    _ => r.Merged ?? throw new ArgumentException("A merged recipe is required.")
                };
                ValidName(final.RecipeName);

                var link = await _ctx.SyncLinks.FirstOrDefaultAsync(l => l.EntityType == SyncEntityType.Recipe && l.LocalId == c.LocalId)
                           ?? await AddLinkAsync(SyncEntityType.Recipe, c.LocalId, c.ServerId);

                if (r.Action != ConflictAction.UseServer && !await _remote.Recipes.UpdateAsync(c.ServerId, final))
                    throw new InvalidOperationException("The server did not accept the update.");
                if (r.Action != ConflictAction.UseLocal && !await _localRecipes.UpdateAsync(c.LocalId, final))
                    throw new InvalidOperationException("The phone recipe could not be updated.");

                await RebaseRecipeAsync(link);
                result.Updated++;
                return result;
            }

            case ConflictAction.RenameLocal:
            {
                var name = ValidName(r.NewName);
                if (!await _localRecipes.UpdateAsync(c.LocalId, WithName(c.Local, name)))
                    throw new InvalidOperationException("The phone recipe could not be renamed.");
                result.Messages.Add($"Renamed the phone recipe to \"{name}\".");
                break;
            }

            case ConflictAction.RenameServer:
            {
                var name = ValidName(r.NewName);
                if (!await _remote.Recipes.UpdateAsync(c.ServerId, WithName(c.Server, name)))
                    throw new InvalidOperationException("The server did not accept the rename.");
                result.Messages.Add($"Renamed the server recipe to \"{name}\".");
                break;
            }
        }

        // After a rename the two are separate recipes. Carry on with the original upload or download.
        result.Add(c.Direction == SyncDirection.Upload
            ? await UploadRecipesAsync(new List<int> { c.LocalId })
            : await DownloadRecipesAsync(new List<int> { c.ServerId }));
        return result;
    }

    // ------------------------------------------------------------------ books

    private static List<int> Mapped(IEnumerable<int> ids, Func<int, int?> map) =>
        ids.Select(map).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();

    /// <summary>
    /// A phone book as it should look on the server: phone recipe ids become server ids. Entries for
    /// recipes that exist only on the server are kept from <paramref name="existing"/>.
    /// </summary>
    private static RecipeBookDto ToServerBook(RecipeBookDto local, RecipeBookDto? existing, Dictionary<int, int> localToServer, HashSet<int> sharedServerIds)
    {
        int? Map(int id) => localToServer.TryGetValue(id, out var s) ? s : null;
        var included = Mapped(local.IncludedRecipeIds, Map);
        var excluded = Mapped(local.ExcludedRecipeIds, Map);
        if (existing != null)
        {
            included.AddRange(existing.IncludedRecipeIds.Where(i => !sharedServerIds.Contains(i)));
            excluded.AddRange(existing.ExcludedRecipeIds.Where(i => !sharedServerIds.Contains(i)));
        }
        return new RecipeBookDto
        {
            Name = local.Name, Description = local.Description, CoverColor = local.CoverColor,
            UseLiveTagRules = local.UseLiveTagRules, RequireAllTags = local.RequireAllTags,
            Tags = local.Tags.ToList(), IncludedRecipeIds = included.Distinct().ToList(), ExcludedRecipeIds = excluded.Distinct().ToList()
        };
    }

    /// <summary>A server book as it should look on the phone. Entries for phone-only recipes are kept from <paramref name="existing"/>.</summary>
    private static RecipeBookDto ToLocalBook(RecipeBookDto server, RecipeBookDto? existing, Dictionary<int, int> serverToLocal, HashSet<int> sharedLocalIds)
    {
        int? Map(int id) => serverToLocal.TryGetValue(id, out var l) ? l : null;
        var included = Mapped(server.IncludedRecipeIds, Map);
        var excluded = Mapped(server.ExcludedRecipeIds, Map);
        if (existing != null)
        {
            included.AddRange(existing.IncludedRecipeIds.Where(i => !sharedLocalIds.Contains(i)));
            excluded.AddRange(existing.ExcludedRecipeIds.Where(i => !sharedLocalIds.Contains(i)));
        }
        return new RecipeBookDto
        {
            Name = server.Name, Description = server.Description, CoverColor = server.CoverColor,
            UseLiveTagRules = server.UseLiveTagRules, RequireAllTags = server.RequireAllTags,
            Tags = server.Tags.ToList(), IncludedRecipeIds = included.Distinct().ToList(), ExcludedRecipeIds = excluded.Distinct().ToList()
        };
    }

    private sealed record RecipeMaps(Dictionary<int, int> LocalToServer, Dictionary<int, int> ServerToLocal)
    {
        public Func<int, int?> ToShared => id => LocalToServer.TryGetValue(id, out var s) ? s : null;
        public Func<int, int?> ServerToSharedId => id => ServerToLocal.ContainsKey(id) ? id : null;
        public HashSet<int> SharedServerIds => ServerToLocal.Keys.ToHashSet();
        public HashSet<int> SharedLocalIds => LocalToServer.Keys.ToHashSet();
    }

    private async Task<RecipeMaps> LoadRecipeMapsAsync()
    {
        var links = await LoadLinksAsync(SyncEntityType.Recipe);
        return new RecipeMaps(links.ToDictionary(l => l.LocalId, l => l.ServerId), links.ToDictionary(l => l.ServerId, l => l.LocalId));
    }

    public async Task<SyncResult> DownloadBooksAsync(List<int> serverIds)
    {
        var result = new SyncResult();
        var server = (await _remote.Books.GetAllAsync()).ToDictionary(b => b.Id);
        var local = (await _localBooks.GetAllAsync()).ToDictionary(b => b.Id);
        var links = await LoadLinksAsync(SyncEntityType.Book);

        foreach (var sid in serverIds.Distinct())
        {
            try
            {
                if (!server.TryGetValue(sid, out var sv))
                {
                    result.Errors.Add($"Server book {sid} no longer exists.");
                    continue;
                }

                // The book needs its recipes first.
                var deps = sv.RecipeIds.Concat(sv.IncludedRecipeIds).Distinct().ToList();
                if (deps.Count > 0) result.Add(await DownloadRecipesAsync(deps));

                await DownloadOneBookAsync(sv, local, links, result);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Could not download book {sid}: {ex.Message}");
            }
        }
        return result;
    }

    private async Task DownloadOneBookAsync(RecipeBookDto sv, Dictionary<int, RecipeBookDto> local, List<SyncLink> links, SyncResult result)
    {
        var maps = await LoadRecipeMapsAsync();
        var link = links.FirstOrDefault(l => l.ServerId == sv.Id);
        RecipeBookDto? lv = null;
        if (link != null && !local.TryGetValue(link.LocalId, out lv))
        {
            links.Remove(link);
            await RemoveLinkAsync(link);
            link = null;
        }

        if (link != null && lv != null)
        {
            switch (Compare(link, ContentHasher.Hash(lv, maps.ToShared), ContentHasher.Hash(sv, maps.ServerToSharedId)))
            {
                case Cmp.InSync:
                    result.Skipped++;
                    break;
                case Cmp.PhoneChanged:
                    result.Skipped++;
                    result.Messages.Add($"Book \"{lv.Name}\" has changes on the phone. Upload it to send them.");
                    break;
                case Cmp.ServerChanged:
                    await _localBooks.UpdateAsync(lv.Id, ToLocalBook(sv, lv, maps.ServerToLocal, maps.SharedLocalIds));
                    local[lv.Id] = (await _localBooks.GetByIdAsync(lv.Id))!;
                    await RebaseBookAsync(link);
                    result.Updated++;
                    break;
                case Cmp.Converged:
                    await RebaseBookAsync(link);
                    result.Skipped++;
                    break;
                default:
                    result.BookConflicts.Add(new BookConflict
                    {
                        Kind = ConflictKind.Changed, Direction = SyncDirection.Download,
                        LocalId = lv.Id, ServerId = sv.Id, Local = lv, Server = sv
                    });
                    break;
            }
            return;
        }

        var linkedLocal = links.Select(l => l.LocalId).ToHashSet();
        var dup = local.Values.FirstOrDefault(b => !linkedLocal.Contains(b.Id) && SameName(b.Name, sv.Name));
        if (dup != null)
        {
            if (ContentHasher.Hash(dup, maps.ToShared) == ContentHasher.Hash(sv, maps.ServerToSharedId))
            {
                var newLink = await AddLinkAsync(SyncEntityType.Book, dup.Id, sv.Id);
                links.Add(newLink);
                await RebaseBookAsync(newLink);
                result.Skipped++;
            }
            else
            {
                result.BookConflicts.Add(new BookConflict
                {
                    Kind = ConflictKind.PossibleDuplicate, Direction = SyncDirection.Download,
                    LocalId = dup.Id, ServerId = sv.Id, Local = dup, Server = sv
                });
            }
            return;
        }

        if (local.ContainsKey(sv.Id))
        {
            result.Errors.Add($"Phone id {sv.Id} is already used by another book, so \"{sv.Name}\" was not downloaded.");
            return;
        }

        var newId = await CreateLocalBookAsync(ToLocalBook(sv, null, maps.ServerToLocal, maps.SharedLocalIds), sv.Id);
        var created = await AddLinkAsync(SyncEntityType.Book, newId, sv.Id);
        links.Add(created);
        local[newId] = (await _localBooks.GetByIdAsync(newId))!;
        await RebaseBookAsync(created);
        result.Created++;
    }

    public async Task<SyncResult> UploadBooksAsync(List<int> localIds)
    {
        var result = new SyncResult();
        var server = (await _remote.Books.GetAllAsync()).ToDictionary(b => b.Id);
        var local = (await _localBooks.GetAllAsync()).ToDictionary(b => b.Id);
        var links = await LoadLinksAsync(SyncEntityType.Book);

        foreach (var lid in localIds.Distinct())
        {
            try
            {
                if (!local.TryGetValue(lid, out var lv))
                {
                    result.Errors.Add($"Phone book {lid} no longer exists.");
                    continue;
                }

                // The book needs its recipes on the server first.
                var deps = lv.RecipeIds.Concat(lv.IncludedRecipeIds).Distinct().ToList();
                if (deps.Count > 0) result.Add(await UploadRecipesAsync(deps));

                await UploadOneBookAsync(lv, server, links, result);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"Could not upload book {lid}: {ex.Message}");
            }
        }
        return result;
    }

    private async Task UploadOneBookAsync(RecipeBookDto lv, Dictionary<int, RecipeBookDto> server, List<SyncLink> links, SyncResult result)
    {
        var maps = await LoadRecipeMapsAsync();
        var link = links.FirstOrDefault(l => l.LocalId == lv.Id);
        RecipeBookDto? sv = null;
        if (link != null && !server.TryGetValue(link.ServerId, out sv))
        {
            links.Remove(link);
            await RemoveLinkAsync(link);
            link = null;
            result.Messages.Add($"Book \"{lv.Name}\" was deleted on the server. Uploading it again as a new book.");
        }

        if (link != null && sv != null)
        {
            switch (Compare(link, ContentHasher.Hash(lv, maps.ToShared), ContentHasher.Hash(sv, maps.ServerToSharedId)))
            {
                case Cmp.InSync:
                    result.Skipped++;
                    break;
                case Cmp.ServerChanged:
                    result.Skipped++;
                    result.Messages.Add($"Book \"{lv.Name}\" has changes on the server. Download it to get them.");
                    break;
                case Cmp.PhoneChanged:
                    if (!await _remote.Books.UpdateAsync(sv.Id, ToServerBook(lv, sv, maps.LocalToServer, maps.SharedServerIds)))
                        throw new InvalidOperationException("The server did not accept the update.");
                    server[sv.Id] = (await _remote.Books.GetByIdAsync(sv.Id))!;
                    await RebaseBookAsync(link);
                    result.Updated++;
                    break;
                case Cmp.Converged:
                    await RebaseBookAsync(link);
                    result.Skipped++;
                    break;
                default:
                    result.BookConflicts.Add(new BookConflict
                    {
                        Kind = ConflictKind.Changed, Direction = SyncDirection.Upload,
                        LocalId = lv.Id, ServerId = sv.Id, Local = lv, Server = sv
                    });
                    break;
            }
            return;
        }

        var linkedServer = links.Select(l => l.ServerId).ToHashSet();
        var dup = server.Values.FirstOrDefault(b => !linkedServer.Contains(b.Id) && SameName(b.Name, lv.Name));
        if (dup != null)
        {
            if (ContentHasher.Hash(dup, maps.ServerToSharedId) == ContentHasher.Hash(lv, maps.ToShared))
            {
                var newLink = await AddLinkAsync(SyncEntityType.Book, lv.Id, dup.Id);
                links.Add(newLink);
                await RebaseBookAsync(newLink);
                result.Skipped++;
            }
            else
            {
                result.BookConflicts.Add(new BookConflict
                {
                    Kind = ConflictKind.PossibleDuplicate, Direction = SyncDirection.Upload,
                    LocalId = lv.Id, ServerId = dup.Id, Local = lv, Server = dup
                });
            }
            return;
        }

        var created = await _remote.Books.CreateAsync(ToServerBook(lv, null, maps.LocalToServer, maps.SharedServerIds));
        server[created.Id] = created;
        var createdLink = await AddLinkAsync(SyncEntityType.Book, lv.Id, created.Id);
        links.Add(createdLink);
        await RebaseBookAsync(createdLink);
        result.Created++;
    }

    public async Task<bool> DeleteServerBookAsync(int serverId)
    {
        var deleted = await _remote.Books.DeleteAsync(serverId);
        await _ctx.SyncLinks.Where(l => l.EntityType == SyncEntityType.Book && l.ServerId == serverId).ExecuteDeleteAsync();
        return deleted;
    }

    public async Task<SyncResult> ResolveBookConflictAsync(BookConflict c, ConflictResolution r)
    {
        var result = new SyncResult();

        switch (r.Action)
        {
            case ConflictAction.Skip:
                result.Skipped++;
                return result;

            case ConflictAction.UseLocal:
            case ConflictAction.UseServer:
            {
                var maps = await LoadRecipeMapsAsync();
                var link = await _ctx.SyncLinks.FirstOrDefaultAsync(l => l.EntityType == SyncEntityType.Book && l.LocalId == c.LocalId)
                           ?? await AddLinkAsync(SyncEntityType.Book, c.LocalId, c.ServerId);

                if (r.Action == ConflictAction.UseLocal)
                {
                    var current = await _remote.Books.GetByIdAsync(c.ServerId);
                    if (!await _remote.Books.UpdateAsync(c.ServerId, ToServerBook(c.Local, current, maps.LocalToServer, maps.SharedServerIds)))
                        throw new InvalidOperationException("The server did not accept the update.");
                }
                else
                {
                    var current = await _localBooks.GetByIdAsync(c.LocalId);
                    if (!await _localBooks.UpdateAsync(c.LocalId, ToLocalBook(c.Server, current, maps.ServerToLocal, maps.SharedLocalIds)))
                        throw new InvalidOperationException("The phone book could not be updated.");
                }

                await RebaseBookAsync(link);
                result.Updated++;
                return result;
            }

            case ConflictAction.RenameLocal:
            {
                var name = ValidName(r.NewName);
                var current = (await _localBooks.GetByIdAsync(c.LocalId)) ?? c.Local;
                current.Name = name;
                if (!await _localBooks.UpdateAsync(c.LocalId, current))
                    throw new InvalidOperationException("The phone book could not be renamed.");
                result.Messages.Add($"Renamed the phone book to \"{name}\".");
                break;
            }

            case ConflictAction.RenameServer:
            {
                var name = ValidName(r.NewName);
                var current = (await _remote.Books.GetByIdAsync(c.ServerId)) ?? c.Server;
                current.Name = name;
                if (!await _remote.Books.UpdateAsync(c.ServerId, current))
                    throw new InvalidOperationException("The server did not accept the rename.");
                result.Messages.Add($"Renamed the server book to \"{name}\".");
                break;
            }

            default:
                throw new ArgumentException("Merging is not supported for books. Choose the phone or the server version.");
        }

        result.Add(c.Direction == SyncDirection.Upload
            ? await UploadBooksAsync(new List<int> { c.LocalId })
            : await DownloadBooksAsync(new List<int> { c.ServerId }));
        return result;
    }

    // ------------------------------------------------------------------ identity

    public async Task<RecipeIdentity> GetRecipeIdentityAsync(int localId)
    {
        var link = await _ctx.SyncLinks.AsNoTracking()
            .FirstOrDefaultAsync(l => l.EntityType == SyncEntityType.Recipe && l.LocalId == localId);

        return new RecipeIdentity
        {
            LocalId = localId,
            ServerId = link?.ServerId,
            CreatedOnPhone = LocalIds.IsPhoneCreated(localId)
        };
    }
}

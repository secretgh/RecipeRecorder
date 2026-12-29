using RecipeRecorder.Application.Sync;
using RecipeRecorder.Shared.DTOs;
using static RecipeRecorder.Local.Tests.SyncHarness;

namespace RecipeRecorder.Local.Tests;

public class IdTests
{
    [Fact]
    public async Task PhoneCreatedRecipes_StartAtTheLocalRange_AndDifferFromServerIds()
    {
        using var h = new SyncHarness();

        var phone = await h.Phone(Recipe("Phone soup"));
        var server = await h.Server(Recipe("Server soup"));

        Assert.Equal(LocalIds.Start, phone.Id);
        Assert.Equal(1, server.Id);
        Assert.True(LocalIds.IsPhoneCreated(phone.Id));
        Assert.False(LocalIds.IsPhoneCreated(server.Id));
    }

    [Fact]
    public async Task DownloadedRecipe_KeepsServerId_AndNextPhoneRecipeStillUsesLocalRange()
    {
        using var h = new SyncHarness();
        var server = await h.Server(Recipe("Chili"));

        await h.Sync.DownloadRecipesAsync(new[] { server.Id });
        var phoneNew = await h.Phone(Recipe("Mine"));

        Assert.NotNull(await h.PhoneRecipes.GetByIdAsync(server.Id));
        Assert.Equal(LocalIds.Start, phoneNew.Id);
    }

    [Fact]
    public async Task Identity_ShowsServerIdOnceUploaded()
    {
        using var h = new SyncHarness();
        var phone = await h.Phone(Recipe("Pie"));

        var before = await h.Sync.GetRecipeIdentityAsync(phone.Id);
        Assert.True(before.CreatedOnPhone);
        Assert.Null(before.ServerId);

        await h.Sync.UploadRecipesAsync(new[] { phone.Id });

        var after = await h.Sync.GetRecipeIdentityAsync(phone.Id);
        Assert.NotNull(after.ServerId);
        Assert.NotEqual(phone.Id, after.ServerId);
    }
}

public class RecipeSyncTests
{
    [Fact]
    public async Task Download_CopiesRecipe_AndSecondDownloadIsSkipped()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Stew", "Slow", new[] { "dinner" }, new[] { ("Beef", 2.0) }, new[] { "Brown", "Simmer" }));

        var first = await h.Sync.DownloadRecipesAsync(new[] { s.Id });
        var second = await h.Sync.DownloadRecipesAsync(new[] { s.Id });

        Assert.Equal(1, first.Created);
        Assert.Equal(1, second.Skipped);
        var phone = (await h.PhoneRecipes.GetByIdAsync(s.Id))!;
        Assert.Equal("Stew", phone.RecipeName);
        Assert.Equal(2, phone.Steps.Count);
        Assert.Equal("Beef", phone.Ingredients.Single().Ingredient.IngredientName);
        Assert.Equal(SyncStatus.InSync, await h.StatusOfRecipe(s.Id, s.Id));
    }

    [Fact]
    public async Task PhoneEdit_UploadsToServer_WithExistingIngredient()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Stew", null, null, new[] { ("Beef", 1.0) }));
        await h.Sync.DownloadRecipesAsync(new[] { s.Id });

        await h.Edit(h.PhoneRecipes, s.Id, d => { d.RecipeDesc = "Better"; d.Ingredients[0].Quantity = 3; });
        Assert.Equal(SyncStatus.PhoneChanged, await h.StatusOfRecipe(s.Id, null));

        var result = await h.Sync.UploadRecipesAsync(new[] { s.Id });

        Assert.Equal(1, result.Updated);
        Assert.Empty(result.Errors);
        var onServer = (await h.ServerRecipes.GetByIdAsync(s.Id))!;
        Assert.Equal("Better", onServer.RecipeDesc);
        Assert.Equal(3, onServer.Ingredients.Single().Quantity);
        Assert.Equal(SyncStatus.InSync, await h.StatusOfRecipe(s.Id, null));
    }

    [Fact]
    public async Task ServerEdit_DownloadsToPhone()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Stew", "old"));
        await h.Sync.DownloadRecipesAsync(new[] { s.Id });

        await h.Edit(h.ServerRecipes, s.Id, d => d.RecipeDesc = "new");
        Assert.Equal(SyncStatus.ServerChanged, await h.StatusOfRecipe(s.Id, null));

        var result = await h.Sync.DownloadRecipesAsync(new[] { s.Id });

        Assert.Equal(1, result.Updated);
        Assert.Equal("new", (await h.PhoneRecipes.GetByIdAsync(s.Id))!.RecipeDesc);
    }

    [Fact]
    public async Task UploadingNewPhoneRecipe_CreatesServerCopyWithDifferentId()
    {
        using var h = new SyncHarness();
        var p = await h.Phone(Recipe("Pancakes", "Fluffy", new[] { "breakfast" }, new[] { ("Flour", 2.0) }, new[] { "Mix" }));

        var result = await h.Sync.UploadRecipesAsync(new[] { p.Id });

        Assert.Equal(1, result.Created);
        var onServer = (await h.ServerRecipes.GetAllAsync()).Single();
        Assert.Equal("Pancakes", onServer.RecipeName);
        Assert.NotEqual(p.Id, onServer.Id);
        Assert.Equal(SyncStatus.InSync, await h.StatusOfRecipe(p.Id, null));
    }

    [Fact]
    public async Task BothChanged_IsConflict_AndUploadOrDownloadDoNotOverwrite()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Stew", "base"));
        await h.Sync.DownloadRecipesAsync(new[] { s.Id });
        await h.Edit(h.PhoneRecipes, s.Id, d => d.RecipeDesc = "phone");
        await h.Edit(h.ServerRecipes, s.Id, d => d.RecipeDesc = "server");

        Assert.Equal(SyncStatus.Conflict, await h.StatusOfRecipe(s.Id, null));
        var up = await h.Sync.UploadRecipesAsync(new[] { s.Id });
        var down = await h.Sync.DownloadRecipesAsync(new[] { s.Id });

        Assert.Single(up.RecipeConflicts);
        Assert.Single(down.RecipeConflicts);
        Assert.Equal(SyncDirection.Upload, up.RecipeConflicts[0].Direction);
        Assert.Equal("phone", (await h.PhoneRecipes.GetByIdAsync(s.Id))!.RecipeDesc);
        Assert.Equal("server", (await h.ServerRecipes.GetByIdAsync(s.Id))!.RecipeDesc);
    }

    [Theory]
    [InlineData(ConflictAction.UseLocal, "phone")]
    [InlineData(ConflictAction.UseServer, "server")]
    [InlineData(ConflictAction.Merge, "merged")]
    public async Task ResolvingConflict_WritesChosenVersionToBothSides(ConflictAction action, string expected)
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Stew", "base"));
        await h.Sync.DownloadRecipesAsync(new[] { s.Id });
        await h.Edit(h.PhoneRecipes, s.Id, d => d.RecipeDesc = "phone");
        await h.Edit(h.ServerRecipes, s.Id, d => d.RecipeDesc = "server");
        var conflict = (await h.Sync.UploadRecipesAsync(new[] { s.Id })).RecipeConflicts.Single();

        var merged = (await h.PhoneRecipes.GetByIdAsync(s.Id))!;
        merged.RecipeDesc = "merged";
        await h.Sync.ResolveRecipeConflictAsync(conflict, new ConflictResolution { Action = action, Merged = merged });

        Assert.Equal(expected, (await h.PhoneRecipes.GetByIdAsync(s.Id))!.RecipeDesc);
        Assert.Equal(expected, (await h.ServerRecipes.GetByIdAsync(s.Id))!.RecipeDesc);
        Assert.Equal(SyncStatus.InSync, await h.StatusOfRecipe(s.Id, null));
    }

    [Fact]
    public async Task ServerDeletedRecipe_IsReuploadedAsNew()
    {
        using var h = new SyncHarness();
        var p = await h.Phone(Recipe("Tacos"));
        await h.Sync.UploadRecipesAsync(new[] { p.Id });
        var firstServerId = (await h.Sync.GetRecipeIdentityAsync(p.Id)).ServerId!.Value;
        await h.ServerRecipes.DeleteAsync(firstServerId);

        Assert.Equal(SyncStatus.NotOnServer, await h.StatusOfRecipe(p.Id, null));
        var result = await h.Sync.UploadRecipesAsync(new[] { p.Id });

        Assert.Equal(1, result.Created);
        Assert.NotEqual(firstServerId, (await h.Sync.GetRecipeIdentityAsync(p.Id)).ServerId);
    }

    [Fact]
    public async Task DeleteOnServer_KeepsPhoneCopy_AndDeleteOnPhone_KeepsServerCopy()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Soup"));
        await h.Sync.DownloadRecipesAsync(new[] { s.Id });

        Assert.True(await h.Sync.DeleteServerRecipeAsync(s.Id));
        Assert.Null(await h.ServerRecipes.GetByIdAsync(s.Id));
        Assert.NotNull(await h.PhoneRecipes.GetByIdAsync(s.Id));
        Assert.Equal(SyncStatus.NotOnServer, await h.StatusOfRecipe(s.Id, null));

        var s2 = await h.Server(Recipe("Salad"));
        await h.Sync.DownloadRecipesAsync(new[] { s2.Id });
        await h.PhoneRecipes.DeleteAsync(s2.Id);

        Assert.NotNull(await h.ServerRecipes.GetByIdAsync(s2.Id));
        Assert.Equal(SyncStatus.NotOnPhone, await h.StatusOfRecipe(null, s2.Id));
        Assert.Equal(1, (await h.Sync.DownloadRecipesAsync(new[] { s2.Id })).Created);
    }
}

public class DuplicateTests
{
    [Fact]
    public async Task SameNameSameContent_IsLinkedWithoutAConflict()
    {
        using var h = new SyncHarness();
        await h.Server(Recipe("Soup", "hot", new[] { "a" }));
        var p = await h.Phone(Recipe("Soup", "hot", new[] { "a" }));

        var result = await h.Sync.UploadRecipesAsync(new[] { p.Id });

        Assert.Empty(result.RecipeConflicts);
        Assert.Single(await h.ServerRecipes.GetAllAsync());
        Assert.NotNull((await h.Sync.GetRecipeIdentityAsync(p.Id)).ServerId);
    }

    [Fact]
    public async Task SameNameDifferentContent_IsPossibleDuplicate()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Soup", "server version"));
        var p = await h.Phone(Recipe("Soup", "phone version"));

        var overview = await h.Sync.GetOverviewAsync();
        var up = await h.Sync.UploadRecipesAsync(new[] { p.Id });
        var down = await h.Sync.DownloadRecipesAsync(new[] { s.Id });

        Assert.Equal(SyncStatus.PossibleDuplicate, overview.Recipes.Single().Status);
        Assert.Equal(ConflictKind.PossibleDuplicate, up.RecipeConflicts.Single().Kind);
        Assert.Equal(ConflictKind.PossibleDuplicate, down.RecipeConflicts.Single().Kind);
        Assert.Single(await h.ServerRecipes.GetAllAsync());
    }

    [Fact]
    public async Task RenamePhoneCopy_KeepsBothAsSeparateRecipes()
    {
        using var h = new SyncHarness();
        await h.Server(Recipe("Soup", "server version"));
        var p = await h.Phone(Recipe("Soup", "phone version"));
        var conflict = (await h.Sync.UploadRecipesAsync(new[] { p.Id })).RecipeConflicts.Single();

        var result = await h.Sync.ResolveRecipeConflictAsync(conflict,
            new ConflictResolution { Action = ConflictAction.RenameLocal, NewName = "Soup (mine)" });

        Assert.Empty(result.Errors);
        var server = await h.ServerRecipes.GetAllAsync();
        Assert.Equal(new[] { "Soup", "Soup (mine)" }, server.Select(r => r.RecipeName).OrderBy(n => n));
        Assert.Equal("Soup (mine)", (await h.PhoneRecipes.GetByIdAsync(p.Id))!.RecipeName);
    }

    [Fact]
    public async Task RenameServerCopy_ThenDownload_GivesTwoRecipesOnThePhone()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Soup", "server version"));
        var p = await h.Phone(Recipe("Soup", "phone version"));
        var conflict = (await h.Sync.DownloadRecipesAsync(new[] { s.Id })).RecipeConflicts.Single();

        await h.Sync.ResolveRecipeConflictAsync(conflict,
            new ConflictResolution { Action = ConflictAction.RenameServer, NewName = "Soup (server)" });

        var phone = await h.PhoneRecipes.GetAllAsync();
        Assert.Equal(new[] { "Soup", "Soup (server)" }, phone.Select(r => r.RecipeName).OrderBy(n => n));
        Assert.Equal("Soup (server)", (await h.ServerRecipes.GetByIdAsync(s.Id))!.RecipeName);
    }

    [Fact]
    public async Task SameRecipeChosen_LinksThemAndSavesTheMergedVersionOnBothSides()
    {
        using var h = new SyncHarness();
        var s = await h.Server(Recipe("Soup", "server version"));
        var p = await h.Phone(Recipe("Soup", "phone version"));
        var conflict = (await h.Sync.UploadRecipesAsync(new[] { p.Id })).RecipeConflicts.Single();

        var merged = Recipe("Soup", "combined", new[] { "x" });
        await h.Sync.ResolveRecipeConflictAsync(conflict, new ConflictResolution { Action = ConflictAction.Merge, Merged = merged });

        Assert.Equal("combined", (await h.ServerRecipes.GetByIdAsync(s.Id))!.RecipeDesc);
        Assert.Equal("combined", (await h.PhoneRecipes.GetByIdAsync(p.Id))!.RecipeDesc);
        Assert.Equal(s.Id, (await h.Sync.GetRecipeIdentityAsync(p.Id)).ServerId);
    }
}

public class BookSyncTests
{
    [Fact]
    public async Task UploadBook_BringsItsRecipes_AndMapsIds()
    {
        using var h = new SyncHarness();
        var a = await h.Phone(Recipe("A"));
        var b = await h.Phone(Recipe("B"));
        await h.Phone(Recipe("Not in book"));
        var book = await h.PhoneBooks.CreateAsync(new RecipeBookDto
        {
            Name = "Picks", CoverColor = "#112233", UseLiveTagRules = false, IncludedRecipeIds = { a.Id, b.Id }
        });

        var result = await h.Sync.UploadBooksAsync(new[] { book.Id });

        Assert.Empty(result.Errors);
        Assert.Equal(2, (await h.ServerRecipes.GetAllAsync()).Count);
        var serverBook = (await h.ServerBooks.GetAllAsync()).Single();
        Assert.Equal("#112233", serverBook.CoverColor);
        Assert.Equal(2, serverBook.RecipeIds.Count);
        Assert.All(serverBook.RecipeIds, id => Assert.True(id < LocalIds.Start));
        Assert.Equal(SyncStatus.InSync, await h.StatusOfBook(book.Id, null));
    }

    [Fact]
    public async Task DownloadBook_BringsItsRecipes_AndKeepsServerIds()
    {
        using var h = new SyncHarness();
        var r1 = await h.Server(Recipe("R1", null, new[] { "dinner" }));
        var r2 = await h.Server(Recipe("R2", null, new[] { "dinner" }));
        await h.Server(Recipe("Other", null, new[] { "lunch" }));
        var book = await h.ServerBooks.CreateAsync(new RecipeBookDto { Name = "Dinners", Tags = { "dinner" } });

        var result = await h.Sync.DownloadBooksAsync(new[] { book.Id });

        Assert.Empty(result.Errors);
        Assert.Equal(2, (await h.PhoneRecipes.GetAllAsync()).Count);
        var phoneBook = (await h.PhoneBooks.GetByIdAsync(book.Id))!;
        Assert.Equal(new[] { r1.Id, r2.Id }, phoneBook.RecipeIds.OrderBy(i => i));
        Assert.Equal(SyncStatus.InSync, await h.StatusOfBook(book.Id, null));
    }

    [Fact]
    public async Task BookEditedOnPhone_UploadsAndBlacklistsStayMapped()
    {
        using var h = new SyncHarness();
        var r1 = await h.Server(Recipe("R1", null, new[] { "dinner" }));
        var r2 = await h.Server(Recipe("R2", null, new[] { "dinner" }));
        var book = await h.ServerBooks.CreateAsync(new RecipeBookDto { Name = "Dinners", Tags = { "dinner" } });
        await h.Sync.DownloadBooksAsync(new[] { book.Id });

        Assert.True(await h.PhoneBooks.RemoveRecipeAsync(book.Id, r2.Id));
        Assert.Equal(SyncStatus.PhoneChanged, await h.StatusOfBook(book.Id, null));
        var result = await h.Sync.UploadBooksAsync(new[] { book.Id });

        Assert.Equal(1, result.Updated);
        var serverBook = (await h.ServerBooks.GetByIdAsync(book.Id))!;
        Assert.Equal(new[] { r1.Id }, serverBook.RecipeIds);
        Assert.Equal(new[] { r2.Id }, serverBook.ExcludedRecipeIds);
    }

    [Fact]
    public async Task BookChangedOnBothSides_IsAConflict_ResolvedByChoosingASide()
    {
        using var h = new SyncHarness();
        var book = await h.ServerBooks.CreateAsync(new RecipeBookDto { Name = "Menu", Description = "base" });
        await h.Sync.DownloadBooksAsync(new[] { book.Id });

        var local = (await h.PhoneBooks.GetByIdAsync(book.Id))!; local.Description = "phone";
        await h.PhoneBooks.UpdateAsync(book.Id, local);
        var server = (await h.ServerBooks.GetByIdAsync(book.Id))!; server.Description = "server";
        await h.ServerBooks.UpdateAsync(book.Id, server);

        var conflict = (await h.Sync.UploadBooksAsync(new[] { book.Id })).BookConflicts.Single();
        await h.Sync.ResolveBookConflictAsync(conflict, new ConflictResolution { Action = ConflictAction.UseServer });

        Assert.Equal("server", (await h.PhoneBooks.GetByIdAsync(book.Id))!.Description);
        Assert.Equal(SyncStatus.InSync, await h.StatusOfBook(book.Id, null));
    }

    [Fact]
    public async Task DeletingBookOnServer_KeepsPhoneBook()
    {
        using var h = new SyncHarness();
        var book = await h.ServerBooks.CreateAsync(new RecipeBookDto { Name = "Menu" });
        await h.Sync.DownloadBooksAsync(new[] { book.Id });

        Assert.True(await h.Sync.DeleteServerBookAsync(book.Id));

        Assert.Null(await h.ServerBooks.GetByIdAsync(book.Id));
        Assert.NotNull(await h.PhoneBooks.GetByIdAsync(book.Id));
    }
}

public class ServerUnreachableTests
{
    [Fact]
    public async Task PhoneKeepsWorking_AndOverviewReportsTheServerError()
    {
        using var h = new SyncHarness(serverDown: true);
        var recipe = await h.Phone(Recipe("Offline soup"));
        await h.Edit(h.PhoneRecipes, recipe.Id, d => d.RecipeDesc = "still editable");

        var overview = await h.Sync.GetOverviewAsync();

        Assert.NotNull(overview.ServerError);
        var row = Assert.Single(overview.Recipes);
        Assert.Equal(SyncStatus.NotOnServer, row.Status);
        Assert.Equal("still editable", (await h.PhoneRecipes.GetByIdAsync(recipe.Id))!.RecipeDesc);
    }

    [Fact]
    public async Task Upload_ReportsAnErrorInsteadOfThrowing_OrChangingThePhone()
    {
        using var h = new SyncHarness(serverDown: true);
        var recipe = await h.Phone(Recipe("Offline soup"));

        var result = await h.Sync.UploadRecipesAsync(new[] { recipe.Id });

        Assert.Contains(result.Errors, e => e.Contains("could not be reached"));
        Assert.NotNull(await h.PhoneRecipes.GetByIdAsync(recipe.Id));
    }
}
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Sync;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Local.Tests;

/// <summary>
/// Two real SQLite databases: the phone (ids from 1,000,000,000) and a stand-in for the API server
/// (ids from 1, like SQL Server identity). The server side runs the same services as the API does.
/// </summary>
public sealed class SyncHarness : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rr-sync-" + Guid.NewGuid().ToString("N"));
    private readonly ServiceProvider _phone;
    private readonly ServiceProvider _server;

    public IRecipeService PhoneRecipes { get; }
    public IRecipeBookService PhoneBooks { get; }
    public IRecipeService ServerRecipes { get; }
    public IRecipeBookService ServerBooks { get; }
    public ISyncService Sync { get; }
    public LocalDatabase PhoneDatabase { get; }

    public SyncHarness(bool serverDown = false)
    {
        Directory.CreateDirectory(_folder);

        // Server: create the schema directly so ids start at 1 (no phone id seeding).
        var serverPath = Path.Combine(_folder, "server.db");
        _server = new ServiceCollection().AddLocalData(serverPath).BuildServiceProvider();
        using (var scope = _server.CreateScope())
            scope.ServiceProvider.GetRequiredService<LocalDbContext>().Database.EnsureCreated();
        ServerRecipes = _server.GetRequiredService<IRecipeService>();
        ServerBooks = _server.GetRequiredService<IRecipeBookService>();

        var services = new ServiceCollection().AddLocalData(Path.Combine(_folder, "phone.db"));
        services.AddSingleton<IRemoteServer>(serverDown
            ? new RemoteServer(Unreachable.Create<IRecipeService>(), Unreachable.Create<IRecipeBookService>())
            : new RemoteServer(ServerRecipes, ServerBooks));
        services.AddPhoneSync();
        _phone = services.BuildServiceProvider();

        PhoneRecipes = _phone.GetRequiredService<IRecipeService>();
        PhoneBooks = _phone.GetRequiredService<IRecipeBookService>();
        Sync = _phone.GetRequiredService<ISyncService>();
        PhoneDatabase = _phone.GetRequiredService<LocalDatabase>();
    }

    public static RecipeDto Recipe(string name, string? desc = null, string[]? tags = null,
                                   (string ingredient, double qty)[]? ingredients = null, string[]? steps = null) => new()
    {
        RecipeName = name,
        RecipeDesc = desc,
        Tags = (tags ?? Array.Empty<string>()).Select(t => new RecipeTagDto { Tag = t }).ToList(),
        Ingredients = (ingredients ?? Array.Empty<(string, double)>())
            .Select(i => new RecipeIngredientDto { Quantity = i.qty, Ingredient = new IngredientDto { IngredientName = i.ingredient } }).ToList(),
        Steps = (steps ?? Array.Empty<string>()).Select(s => new RecipeStepDto { Instruction = s }).ToList()
    };

    public async Task<RecipeDto> Phone(RecipeDto dto) => await PhoneRecipes.CreateAsync(dto);
    public async Task<RecipeDto> Server(RecipeDto dto) => await ServerRecipes.CreateAsync(dto);

    public async Task<RecipeDto> Edit(IRecipeService service, int id, Action<RecipeDto> change)
    {
        var dto = (await service.GetByIdAsync(id))!;
        change(dto);
        Assert.True(await service.UpdateAsync(id, dto));
        return (await service.GetByIdAsync(id))!;
    }

    public async Task<SyncStatus> StatusOfRecipe(int? localId, int? serverId)
    {
        var overview = await Sync.GetOverviewAsync();
        return overview.Recipes.Single(r => (localId != null && r.LocalId == localId) || (serverId != null && r.ServerId == serverId)).Status;
    }

    public async Task<SyncStatus> StatusOfBook(int? localId, int? serverId)
    {
        var overview = await Sync.GetOverviewAsync();
        return overview.Books.Single(r => (localId != null && r.LocalId == localId) || (serverId != null && r.ServerId == serverId)).Status;
    }

    public void Dispose()
    {
        _phone.Dispose();
        _server.Dispose();
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_folder, true); } catch { /* temp folder, best effort */ }
    }
}

/// <summary>A server that cannot be reached: every call throws, like an HTTP timeout would.</summary>
public class Unreachable : System.Reflection.DispatchProxy
{
    public static T Create<T>() where T : class => Create<T, Unreachable>();

    protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
        throw new HttpRequestException("The server could not be reached.");
}
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Local;

/// <summary>
/// <see cref="IRecipeService"/> for the phone: the server-side recipe service running on the phone database.
/// The Blazor WebView keeps one DI scope for the whole app, so a long-lived DbContext would hold stale
/// tracked entities. Each call therefore runs in its own scope with a fresh context.
/// </summary>
public class LocalRecipeService : IRecipeService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly LocalDatabase _database;

    public LocalRecipeService(IServiceScopeFactory scopes, LocalDatabase database)
    {
        _scopes = scopes;
        _database = database;
    }

    private async Task<T> Run<T>(Func<IServiceProvider, Task<T>> action)
    {
        await _database.EnsureReadyAsync();
        using var scope = _scopes.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public Task<List<RecipeDto>> GetAllAsync() =>
        Run(sp => sp.GetRequiredService<RecipeAPIService>().GetAllAsync());

    public Task<RecipeDto?> GetByIdAsync(int id) =>
        Run(sp => sp.GetRequiredService<RecipeAPIService>().GetByIdAsync(id));

    public Task<RecipeDto> CreateAsync(RecipeDto dto) =>
        Run(sp => sp.GetRequiredService<RecipeAPIService>().CreateAsync(dto));

    public Task<bool> UpdateAsync(int id, RecipeDto dto) =>
        Run(sp => sp.GetRequiredService<RecipeAPIService>().UpdateAsync(id, dto));

    public Task<bool> DeleteAsync(int id) => Run(async sp =>
    {
        var deleted = await sp.GetRequiredService<RecipeAPIService>().DeleteAsync(id);
        if (deleted)
        {
            // A deleted phone recipe is no longer linked to its server copy.
            await sp.GetRequiredService<LocalDbContext>().SyncLinks
                .Where(l => l.EntityType == SyncEntityType.Recipe && l.LocalId == id)
                .ExecuteDeleteAsync();
        }
        return deleted;
    });

    public Task<List<IngredientDto>> SearchIngredientsAsync(string query, int limit) =>
        Run(sp => sp.GetRequiredService<RecipeAPIService>().SearchIngredientsAsync(query, limit));

    public Task<List<IngredientDto>> GetAllIngredientsAsync() =>
        Run(sp => sp.GetRequiredService<RecipeAPIService>().GetAllIngredientsAsync());

    public Task<bool> ConsolidateIngredientsAsync(int keepId, List<int> mergeIds) =>
        Run(sp => sp.GetRequiredService<RecipeAPIService>().ConsolidateIngredientsAsync(keepId, mergeIds));

    /// <summary>The phone fetches the page itself, so URL import works without the server.</summary>
    public Task<ImportedRecipeResult> ImportFromUrlAsync(string url) =>
        Run(sp => sp.GetRequiredService<IRecipeImportService>().ImportFromUrlAsync(url));
}

/// <summary><see cref="IRecipeBookService"/> for the phone. Same per-call scope rule as <see cref="LocalRecipeService"/>.</summary>
public class LocalRecipeBookService : IRecipeBookService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly LocalDatabase _database;

    public LocalRecipeBookService(IServiceScopeFactory scopes, LocalDatabase database)
    {
        _scopes = scopes;
        _database = database;
    }

    private async Task<T> Run<T>(Func<IServiceProvider, Task<T>> action)
    {
        await _database.EnsureReadyAsync();
        using var scope = _scopes.CreateScope();
        return await action(scope.ServiceProvider);
    }

    public Task<List<RecipeBookDto>> GetAllAsync() =>
        Run(sp => sp.GetRequiredService<RecipeBookAPIService>().GetAllAsync());

    public Task<RecipeBookDto?> GetByIdAsync(int id) =>
        Run(sp => sp.GetRequiredService<RecipeBookAPIService>().GetByIdAsync(id));

    public Task<RecipeBookDto> CreateAsync(RecipeBookDto dto) =>
        Run(sp => sp.GetRequiredService<RecipeBookAPIService>().CreateAsync(dto));

    public Task<bool> UpdateAsync(int id, RecipeBookDto dto) =>
        Run(sp => sp.GetRequiredService<RecipeBookAPIService>().UpdateAsync(id, dto));

    public Task<bool> DeleteAsync(int id) => Run(async sp =>
    {
        var deleted = await sp.GetRequiredService<RecipeBookAPIService>().DeleteAsync(id);
        if (deleted)
        {
            await sp.GetRequiredService<LocalDbContext>().SyncLinks
                .Where(l => l.EntityType == SyncEntityType.Book && l.LocalId == id)
                .ExecuteDeleteAsync();
        }
        return deleted;
    });

    public Task<bool> AddRecipeAsync(int bookId, int recipeId) =>
        Run(sp => sp.GetRequiredService<RecipeBookAPIService>().AddRecipeAsync(bookId, recipeId));

    public Task<bool> RemoveRecipeAsync(int bookId, int recipeId) =>
        Run(sp => sp.GetRequiredService<RecipeBookAPIService>().RemoveRecipeAsync(bookId, recipeId));
}

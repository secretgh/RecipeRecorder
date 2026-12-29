using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using RecipeRecorder.Domain.Interfaces;
using RecipeRecorder.Infrastructure;
using RecipeRecorder.Infrastructure.Repos;

namespace RecipeRecorder.Local;

public static class LocalServiceCollectionExtensions
{
    /// <summary>
    /// Registers the phone database and runs the recipe and recipe book services against it.
    /// After this call <see cref="IRecipeService"/> and <see cref="IRecipeBookService"/> resolve to the
    /// local database. The host must still register <see cref="IRemoteServer"/> and
    /// <see cref="RecipeRecorder.Application.Sync.ISyncService"/> (see <see cref="AddPhoneSync"/>)
    /// and, for URL import, <see cref="IRecipeImportService"/>.
    /// </summary>
    public static IServiceCollection AddLocalData(this IServiceCollection services, string databasePath)
    {
        services.AddDbContextFactory<LocalDbContext>(o => o.UseSqlite($"Data Source={databasePath}"));
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<LocalDbContext>>().CreateDbContext());
        services.AddScoped<RecipeDbContext>(sp => sp.GetRequiredService<LocalDbContext>());
        services.AddSingleton<LocalDatabase>();

        services.AddScoped<IRecipeRepo, RecipeRepo>();
        services.AddScoped<IIngredientRepo, IngredientRepo>();
        services.AddScoped<IRecipeBookRepo, RecipeBookRepo>();
        services.AddScoped<RecipeAPIService>();
        services.AddScoped<RecipeBookAPIService>();

        services.AddScoped<IRecipeService, LocalRecipeService>();
        services.AddScoped<IRecipeBookService, LocalRecipeBookService>();
        return services;
    }

    /// <summary>Registers the sync engine. Needs <see cref="AddLocalData"/> and an <see cref="IRemoteServer"/>.</summary>
    public static IServiceCollection AddPhoneSync(this IServiceCollection services)
    {
        services.AddScoped<RecipeRecorder.Application.Sync.ISyncService, SyncService>();
        return services;
    }
}

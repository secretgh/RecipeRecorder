using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Interfaces;

/// <summary>
/// Fetches a web page by URL and attempts to extract a recipe from it.
/// Implemented server-side only (the fetch must happen on the API host to
/// avoid CORS restrictions in the browser).
/// </summary>
public interface IRecipeImportService
{
    /// <summary>
    /// Fetches <paramref name="url"/> and returns a parsed recipe.
    /// Never throws — all errors are captured in <see cref="ImportedRecipeResult.FetchError"/>.
    /// </summary>
    Task<ImportedRecipeResult> ImportFromUrlAsync(string url, CancellationToken ct = default);
}

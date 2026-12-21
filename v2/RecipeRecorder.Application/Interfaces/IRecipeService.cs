using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Interfaces
{
    public interface IRecipeService
    {
        Task<List<RecipeDto>> GetAllAsync();
        Task<RecipeDto?> GetByIdAsync(int id);
        Task<RecipeDto> CreateAsync(RecipeDto dto);
        Task<bool> UpdateAsync(int id, RecipeDto dto);
        Task<bool> DeleteAsync(int id);

        Task<List<IngredientDto>> SearchIngredientsAsync(string query, int limit);

        /// <summary>Returns all ingredients ordered by name.</summary>
        Task<List<IngredientDto>> GetAllIngredientsAsync();

        /// <summary>
        /// Merges all ingredient records in <paramref name="mergeIds"/> into
        /// the ingredient identified by <paramref name="keepId"/>.  Every recipe
        /// that referenced a merged ingredient is updated to reference the kept one.
        /// The merged ingredient records are deleted.
        /// </summary>
        Task<bool> ConsolidateIngredientsAsync(int keepId, List<int> mergeIds);

        /// <summary>
        /// Asks the API to fetch <paramref name="url"/> server-side and extract
        /// a recipe from its Schema.org structured data.
        /// Falls back to returning the page text when no structured data is found.
        /// Never throws — errors are captured in <see cref="ImportedRecipeResult.FetchError"/>.
        /// </summary>
        Task<ImportedRecipeResult> ImportFromUrlAsync(string url);
    }
}

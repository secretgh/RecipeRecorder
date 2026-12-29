namespace RecipeRecorder.Domain.Interfaces
{
    public interface IRecipeRepo
    {
        Task<Recipe?> GetByIdAsync(int id);
        Task<List<Recipe>> GetAllAsync();
        Task<Recipe> AddAsync(Recipe recipe);
        Task UpdateAsync(Recipe recipe);
        Task DeleteAsync(int id);

        /// <summary>
        /// Lightweight map of recipe id to its tag names. Used to work out recipe book
        /// membership without loading ingredients and steps.
        /// </summary>
        Task<Dictionary<int, IReadOnlyCollection<string>>> GetTagsByRecipeAsync();
    }
}
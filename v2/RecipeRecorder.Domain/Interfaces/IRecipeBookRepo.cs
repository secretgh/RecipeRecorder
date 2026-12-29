namespace RecipeRecorder.Domain.Interfaces
{
    public interface IRecipeBookRepo
    {
        /// <summary>All books with their tags and recipe entries, ordered by name.</summary>
        Task<List<RecipeBook>> GetAllAsync();

        /// <summary>One book with its tags and recipe entries, or null.</summary>
        Task<RecipeBook?> GetByIdAsync(int id);

        Task<RecipeBook> AddAsync(RecipeBook book);

        /// <summary>
        /// Saves changes made to a book returned by <see cref="GetByIdAsync"/>.
        /// The book must come from this repo's context so EF can track the changes.
        /// </summary>
        Task UpdateAsync(RecipeBook book);

        Task DeleteAsync(int id);
    }
}

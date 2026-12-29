using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Interfaces
{
    public interface IRecipeBookService
    {
        /// <summary>All books ordered by name, each with its resolved <see cref="RecipeBookDto.RecipeIds"/>.</summary>
        Task<List<RecipeBookDto>> GetAllAsync();

        /// <summary>One book with resolved recipe ids, or null if not found.</summary>
        Task<RecipeBookDto?> GetByIdAsync(int id);

        /// <summary>Creates a book. Throws <see cref="ArgumentException"/> (server side) for invalid input.</summary>
        Task<RecipeBookDto> CreateAsync(RecipeBookDto dto);

        /// <summary>Replaces a book's details, tag rules and manual lists. Returns false if not found.</summary>
        Task<bool> UpdateAsync(int id, RecipeBookDto dto);

        /// <summary>Deletes a book only. Its recipes are never deleted. Returns false if not found.</summary>
        Task<bool> DeleteAsync(int id);

        /// <summary>Adds a recipe by hand and lifts any blacklist entry. Returns false if the book or recipe is missing.</summary>
        Task<bool> AddRecipeAsync(int bookId, int recipeId);

        /// <summary>
        /// Takes a recipe out of the book. A recipe matched by a live tag rule is blacklisted
        /// so it stays out. Returns false if the book or recipe is missing.
        /// </summary>
        Task<bool> RemoveRecipeAsync(int bookId, int recipeId);
    }
}

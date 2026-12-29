using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Domain;
using RecipeRecorder.Domain.Interfaces;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// Server-side <see cref="IRecipeBookService"/>. Applies the book rules through the domain
    /// entity and resolves which recipes belong to each book.
    /// </summary>
    public class RecipeBookAPIService : IRecipeBookService
    {
        private readonly IRecipeBookRepo _books;
        private readonly IRecipeRepo _recipes;

        public RecipeBookAPIService(IRecipeBookRepo books, IRecipeRepo recipes)
        {
            _books = books;
            _recipes = recipes;
        }

        public async Task<List<RecipeBookDto>> GetAllAsync()
        {
            var books = await _books.GetAllAsync();
            var recipeTags = await _recipes.GetTagsByRecipeAsync();
            return books.Select(b => MapToDto(b, recipeTags)).ToList();
        }

        public async Task<RecipeBookDto?> GetByIdAsync(int id)
        {
            var book = await _books.GetByIdAsync(id);
            if (book == null) return null;
            return MapToDto(book, await _recipes.GetTagsByRecipeAsync());
        }

        public async Task<RecipeBookDto> CreateAsync(RecipeBookDto dto)
        {
            var book = new RecipeBook(dto.Name, dto.Description, dto.CoverColor);
            await ApplyRulesAsync(book, dto);

            var saved = await _books.AddAsync(book);
            return MapToDto(saved, await _recipes.GetTagsByRecipeAsync());
        }

        public async Task<bool> UpdateAsync(int id, RecipeBookDto dto)
        {
            var book = await _books.GetByIdAsync(id);
            if (book == null) return false;

            book.UpdateDetails(dto.Name, dto.Description, dto.CoverColor);
            await ApplyRulesAsync(book, dto);

            await _books.UpdateAsync(book);
            return true;
        }

        public async Task<bool> DeleteAsync(int id)
        {
            var book = await _books.GetByIdAsync(id);
            if (book == null) return false;

            await _books.DeleteAsync(id);
            return true;
        }

        public async Task<bool> AddRecipeAsync(int bookId, int recipeId)
        {
            var book = await _books.GetByIdAsync(bookId);
            if (book == null || await _recipes.GetByIdAsync(recipeId) == null) return false;

            book.IncludeRecipe(recipeId);
            await _books.UpdateAsync(book);
            return true;
        }

        public async Task<bool> RemoveRecipeAsync(int bookId, int recipeId)
        {
            var book = await _books.GetByIdAsync(bookId);
            if (book == null) return false;

            var recipeTags = await _recipes.GetTagsByRecipeAsync();
            if (!recipeTags.TryGetValue(recipeId, out var tags)) return false;

            var matchedByLiveRule = book.UseLiveTagRules && book.MatchesTags(tags);
            book.RemoveRecipe(recipeId, matchedByLiveRule);

            await _books.UpdateAsync(book);
            return true;
        }

        /// <summary>
        /// Copies tag rules and manual lists from the DTO onto the book. When live rules are off,
        /// the tags are converted into manual picks once and then dropped.
        /// </summary>
        private async Task ApplyRulesAsync(RecipeBook book, RecipeBookDto dto)
        {
            book.SetTags(dto.Tags ?? new());
            book.SetTagRules(dto.UseLiveTagRules, dto.RequireAllTags);
            book.SetRecipeEntries(dto.IncludedRecipeIds ?? new(), dto.ExcludedRecipeIds ?? new());

            if (!dto.UseLiveTagRules)
                book.FreezeTagRules(await _recipes.GetTagsByRecipeAsync());
        }

        private static RecipeBookDto MapToDto(RecipeBook b, IReadOnlyDictionary<int, IReadOnlyCollection<string>> recipeTags) => new()
        {
            Id = b.Id,
            Name = b.Name,
            Description = b.Description,
            CoverColor = b.CoverColor,
            UseLiveTagRules = b.UseLiveTagRules,
            RequireAllTags = b.RequireAllTags,
            Tags = b.Tags.Select(t => t.Tag).ToList(),
            IncludedRecipeIds = b.Recipes.Where(r => !r.IsExcluded).Select(r => r.RecipeId).ToList(),
            ExcludedRecipeIds = b.Recipes.Where(r => r.IsExcluded).Select(r => r.RecipeId).ToList(),
            RecipeIds = b.ResolveRecipeIds(recipeTags).OrderBy(id => id).ToList()
        };
    }
}

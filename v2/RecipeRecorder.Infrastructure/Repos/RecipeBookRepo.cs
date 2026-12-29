using Microsoft.EntityFrameworkCore;
using RecipeRecorder.Domain;
using RecipeRecorder.Domain.Interfaces;

namespace RecipeRecorder.Infrastructure.Repos
{
    public class RecipeBookRepo : IRecipeBookRepo
    {
        private readonly RecipeDbContext _context;

        public RecipeBookRepo(RecipeDbContext context)
        {
            _context = context;
        }

        public async Task<List<RecipeBook>> GetAllAsync()
        {
            var books = new List<RecipeBook>();
            if (await ConnectionChecker.IsDBUp(_context))
            {
                books = await _context.RecipeBooks
                    .Include(b => b.Tags)
                    .Include(b => b.Recipes)
                    .AsSplitQuery()
                    .OrderBy(b => b.Name)
                    .ToListAsync();
            }
            return books;
        }

        public async Task<RecipeBook?> GetByIdAsync(int id)
        {
            RecipeBook? book = null;
            if (await ConnectionChecker.IsDBUp(_context))
            {
                book = await _context.RecipeBooks
                    .Include(b => b.Tags)
                    .Include(b => b.Recipes)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(b => b.Id == id);
            }
            return book;
        }

        public async Task<RecipeBook> AddAsync(RecipeBook book)
        {
            if (await ConnectionChecker.IsDBUp(_context))
            {
                _context.RecipeBooks.Add(book);
                await _context.SaveChangesAsync(); // EF assigns Id here
            }
            return book;
        }

        public async Task UpdateAsync(RecipeBook book)
        {
            // The book was loaded by GetByIdAsync in this scope, so EF already tracks
            // its changes. Calling Update() would mark new children incorrectly.
            if (await ConnectionChecker.IsDBUp(_context))
                await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            if (await ConnectionChecker.IsDBUp(_context))
            {
                var book = await _context.RecipeBooks.FindAsync(id);
                if (book != null)
                {
                    _context.RecipeBooks.Remove(book);
                    await _context.SaveChangesAsync();
                }
            }
        }
    }
}

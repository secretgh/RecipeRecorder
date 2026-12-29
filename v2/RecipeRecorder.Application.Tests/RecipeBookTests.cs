using Moq;
using RecipeRecorder.Application.Services;
using RecipeRecorder.Domain;
using RecipeRecorder.Domain.Interfaces;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Tests
{
    public class RecipeBookTests
    {
        // recipe id -> tags
        private static IReadOnlyDictionary<int, IReadOnlyCollection<string>> Tags() =>
            new Dictionary<int, IReadOnlyCollection<string>>
            {
                [1] = new[] { "Dinner", "Quick" },
                [2] = new[] { "dinner" },
                [3] = new[] { "Dessert" },
                [4] = Array.Empty<string>()
            };

        private static RecipeBook Book(bool live, bool all, params string[] tags)
        {
            var b = new RecipeBook("Test");
            b.SetTags(tags);
            b.SetTagRules(live, all);
            return b;
        }

        [Fact]
        public void AnyMode_MatchesRecipesWithAtLeastOneTag_IgnoringCase()
        {
            var ids = Book(true, false, "DINNER", "Dessert").ResolveRecipeIds(Tags());
            Assert.Equal(new[] { 1, 2, 3 }, ids.OrderBy(i => i));
        }

        [Fact]
        public void AllMode_RequiresEveryTag()
        {
            var ids = Book(true, true, "dinner", "quick").ResolveRecipeIds(Tags());
            Assert.Equal(new[] { 1 }, ids);
        }

        [Fact]
        public void NoTags_MatchesNothingFromRules()
        {
            Assert.Empty(Book(true, false).ResolveRecipeIds(Tags()));
            Assert.Empty(Book(true, true).ResolveRecipeIds(Tags()));
        }

        [Fact]
        public void LiveRulesOff_IgnoresTagsButKeepsManualPicks()
        {
            var book = Book(false, false, "dinner");
            book.IncludeRecipe(3);
            Assert.Equal(new[] { 3 }, book.ResolveRecipeIds(Tags()));
        }

        [Fact]
        public void Blacklist_BeatsTagMatchAndManualPick()
        {
            var book = Book(true, false, "dinner");
            book.IncludeRecipe(3);
            book.ExcludeRecipe(1);
            book.ExcludeRecipe(3);
            Assert.Equal(new[] { 2 }, book.ResolveRecipeIds(Tags()));
        }

        [Fact]
        public void IncludeRecipe_LiftsBlacklist_AndKeepsOneEntryPerRecipe()
        {
            var book = Book(true, false);
            book.ExcludeRecipe(1);
            book.IncludeRecipe(1);
            book.IncludeRecipe(1);
            var entry = Assert.Single(book.Recipes);
            Assert.False(entry.IsExcluded);
        }

        [Fact]
        public void RemoveRecipe_BlacklistsWhenTagMatched_DeletesWhenManualOnly()
        {
            var book = Book(true, false, "dinner");
            book.IncludeRecipe(3);

            book.RemoveRecipe(1, matchedByLiveTagRule: true);
            book.RemoveRecipe(3, matchedByLiveTagRule: false);

            var entry = Assert.Single(book.Recipes);
            Assert.Equal(1, entry.RecipeId);
            Assert.True(entry.IsExcluded);
        }

        [Fact]
        public void FreezeTagRules_CopiesMatches_RespectsBlacklist_AndClearsTags()
        {
            var book = Book(true, false, "dinner");
            book.ExcludeRecipe(2);

            book.FreezeTagRules(Tags());

            Assert.False(book.UseLiveTagRules);
            Assert.Empty(book.Tags);
            Assert.Equal(new[] { 1 }, book.ResolveRecipeIds(Tags()));
        }

        [Fact]
        public void SetRecipeEntries_BlacklistWinsWhenIdInBothLists()
        {
            var book = Book(true, false);
            book.SetRecipeEntries(new[] { 1, 2 }, new[] { 2 });
            Assert.Equal(new[] { 1 }, book.ResolveRecipeIds(Tags()));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void Name_IsRequired(string name) => Assert.Throws<ArgumentException>(() => new RecipeBook(name));

        [Theory]
        [InlineData("red")]
        [InlineData("#12345")]
        [InlineData("#GGGGGG")]
        public void CoverColor_MustBeHex(string color) =>
            Assert.Throws<ArgumentException>(() => new RecipeBook("Book", null, color));

        [Fact]
        public void CoverColor_DefaultsAndNormalizes()
        {
            Assert.Equal(RecipeBook.DefaultCoverColor, new RecipeBook("Book").CoverColor);
            Assert.Equal("#aabbcc", new RecipeBook("Book", null, "#AABBCC").CoverColor);
        }

        [Fact]
        public void SetTags_DropsBlanksAndCaseInsensitiveDuplicates()
        {
            var book = new RecipeBook("Book");
            book.SetTags(new[] { "Dinner", " dinner ", "", "Quick" });
            Assert.Equal(new[] { "Dinner", "Quick" }, book.Tags.Select(t => t.Tag));
        }
    }

    public class RecipeBookServiceTests
    {
        private readonly Mock<IRecipeBookRepo> _books = new();
        private readonly Mock<IRecipeRepo> _recipes = new();
        private readonly RecipeBookAPIService _service;

        public RecipeBookServiceTests()
        {
            _service = new RecipeBookAPIService(_books.Object, _recipes.Object);
            _recipes.Setup(r => r.GetTagsByRecipeAsync()).ReturnsAsync(
                new Dictionary<int, IReadOnlyCollection<string>>
                {
                    [1] = new[] { "dinner" },
                    [2] = new[] { "dessert" }
                });
        }

        [Fact]
        public async Task CreateAsync_Live_StoresTagsAndResolvesMatches()
        {
            _books.Setup(b => b.AddAsync(It.IsAny<RecipeBook>())).ReturnsAsync((RecipeBook b) => b);

            var result = await _service.CreateAsync(new RecipeBookDto
            {
                Name = "Dinners", Tags = { "Dinner" }, UseLiveTagRules = true
            });

            Assert.Equal(new[] { "Dinner" }, result.Tags);
            Assert.Equal(new[] { 1 }, result.RecipeIds);
        }

        [Fact]
        public async Task CreateAsync_NotLive_CopiesMatchesAndDropsTags()
        {
            _books.Setup(b => b.AddAsync(It.IsAny<RecipeBook>())).ReturnsAsync((RecipeBook b) => b);

            var result = await _service.CreateAsync(new RecipeBookDto
            {
                Name = "Snapshot", Tags = { "dinner" }, UseLiveTagRules = false
            });

            Assert.Empty(result.Tags);
            Assert.Equal(new[] { 1 }, result.IncludedRecipeIds);
            Assert.Equal(new[] { 1 }, result.RecipeIds);
        }

        [Fact]
        public async Task CreateAsync_InvalidName_Throws() =>
            await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateAsync(new RecipeBookDto { Name = " " }));

        [Fact]
        public async Task RemoveRecipeAsync_TagMatched_Blacklists()
        {
            var book = new RecipeBook("Dinners");
            book.SetTags(new[] { "dinner" });
            _books.Setup(b => b.GetByIdAsync(5)).ReturnsAsync(book);

            Assert.True(await _service.RemoveRecipeAsync(5, 1));

            Assert.True(Assert.Single(book.Recipes).IsExcluded);
            _books.Verify(b => b.UpdateAsync(book), Times.Once);
        }

        [Fact]
        public async Task RemoveRecipeAsync_ManualPick_DeletesEntry()
        {
            var book = new RecipeBook("Mixed");
            book.IncludeRecipe(2);
            _books.Setup(b => b.GetByIdAsync(5)).ReturnsAsync(book);

            Assert.True(await _service.RemoveRecipeAsync(5, 2));

            Assert.Empty(book.Recipes);
        }

        [Fact]
        public async Task AddRecipeAsync_ReturnsFalse_WhenRecipeMissing()
        {
            _books.Setup(b => b.GetByIdAsync(5)).ReturnsAsync(new RecipeBook("Book"));
            _recipes.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((Recipe?)null);

            Assert.False(await _service.AddRecipeAsync(5, 99));
        }

        [Fact]
        public async Task UpdateAsync_ReturnsFalse_WhenBookMissing()
        {
            _books.Setup(b => b.GetByIdAsync(5)).ReturnsAsync((RecipeBook?)null);
            Assert.False(await _service.UpdateAsync(5, new RecipeBookDto { Name = "x" }));
        }
    }
}

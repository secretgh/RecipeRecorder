using RecipeRecorder.Application.Services;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Tests
{
    public class RecipeScoreTests
    {
        private static RecipeDto Recipe(string name, int ingredients, int steps, string stepText = "Mix well.", string? desc = null)
        {
            var r = new RecipeDto { RecipeName = name, RecipeDesc = desc };
            for (var i = 0; i < ingredients; i++)
                r.Ingredients.Add(new RecipeIngredientDto { Quantity = 0, Ingredient = new IngredientDto { IngredientName = $"item{i}" } });
            for (var i = 0; i < steps; i++)
                r.Steps.Add(new RecipeStepDto { Instruction = stepText });
            return r;
        }

        [Fact]
        public void Score_IsItemsTimesOnePlusWordsOverOneHundred()
        {
            // name 1 word + 8 ingredient names (1 word each, quantity 0) + 6 steps of 2 words = 21 words
            var r = Recipe("Stew", 8, 6);
            Assert.Equal(21, RecipeScore.CountWords(r));
            Assert.Equal((int)Math.Round(14 * 1.21, MidpointRounding.AwayFromZero), RecipeScore.Calculate(r));   // 17
        }

        [Fact]
        public void MoreWordsRaiseTheScore_WithTheSameIngredientsAndSteps()
        {
            var short1 = Recipe("A", 5, 5, "Mix.");
            var long1 = Recipe("A", 5, 5, string.Join(" ", Enumerable.Repeat("word", 40)));

            Assert.True(RecipeScore.Calculate(long1) > RecipeScore.Calculate(short1));
        }

        [Fact]
        public void ThereIsNoCap()
        {
            var huge = Recipe("Banquet", 60, 80, string.Join(" ", Enumerable.Repeat("word", 50)));
            Assert.True(RecipeScore.Calculate(huge) > 1000);
        }

        [Fact]
        public void EmptyRecipe_ScoresZero()
        {
            Assert.Equal(0, RecipeScore.Calculate(new RecipeDto { RecipeName = "" }));
        }

        [Fact]
        public void MarkersAndSymbolsAreNotWords()
        {
            Assert.Equal(5, RecipeScore.CountWords("Mix the #flour @15 min"));   // the # and @ are not part of a word
            Assert.Equal(RecipeScore.CountWords("Mix the flour 15 min"), RecipeScore.CountWords("Mix the #flour @15 min"));
            Assert.Equal(0, RecipeScore.CountWords(" - ## "));
            Assert.Equal(0, RecipeScore.CountWords((string?)null));
        }

        [Theory]
        [InlineData(0, "Quick bite")]
        [InlineData(19, "Quick bite")]
        [InlineData(20, "Everyday")]
        [InlineData(99, "Hearty")]
        [InlineData(100, "Feast")]
        [InlineData(199, "Feast")]
        [InlineData(200, "Showstopper")]
        [InlineData(5000, "Showstopper")]
        public void RecipeTiers(int score, string expected)
        {
            Assert.Equal(expected, RecipeScore.TierFor(score).Name);
        }

        [Fact]
        public void Summary_AddsEveryRecipe_AndFindsTheTopOnes()
        {
            var recipes = new List<RecipeDto> { Recipe("Small", 1, 1), Recipe("Big", 10, 10), Recipe("Medium", 5, 5) };

            var summary = RecipeScore.Summarize(recipes);

            Assert.Equal(recipes.Sum(RecipeScore.Calculate), summary.GlobalScore);
            Assert.Equal(3, summary.RecipeCount);
            Assert.Equal(16, summary.IngredientLines);
            Assert.Equal(16, summary.Steps);
            Assert.Equal(new[] { "Big", "Medium", "Small" }, summary.Top.Select(t => t.Name));
            Assert.Equal(Math.Round((double)summary.GlobalScore / 3, 1), summary.AverageScore);
        }

        [Fact]
        public void DistinctIngredientsUsed_IgnoresCaseAndRepeats()
        {
            var a = Recipe("A", 0, 1); a.Ingredients.Add(new RecipeIngredientDto { Ingredient = new IngredientDto { IngredientName = "Flour" } });
            var b = Recipe("B", 0, 1); b.Ingredients.Add(new RecipeIngredientDto { Ingredient = new IngredientDto { IngredientName = " flour " } });
            b.Ingredients.Add(new RecipeIngredientDto { Ingredient = new IngredientDto { IngredientName = "Egg" } });

            Assert.Equal(2, RecipeScore.Summarize(new[] { a, b }).DistinctIngredientsUsed);
        }

        [Fact]
        public void NoRecipes_GivesAnEmptySummary()
        {
            var summary = RecipeScore.Summarize(new List<RecipeDto>());

            Assert.Equal(0, summary.GlobalScore);
            Assert.Equal(0, summary.AverageScore);
            Assert.Empty(summary.Top);
            Assert.Equal("Kitchen Newcomer", summary.Level.Name);
        }

        [Theory]
        [InlineData(0, "Kitchen Newcomer", 40, 0)]
        [InlineData(20, "Kitchen Newcomer", 40, 50)]
        [InlineData(40, "Home Cook", 120, 0)]
        [InlineData(299, "Recipe Collector", 300, 99)]
        [InlineData(300, "Sous Chef", 700, 0)]
        [InlineData(8000, "Grand Gourmet", 13000, 0)]
        public void Levels_AndProgressToTheNextOne(int score, string name, int nextAt, int percent)
        {
            var level = RecipeScore.LevelFor(score);

            Assert.Equal(name, level.Name);
            Assert.Equal(nextAt, level.NextAt);
            Assert.Equal(percent, level.ProgressPercent);
        }

        [Fact]
        public void BeyondTheLastLevel_ItKeepsGoingWithoutACeiling()
        {
            Assert.Equal("Grand Gourmet II", RecipeScore.LevelFor(13000).Name);
            Assert.Equal("Grand Gourmet III", RecipeScore.LevelFor(18000).Name);
            Assert.Equal("Grand Gourmet X", RecipeScore.LevelFor(8000 + 5000 * 9).Name);
            Assert.True(RecipeScore.LevelFor(1_000_000).NextAt > 1_000_000);
        }

        [Fact]
        public void NegativeScoreIsTreatedAsZero()
        {
            Assert.Equal("Kitchen Newcomer", RecipeScore.LevelFor(-5).Name);
        }
    }
}

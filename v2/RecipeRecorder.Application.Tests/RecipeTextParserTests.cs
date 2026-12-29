using RecipeRecorder.Application.Services;

namespace RecipeRecorder.Application.Tests
{
    public class RecipeTextParserTests
    {
        private const string Cookbook = @"GRANDMA'S PANCAKES
Fluffy pancakes for a lazy Sunday. Serves 4.

INGREDIENTS
2 cups all-purpose
flour
1 tbsp sugar
• 1/2 tsp salt
1 1/2 cups milk
1 egg

DIRECTIONS
1. Mix the dry ingredients in a large
bowl.
2. Whisk the milk and egg together, then
stir into the flour until just combined.
3) Cook on a hot griddle until golden.

Notes
Batter keeps a day in the fridge.";

        [Fact]
        public void Cookbook_PageIsSplitIntoTitleIngredientsAndSteps()
        {
            var dto = RecipeTextParser.Parse(null, Cookbook);

            Assert.Equal("Grandma's Pancakes", dto.RecipeName);
            Assert.Equal(5, dto.Ingredients.Count);
            Assert.Equal(3, dto.Steps.Count);
            Assert.Contains("Fluffy pancakes", dto.RecipeDesc);
            Assert.Contains("Batter keeps", dto.RecipeDesc);
        }

        [Fact]
        public void Ingredients_AreParsedAndWrappedLinesJoined()
        {
            var dto = RecipeTextParser.Parse(null, Cookbook);

            var flour = dto.Ingredients[0];
            Assert.Equal(2, flour.Quantity);
            Assert.Equal("cups", flour.QuantityDesc);
            Assert.Equal("All-purpose flour", flour.Ingredient.IngredientName);

            Assert.Equal(0.5, dto.Ingredients[2].Quantity);
            Assert.Equal(1.5, dto.Ingredients[3].Quantity);
        }

        [Fact]
        public void Steps_LoseTheirNumbersAndWrappedLinesAreJoined()
        {
            var dto = RecipeTextParser.Parse(null, Cookbook);

            Assert.Equal("Mix the dry ingredients in a large bowl.", dto.Steps[0].Instruction);
            Assert.Equal("Whisk the #milk and #egg together, then stir into the #flour until just combined.", dto.Steps[1].Instruction);
            Assert.Equal("Cook on a hot griddle until golden.", dto.Steps[2].Instruction);
        }

        [Fact]
        public void GivenName_IsUsed_AndTheTitleLineIsNotRepeated()
        {
            var dto = RecipeTextParser.Parse("Grandma's Pancakes", Cookbook);

            Assert.Equal("Grandma's Pancakes", dto.RecipeName);
            Assert.DoesNotContain("GRANDMA", dto.RecipeDesc ?? "");
        }

        [Fact]
        public void GuessTitle_ReturnsNullWhenTheTextStartsWithAHeadingOrQuantity()
        {
            Assert.Null(RecipeTextParser.GuessTitle("Ingredients\n2 cups flour"));
            Assert.Null(RecipeTextParser.GuessTitle("2 cups flour\n1 egg"));
            Assert.Equal("Tomato Soup", RecipeTextParser.GuessTitle("Tomato Soup\nIngredients\n1 can tomatoes"));
        }

        [Fact]
        public void WithoutHeadings_QuantityLinesAreIngredientsAndTheRestAreSteps()
        {
            var dto = RecipeTextParser.Parse("Quick eggs", "2 eggs\n1 tbsp butter\nMelt the butter in a pan.\nCrack in the eggs and stir.");

            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Equal(2, dto.Steps.Count);
        }

        [Fact]
        public void UnnumberedSteps_ContinueUntilASentenceEnds()
        {
            var dto = RecipeTextParser.Parse("X", "Directions\nHeat the oven to 200C and line a\ntray with paper.\nBake for 20 minutes.");

            Assert.Equal(2, dto.Steps.Count);
            Assert.Equal("Heat the oven to 200C and line a tray with paper.", dto.Steps[0].Instruction);
        }

        [Fact]
        public void IngredientLineWithoutQuantity_KeepsTheWholeLineAsTheName()
        {
            var dto = RecipeTextParser.Parse("Salad", "Ingredients\nSalt and pepper to taste\nDirections\n1. Toss.");

            var ingredient = Assert.Single(dto.Ingredients);
            Assert.Equal("Salt and pepper", ingredient.Ingredient.IngredientName);
            Assert.Equal("to taste", ingredient.IngredientNameModifier);
            Assert.Equal(1, ingredient.Quantity);
        }

        [Fact]
        public void EmptyText_GivesAnEmptyRecipe()
        {
            var dto = RecipeTextParser.Parse("Nothing", "  \n\n ");

            Assert.Empty(dto.Ingredients);
            Assert.Empty(dto.Steps);
        }
    }
}

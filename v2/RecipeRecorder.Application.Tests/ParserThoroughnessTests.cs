using RecipeRecorder.Application.Services;
using RecipeRecorder.Shared.Classes;

namespace RecipeRecorder.Application.Tests
{
    public class StepIngredientMarkerTests
    {
        private static string Mark(string text, params string[] names) => StepIngredientMarker.Mark(text, names).Text;

        [Fact]
        public void MarksIngredientsByTheirMainWord()
        {
            Assert.Equal("Whisk the #flour and #sugar.", Mark("Whisk the flour and sugar.", "All-purpose flour", "Granulated sugar"));
        }

        [Fact]
        public void MatchesFullNamesWithoutDescriptors_AndPutsTheMarkerOnTheMainWord()
        {
            Assert.Equal("Stir in the freshly ground black #pepper.", Mark("Stir in the freshly ground black pepper.", "Freshly ground black pepper"));
            Assert.Equal("Add the extra virgin olive #oil.", Mark("Add the extra virgin olive oil.", "Extra virgin olive oil"));
        }

        [Theory]
        [InlineData("Crack the egg into a bowl.", "Crack the #egg into a bowl.")]
        [InlineData("Crack the eggs into a bowl.", "Crack the #eggs into a bowl.")]
        [InlineData("Slice the tomato.", "Slice the #tomato.")]
        [InlineData("Halve the tomatoes.", "Halve the #tomatoes.")]
        public void MatchesSingularAndPluralForms(string step, string expected)
        {
            Assert.Equal(expected, Mark(step, step.Contains("egg") ? "Eggs" : "Tomatoes"));
        }

        [Fact]
        public void PortionWords_MarkTheThingBeingCounted()
        {
            Assert.Equal("Fry the #garlic cloves until soft.", Mark("Fry the garlic cloves until soft.", "Garlic cloves"));
            Assert.Equal("Fry the #garlic until soft.", Mark("Fry the garlic until soft.", "Garlic cloves"));
        }

        [Fact]
        public void OnlyWholeWordsMatch()
        {
            Assert.Equal("Boil the water.", Mark("Boil the water.", "Oil"));
            Assert.Equal("Use unsalted butter.", Mark("Use unsalted butter.", "Salt"));
        }

        [Fact]
        public void TooGeneralWordsAreNotMarkedAlone_ButTheFullNameIs()
        {
            Assert.Equal("Add the sauce.", Mark("Add the sauce.", "Soy sauce"));
            Assert.Equal("Add the soy #sauce.", Mark("Add the soy sauce.", "Soy sauce"));
        }

        [Fact]
        public void ExistingMarkersAreKept_AndMarkingTwiceIsSafe()
        {
            var once = Mark("Stir the #flour and the sugar.", "Flour", "Sugar");
            Assert.Equal("Stir the #flour and the #sugar.", once);
            Assert.Equal(once, Mark(once, "Flour", "Sugar"));
        }

        [Fact]
        public void EveryMentionIsMarked_AndTheResultListsTheWords()
        {
            var result = StepIngredientMarker.Mark("Mix the butter, then add more butter and the eggs.", new[] { "Butter", "Eggs" });

            Assert.Equal("Mix the #butter, then add more #butter and the #eggs.", result.Text);
            Assert.Equal(new[] { "butter", "eggs" }, result.Ingredients.Select(i => i.ToLowerInvariant()));
        }

        [Fact]
        public void WithoutIngredients_TheTextIsUnchanged()
        {
            Assert.Equal("Preheat the oven.", Mark("Preheat the oven."));
        }
    }

    public class RecipeTextParserThoroughnessTests
    {
        [Fact]
        public void IngredientLines_HandleNumberWordsPortionsRangesAndNotes()
        {
            var dto = RecipeTextParser.Parse("Test", @"Ingredients
one onion, finely chopped
a pinch of salt
half a lemon
1-2 tbsp olive oil
1 (14 oz) can chopped tomatoes
Parsley, to taste
2 large eggs
Directions
1. Cook.");

            Assert.Equal(7, dto.Ingredients.Count);

            Assert.Equal(1, dto.Ingredients[0].Quantity);
            Assert.Equal("Onion", dto.Ingredients[0].Ingredient.IngredientName);
            Assert.Equal("finely chopped", dto.Ingredients[0].IngredientNameModifier);

            Assert.Equal("pinch", dto.Ingredients[1].QuantityDesc);
            Assert.Equal("Salt", dto.Ingredients[1].Ingredient.IngredientName);

            Assert.Equal(0.5, dto.Ingredients[2].Quantity);
            Assert.Equal("Lemon", dto.Ingredients[2].Ingredient.IngredientName);

            Assert.Equal(1, dto.Ingredients[3].Quantity);
            Assert.Equal("tbsp", dto.Ingredients[3].QuantityDesc);

            Assert.Equal("14 oz", dto.Ingredients[4].IngredientNameModifier);
            Assert.Equal("can", dto.Ingredients[4].QuantityDesc);
            Assert.Equal("Chopped tomatoes", dto.Ingredients[4].Ingredient.IngredientName);

            Assert.Equal("to taste", dto.Ingredients[5].IngredientNameModifier);
            Assert.Equal("Parsley", dto.Ingredients[5].Ingredient.IngredientName);

            Assert.Equal("large", dto.Ingredients[6].QuantityDesc);
        }

        [Fact]
        public void AttachedUnitsAndGarlicCloves_AreNotMisread()
        {
            var dto = RecipeTextParser.Parse("Test", "Ingredients\n400g tomatoes\n2 garlic cloves\nDirections\n1. Cook.");

            Assert.Equal(400, dto.Ingredients[0].Quantity);
            Assert.Equal("g", dto.Ingredients[0].QuantityDesc);
            Assert.Equal("Tomatoes", dto.Ingredients[0].Ingredient.IngredientName);
            Assert.Equal("Garlic cloves", dto.Ingredients[1].Ingredient.IngredientName);
            Assert.Null(dto.Ingredients[1].QuantityDesc);
        }

        [Fact]
        public void GroupLabelsInTheIngredientsAreNotIngredients()
        {
            var dto = RecipeTextParser.Parse("Test", "Ingredients\nFor the sauce:\n1 cup cream\n## For the base\n2 cups flour\nDirections\n1. Cook.");

            Assert.Equal(2, dto.Ingredients.Count);
        }

        [Fact]
        public void StepsMentioningIngredients_AreMarked()
        {
            var dto = RecipeTextParser.Parse("Test", "Ingredients\n2 cups flour\n1 egg\nDirections\n1. Mix the flour with the egg.\n2. Bake.");

            Assert.Equal("Mix the #flour with the #egg.", dto.Steps[0].Instruction);
            Assert.Equal("Bake.", dto.Steps[1].Instruction);
            Assert.Equal(new[] { "flour", "egg" }, StepMarkup.Ingredients(dto.Steps[0].Instruction));
        }

        [Fact]
        public void WithoutHeadings_ADescriptionBeforeTheIngredientsIsKept_AndLaterLinesAreSteps()
        {
            var dto = RecipeTextParser.Parse("Eggs", "A quick breakfast for two.\n2 eggs\nsalt to taste\nCrack the eggs into a pan.\nCook for three minutes.");

            Assert.Equal("A quick breakfast for two.", dto.RecipeDesc);
            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Equal(2, dto.Steps.Count);
            Assert.Equal("Crack the #eggs into a pan.", dto.Steps[0].Instruction);
        }

        [Fact]
        public void NumberedStepsStartingWithADigit_AreNotIngredients()
        {
            var dto = RecipeTextParser.Parse("X", "2 eggs\n1. Crack the eggs.\n2. Fry them.");

            Assert.Single(dto.Ingredients);
            Assert.Equal(2, dto.Steps.Count);
        }
    }

    public class RecipeTextParserFormattingTests
    {
        private const string Pasted = @"## Ignore this bold intro
# Sunday Pancakes
Serves four.
## Ingredients
2 cups flour
## Method
**Make the batter**
1. Mix the flour.
**Cook**
2. Fry.";

        [Fact]
        public void TitleHint_WinsOverEarlierLines()
        {
            Assert.Equal("Sunday Pancakes", RecipeTextParser.GuessTitle(Pasted));
        }

        [Fact]
        public void BoldLineBeforeAnyHeading_IsTheTitleWhenThereIsNoTitleHint()
        {
            Assert.Equal("Tomato Soup", RecipeTextParser.GuessTitle("## Tomato Soup\nA warm bowl.\nIngredients\n1 can tomatoes"));
            Assert.Equal("Tomato Soup", RecipeTextParser.GuessTitle("**Tomato Soup**\nIngredients\n1 can tomatoes"));
        }

        [Fact]
        public void ParsedFromFormattedPaste_HintsAreRemovedAndStageHeadingsKept()
        {
            var dto = RecipeTextParser.Parse(null, Pasted);

            Assert.Equal("Sunday Pancakes", dto.RecipeName);
            Assert.Single(dto.Ingredients);
            Assert.Equal(2, dto.Steps.Count);
            Assert.StartsWith("Make the batter: Mix the #flour", dto.Steps[0].Instruction);
            Assert.StartsWith("Cook: Fry", dto.Steps[1].Instruction);
            Assert.DoesNotContain("#", dto.RecipeDesc ?? "");
        }

        [Fact]
        public void IngredientMarkers_AreNotMistakenForTitleHints()
        {
            Assert.Null(RecipeTextParser.GuessTitle("#flour and sugar"));
            Assert.Equal("Cake", RecipeTextParser.GuessTitle("Cake\n#flour"));
        }
    }
}

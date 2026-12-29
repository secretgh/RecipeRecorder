using RecipeRecorder.Application.Services;

namespace RecipeRecorder.Application.Tests
{
    /// <summary>One test group per recipe layout. See docs/v2/recipe-formats.md.</summary>
    public class RecipeFormatTests
    {
        // ---------------------------------------------------------------- header

        [Fact]
        public void Header_BylineAndMetaGoToTheDescription()
        {
            var dto = RecipeTextParser.Parse(null, @"Lemon Cake
By Jane Smith
Serves 8 | Prep: 10 min | Cook: 40 min
INGREDIENTS
2 cups flour
1 cup sugar
DIRECTIONS
1. Mix.
2. Bake.");

            Assert.Equal("Lemon Cake", dto.RecipeName);
            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Contains("By Jane Smith", dto.RecipeDesc);
            Assert.Contains("Serves 8", dto.RecipeDesc);
        }

        [Fact]
        public void Header_MetaLineIsNotAnIngredientOrTitle()
        {
            var dto = RecipeTextParser.Parse(null, @"Soup
4 servings
2 cups stock
1 onion
Simmer the stock with the onion for twenty minutes.");

            Assert.Equal("Soup", dto.RecipeName);
            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Contains("4 servings", dto.RecipeDesc);
        }

        [Fact]
        public void Header_TextStartingWithAMetaLineHasNoGuessedTitle() =>
            Assert.Null(RecipeTextParser.GuessTitle("Serves 4\n2 cups flour"));

        // ---------------------------------------------------------------- ingredients

        [Fact]
        public void Ingredients_RunningLineIsSplit()
        {
            var dto = RecipeTextParser.Parse(null, @"Easy Bread
Ingredients: 3 cups flour, 1 tsp salt, 1 packet yeast and 1 1/4 cups warm water
Directions: Mix everything. Knead for ten minutes. Let rise for an hour. Bake until golden.");

            Assert.Equal(4, dto.Ingredients.Count);
            Assert.Equal("Flour", dto.Ingredients[0].Ingredient.IngredientName);
            Assert.Equal(3, dto.Ingredients[0].Quantity);
            Assert.Equal(1.25, dto.Ingredients[3].Quantity);
        }

        [Fact]
        public void Ingredients_PieceWithoutQuantityStaysWithThePreviousOne()
        {
            var dto = RecipeTextParser.Parse(null, @"Cake
Ingredients: 2 cups flour, sifted; 1 tsp salt
Method: Mix.");

            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Equal("sifted", dto.Ingredients[0].IngredientNameModifier);
        }

        [Fact]
        public void Ingredients_QuantityLastIsReordered()
        {
            var dto = RecipeTextParser.Parse(null, @"Cookies
Ingredients
Flour - 2 cups
Sugar: 1 cup
Butter .... 100 g
Egg - 1
Directions
Mix and bake.");

            Assert.Equal(4, dto.Ingredients.Count);
            Assert.Equal("Flour", dto.Ingredients[0].Ingredient.IngredientName);
            Assert.Equal("cups", dto.Ingredients[0].QuantityDesc);
            Assert.Equal(100, dto.Ingredients[2].Quantity);
            Assert.Equal("g", dto.Ingredients[2].QuantityDesc);
            Assert.Equal("Egg", dto.Ingredients[3].Ingredient.IngredientName);
        }

        [Fact]
        public void Ingredients_QuantityLastWithoutHeadings()
        {
            var dto = RecipeTextParser.Parse(null, @"Pancakes
Flour - 2 cups
Milk - 1 cup
Egg - 1
Whisk everything together and fry in a hot pan.");

            Assert.Equal(3, dto.Ingredients.Count);
            Assert.Equal(2, dto.Ingredients[0].Quantity);
            Assert.Single(dto.Steps);
        }

        [Fact]
        public void Ingredients_TwoColumnsQuantitiesThenNames()
        {
            var dto = RecipeTextParser.Parse(null, @"Pancakes
Ingredients
2 cups
1 tsp
1
flour
salt
egg
Directions
Mix.");

            Assert.Equal(3, dto.Ingredients.Count);
            Assert.Equal("Flour", dto.Ingredients[0].Ingredient.IngredientName);
            Assert.Equal(2, dto.Ingredients[0].Quantity);
            Assert.Equal("tsp", dto.Ingredients[1].QuantityDesc);
            Assert.Equal("Egg", dto.Ingredients[2].Ingredient.IngredientName);
        }

        [Fact]
        public void Ingredients_TwoColumnsNamesThenQuantities()
        {
            var dto = RecipeTextParser.Parse(null, @"Pancakes
Ingredients
flour
salt
2 cups
1 tsp
Directions
Mix.");

            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Equal("Flour", dto.Ingredients[0].Ingredient.IngredientName);
            Assert.Equal("cups", dto.Ingredients[0].QuantityDesc);
        }

        [Fact]
        public void Ingredients_TwoColumnsWithoutHeadings()
        {
            var dto = RecipeTextParser.Parse(null, @"Pancakes
2 cups
1 tsp
1
flour
salt
egg
Whisk everything together and fry.");

            Assert.Equal(3, dto.Ingredients.Count);
            Assert.Equal("Flour", dto.Ingredients[0].Ingredient.IngredientName);
        }

        [Fact]
        public void Ingredients_PlainNameList()
        {
            var dto = RecipeTextParser.Parse(null, @"Toast
Ingredients
bread, butter, jam
Directions
Toast the bread.");

            Assert.Equal(3, dto.Ingredients.Count);
            Assert.Equal("Butter", dto.Ingredients[1].Ingredient.IngredientName);
        }

        [Fact]
        public void Ingredients_StepsWithoutAHeadingEndTheList()
        {
            var dto = RecipeTextParser.Parse(null, @"Pancakes
Ingredients
2 cups flour
1 cup milk
Whisk the flour and milk together until the batter is smooth, then fry in a pan.");

            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Single(dto.Steps);
        }

        // ---------------------------------------------------------------- ingredients inside the steps

        [Fact]
        public void Inline_IngredientsAreReadFromTheSteps()
        {
            var dto = RecipeTextParser.Parse(null, @"Quick Pancakes
Directions
1. Whisk 2 cups flour and 1 tsp salt in a large bowl.
2. Stir in 1 1/2 cups milk and 2 eggs until smooth.
3. Fry 1/4 cup of batter at a time in a hot pan for 2 minutes per side.");

            var names = dto.Ingredients.Select(i => i.Ingredient.IngredientName).ToList();
            Assert.Equal(new[] { "Flour", "Salt", "Milk", "Eggs" }, names);
            Assert.Equal(2, dto.Ingredients[0].Quantity);
            Assert.Equal("cups", dto.Ingredients[0].QuantityDesc);
            Assert.Equal(1.5, dto.Ingredients[2].Quantity);
            Assert.Equal(2, dto.Ingredients[3].Quantity);
            Assert.Contains("2 cups #flour", dto.Steps[0].Instruction);
        }

        [Fact]
        public void Inline_NoHeadingsAtAll()
        {
            var dto = RecipeTextParser.Parse(null, @"Garlic Butter
Melt 4 tbsp butter in a small pan.
Add 3 cloves garlic, minced, and cook for 1 minute.
Stir in a pinch of salt and serve.");

            var names = dto.Ingredients.Select(i => i.Ingredient.IngredientName).ToList();
            Assert.Contains("Butter", names);
            Assert.Contains("Garlic", names);
            Assert.Contains("Salt", names);
            Assert.Equal(3, dto.Steps.Count);
            Assert.Equal("Garlic", dto.Ingredients.First(i => i.Ingredient.IngredientName == "Garlic").Ingredient.IngredientName);
        }

        [Fact]
        public void Inline_TimesTemperaturesSizesAndEquipmentAreNotIngredients()
        {
            var dto = RecipeTextParser.Parse(null, @"Roast
Method
1. Preheat the oven to 350 degrees F.
2. Place in a 9 inch pan and bake for 20 minutes.
3. Cut into 8 pieces and serve in 2 large bowls.
4. Rest 10 min.");

            Assert.Empty(dto.Ingredients);
        }

        [Fact]
        public void Inline_RepeatedIngredientsAreMerged()
        {
            var dto = RecipeTextParser.Parse(null, @"Cake
Method
1. Mix 1 cup flour with the eggs.
2. Fold in 1 cup flour.
3. Dust with 2 tbsp flour.");

            var flour = Assert.Single(dto.Ingredients);
            Assert.Equal(2, flour.Quantity);
            Assert.Equal("cup", flour.QuantityDesc);
            Assert.Contains("plus 2 tbsp", flour.IngredientNameModifier);
        }

        [Fact]
        public void Inline_AListedIngredientListIsNotReplacedByExtraction()
        {
            var dto = RecipeTextParser.Parse(null, @"Cake
Ingredients
2 cups flour
Directions
1. Mix the flour with 3 eggs.");

            Assert.Single(dto.Ingredients);
        }

        // ---------------------------------------------------------------- steps

        [Fact]
        public void Steps_BulletsEachStartAStep()
        {
            var dto = RecipeTextParser.Parse(null, @"Toast
Ingredients
2 slices bread
Directions
- Put the bread in the toaster
- Wait until golden
- Spread the butter on top");

            Assert.Equal(3, dto.Steps.Count);
        }

        [Fact]
        public void Steps_ParagraphsEachStartAStep()
        {
            var dto = RecipeTextParser.Parse(null, @"Toast
Ingredients
2 slices bread
Directions
Put the bread in the toaster and press
the lever down.

Wait until golden.

Spread butter on top.");

            Assert.Equal(3, dto.Steps.Count);
            Assert.StartsWith("Put the", dto.Steps[0].Instruction);
        }

        [Fact]
        public void Steps_OneParagraphIsSplitIntoSentences()
        {
            var dto = RecipeTextParser.Parse(null, @"Toast
Ingredients
2 slices bread
Directions
Put the bread in the toaster. Wait until golden. It should take 2 minutes. Spread butter on top.");

            Assert.Equal(3, dto.Steps.Count);
            Assert.Contains("It should take", dto.Steps[1].Instruction);
        }

        [Fact]
        public void Steps_AbbreviationsDoNotSplitASentence()
        {
            var dto = RecipeTextParser.Parse(null, @"Toast
Ingredients
2 slices bread
Directions
Add 1 tbsp. Butter to the pan. Fry the bread. Serve hot.");

            Assert.Equal(3, dto.Steps.Count);
            Assert.StartsWith("Add 1 tbsp. Butter", dto.Steps[0].Instruction);
        }

        [Fact]
        public void Steps_NumberedStepsAreNeverSplitIntoSentences()
        {
            var dto = RecipeTextParser.Parse(null, @"Toast
Ingredients
2 slices bread
Directions
1. Toast the bread. Wait until golden. Serve hot.
2. Eat.");

            Assert.Equal(2, dto.Steps.Count);
        }

        // ---------------------------------------------------------------- whole page

        [Fact]
        public void Page_IngredientsMixedInWithTheStepsStayInOrder()
        {
            var dto = RecipeTextParser.Parse(null, @"Pancakes
2 cups flour
1 tsp salt
Mix the flour and salt in a bowl.
1 cup milk
Whisk in the milk until smooth.");

            Assert.Equal(3, dto.Ingredients.Count);
            Assert.Equal(2, dto.Steps.Count);
            Assert.Contains("#flour", dto.Steps[0].Instruction);
            Assert.Contains("#milk", dto.Steps[1].Instruction);
        }

        [Fact]
        public void Page_HeadingVariants()
        {
            var dto = RecipeTextParser.Parse(null, @"Cake
Ingredient List
2 cups flour
Cooking Instructions
1. Bake.");

            Assert.Single(dto.Ingredients);
            Assert.Single(dto.Steps);
        }
    }
}

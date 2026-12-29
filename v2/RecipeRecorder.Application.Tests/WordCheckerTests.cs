using RecipeRecorder.Application.Services;

namespace RecipeRecorder.Application.Tests
{
    public class RecipeWordCheckerTests
    {
        private static string? Suggest(string text, params string[] extra) =>
            RecipeWordChecker.Check(text, extra).FirstOrDefault()?.Replacement;

        [Theory]
        [InlineData("Sift the flou", "flour")]
        [InlineData("2 tablespo of sugar", "tablespoon")]
        [InlineData("add 1 teaspo salt", "teaspoon")]
        [InlineData("Stir for 5 minuts", "minutes")]
        [InlineData("1 cup of sugor", "sugar")]
        [InlineData("Preheat the oven then bakng", "baking")]
        public void CutShortOrMisreadWords_GetASuggestion(string text, string expected)
        {
            Assert.Equal(expected, Suggest(text));
        }

        [Fact]
        public void CorrectWords_AndTheirPluralsAndEndings_AreNotFlagged()
        {
            Assert.Empty(RecipeWordChecker.Check("Chop the onions and tomatoes, then simmered the sauces gently while stirring."));
        }

        [Fact]
        public void UnknownWordsWithNoCloseMatch_AreLeftAlone()
        {
            Assert.Empty(RecipeWordChecker.Check("Grandma Zeldas famous recipe from Kalamazoo."));
        }

        [Fact]
        public void UsersIngredientNames_AreKnownWordsAndSuggestions()
        {
            Assert.Empty(RecipeWordChecker.Check("Add the harissa", new[] { "Harissa paste" }));
            Assert.Equal("harissa", Suggest("Add the haris", "Harissa paste"));
            Assert.Equal("harissa", Suggest("Add the harisa", "Harissa paste"));
        }

        [Fact]
        public void TheSuggestionKeepsTheCaseOfTheWord()
        {
            Assert.Equal("Flour", Suggest("Flou and sugar"));
            Assert.Equal("FLOUR", Suggest("FLOU"));
        }

        [Fact]
        public void AmbiguousCutOffWords_AreNotGuessed()
        {
            // "chop" starts both "chopped" and "chopping"? only base words are matched, so make a real ambiguity.
            Assert.Empty(RecipeWordChecker.Check("Add the cock", new[] { "cockles", "cockerel" }));
        }

        [Fact]
        public void Apply_ReplacesWholeWordsOnly()
        {
            Assert.Equal("flour and flours and floury", RecipeWordChecker.Apply("flou and flours and floury", "flou", "flour"));
            Assert.Equal("Sift flour twice. flour!", RecipeWordChecker.Apply("Sift flou twice. flou!", "flou", "flour"));
        }

        [Fact]
        public void EachWordIsReportedOnce()
        {
            Assert.Single(RecipeWordChecker.Check("flou flou Flou"));
        }
    }

    public class OcrCleanupTests
    {
        [Fact]
        public void HyphenatedLineBreaks_AreJoined()
        {
            Assert.Equal("Mix the ingredients well", OcrCleanup.Fix("Mix the ingre-\ndients well"));
            Assert.Equal("a well-known recipe", OcrCleanup.Fix("a well-known recipe"));
        }

        [Fact]
        public void LigaturesAndCurlyQuotes_AreNormalised()
        {
            Assert.Equal("fine flour", OcrCleanup.Fix("\uFB01ne \uFB02our"));
            Assert.Equal("Grandma's", OcrCleanup.Fix("Grandma\u2019s"));
        }

        [Theory]
        [InlineData("l/2 cup milk", "1/2 cup milk")]
        [InlineData("1 l/2 cups flour", "1 1/2 cups flour")]
        [InlineData("l cup sugar", "1 cup sugar")]
        [InlineData("Bake for 1O minutes", "Bake for 10 minutes")]
        [InlineData("Heat to 35O degrees", "Heat to 350 degrees")]
        public void LettersStandingInForDigits_AreFixed(string input, string expected)
        {
            Assert.Equal(expected, OcrCleanup.Fix(input));
        }

        [Fact]
        public void NormalWordsWithLettersOAndL_AreNotChanged()
        {
            Assert.Equal("Olive oil, 2 tbsp. Lightly oil the pan. 1 cup of Oats", OcrCleanup.Fix("Olive oil, 2 tbsp. Lightly oil the pan. 1 cup of Oats"));
        }

        [Fact]
        public void EmptyInput_GivesEmptyText()
        {
            Assert.Equal("", OcrCleanup.Fix(null));
        }
    }
}

using RecipeRecorder.Application.Services;

namespace RecipeRecorder.Application.Tests
{
    public class OcrLayoutTests
    {
        [Fact]
        public void LargeLines_BecomeTitleAndHeadings()
        {
            var text = OcrLayout.ToText(new List<OcrLine>
            {
                new("PANCAKES", 60),
                new("Fluffy and quick", 20),
                new("INGREDIENTS", 34),
                new("2 cups flour", 20),
                new("1 egg", 21),
                new("Mix everything together.", 20)
            });

            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            Assert.Equal("# PANCAKES", lines[0]);
            Assert.Equal("Fluffy and quick", lines[1]);
            Assert.Equal("## INGREDIENTS", lines[2]);
            Assert.Equal("2 cups flour", lines[3]);
        }

        [Fact]
        public void SameSizeText_GetsNoHints()
        {
            var text = OcrLayout.ToText(Enumerable.Range(1, 6).Select(i => new OcrLine($"Line number {i}", 20)).ToList());
            Assert.DoesNotContain("#", text);
        }

        [Fact]
        public void FewLines_AreNotComparedBecauseThereIsNoTypicalSize()
        {
            var text = OcrLayout.ToText(new List<OcrLine> { new("Soup", 50), new("Hot.", 20) });
            Assert.DoesNotContain("#", text);
        }

        [Fact]
        public void LongOrNumberedLargeLines_AreNotTitles()
        {
            var text = OcrLayout.ToText(new List<OcrLine>
            {
                new("12 SERVINGS", 50),
                new("a b c d e f g h i j k l m n o p", 50),
                new("body one", 20), new("body two", 20), new("body three", 20), new("body four", 20)
            });
            Assert.DoesNotContain("#", text);
        }

        [Fact]
        public void PhotoTextWithTitleHint_FeedsTheParser()
        {
            var text = OcrLayout.ToText(new List<OcrLine>
            {
                new("LEMON CAKE", 60), new("Ingredients", 30), new("2 cups flour", 20), new("3 eggs", 20),
                new("Directions", 30), new("1. Mix the flour and eggs.", 20), new("2. Bake.", 20)
            });

            var dto = RecipeTextParser.Parse(null, text);

            Assert.Equal("Lemon Cake", dto.RecipeName);
            Assert.Equal(2, dto.Ingredients.Count);
            Assert.Equal("Mix the #flour and #eggs.", dto.Steps[0].Instruction);
        }
    }
}

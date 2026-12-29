using System.Text.RegularExpressions;

namespace RecipeRecorder.Shared.Classes
{
    /// <summary>
    /// The step text markers: <c>#ingredient</c> marks one word as an ingredient and <c>@15min</c> marks a time.
    /// This is the single place that reads them, shared by the step editor and the importers.
    /// </summary>
    public static class StepMarkup
    {
        private static readonly Regex IngredientMarker = new(@"#(\w+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TimeMarker = new(
            @"(@\d+)(?:\s?(mins|min|minute|minutes|hr|hour|hours|sec|second|seconds))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>The ingredient words marked with # in <paramref name="text"/>, in order, without repeats.</summary>
        public static List<string> Ingredients(string? text) =>
            string.IsNullOrEmpty(text)
                ? new List<string>()
                : IngredientMarker.Matches(text).Select(m => m.Groups[1].Value)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>The times marked with @ in <paramref name="text"/>, such as <c>@15 min</c>.</summary>
        public static List<string> Times(string? text) =>
            string.IsNullOrEmpty(text)
                ? new List<string>()
                : TimeMarker.Matches(text).Select(m => m.Value).ToList();

        public static ParsedStepData Parse(int stepNumber, string? text) => new()
        {
            StepNumber = stepNumber,
            OriginalText = text ?? string.Empty,
            Ingredients = Ingredients(text),
            Times = Times(text)
        };
    }
}

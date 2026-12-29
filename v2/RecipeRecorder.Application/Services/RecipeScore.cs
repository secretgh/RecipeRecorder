using System.Text.RegularExpressions;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// The recipe score: a fun, uncapped measure of how much goes into a recipe.
    /// <code>score = round((ingredients + steps) x (1 + words / 100))</code>
    /// where <c>words</c> counts the words in the recipe's name, description, ingredient lines and steps.
    /// More ingredients, more steps and more to read all raise it, and there is no maximum.
    /// The global score is the sum of every recipe's score. This class is the only place the formula lives.
    /// </summary>
    public static class RecipeScore
    {
        /// <summary>How many words add one more "x" to the multiplier. 100 words doubles the item count.</summary>
        public const double WordsPerMultiplier = 100.0;

        public record Tier(string Name, string BadgeClass, string Icon);

        public record RankedRecipe(int Id, string Name, int Score);

        public record Level(string Name, int Number, int StartsAt, int NextAt, string NextName, int ProgressPercent);

        public record Summary(
            int GlobalScore,
            int RecipeCount,
            double AverageScore,
            int IngredientLines,
            int DistinctIngredientsUsed,
            int Steps,
            int Words,
            IReadOnlyList<RankedRecipe> Top,
            Level Level);

        // ------------------------------------------------------------------ one recipe

        public static int Calculate(RecipeDto recipe)
        {
            var items = recipe.Ingredients.Count + recipe.Steps.Count;
            return (int)Math.Round(items * (1 + CountWords(recipe) / WordsPerMultiplier), MidpointRounding.AwayFromZero);
        }

        /// <summary>Words in the name, description, ingredient lines and steps. The # and @ markers are not counted.</summary>
        public static int CountWords(RecipeDto recipe)
        {
            var total = CountWords(recipe.RecipeName) + CountWords(recipe.RecipeDesc);

            foreach (var i in recipe.Ingredients)
                total += CountWords(i.QuantityDesc) + CountWords(i.Ingredient?.IngredientName) + CountWords(i.IngredientNameModifier)
                         + (i.Quantity > 0 ? 1 : 0);

            foreach (var s in recipe.Steps)
                total += CountWords(s.Instruction) + CountWords(s.SubText);

            return total;
        }

        public static int CountWords(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            var clean = text.Replace("#", "").Replace("@", "");
            return clean.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));
        }

        public static Tier TierFor(int score) => score switch
        {
            < 20 => new Tier("Quick bite", "bg-secondary", "bi-lightning"),
            < 50 => new Tier("Everyday", "bg-info text-dark", "bi-cup-hot"),
            < 100 => new Tier("Hearty", "bg-success", "bi-fire"),
            < 200 => new Tier("Feast", "bg-warning text-dark", "bi-stars"),
            _ => new Tier("Showstopper", "bg-danger", "bi-trophy-fill")
        };

        // ------------------------------------------------------------------ all recipes

        public static Summary Summarize(IReadOnlyCollection<RecipeDto> recipes, int top = 3)
        {
            var ranked = recipes.Select(r => new RankedRecipe(r.Id, r.RecipeName, Calculate(r))).ToList();
            var global = ranked.Sum(r => r.Score);

            var distinct = recipes
                .SelectMany(r => r.Ingredients)
                .Select(i => (i.Ingredient?.IngredientName ?? "").Trim().ToLowerInvariant())
                .Where(n => n.Length > 0)
                .Distinct()
                .Count();

            return new Summary(
                GlobalScore: global,
                RecipeCount: recipes.Count,
                AverageScore: recipes.Count == 0 ? 0 : Math.Round((double)global / recipes.Count, 1),
                IngredientLines: recipes.Sum(r => r.Ingredients.Count),
                DistinctIngredientsUsed: distinct,
                Steps: recipes.Sum(r => r.Steps.Count),
                Words: recipes.Sum(CountWords),
                Top: ranked.OrderByDescending(r => r.Score).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Take(top).ToList(),
                Level: LevelFor(global));
        }

        // ------------------------------------------------------------------ levels

        /// <summary>The score at which each level starts. After the last one a new level starts every <see cref="BeyondStep"/> points.</summary>
        private static readonly (int Start, string Name)[] Levels =
        {
            (0, "Kitchen Newcomer"),
            (40, "Home Cook"),
            (120, "Recipe Collector"),
            (300, "Sous Chef"),
            (700, "Head Chef"),
            (1500, "Master Chef"),
            (3500, "Culinary Legend"),
            (8000, "Grand Gourmet")
        };

        public const int BeyondStep = 5000;

        public static Level LevelFor(int globalScore)
        {
            globalScore = Math.Max(0, globalScore);

            var index = 0;
            for (var i = 0; i < Levels.Length; i++)
                if (globalScore >= Levels[i].Start) index = i;

            int start, next, number;
            string name, nextName;

            if (index < Levels.Length - 1)
            {
                start = Levels[index].Start;
                next = Levels[index + 1].Start;
                name = Levels[index].Name;
                nextName = Levels[index + 1].Name;
                number = index + 1;
            }
            else
            {
                // The top level keeps going: Grand Gourmet, then II, III and so on, with no ceiling.
                var last = Levels[^1];
                var extra = (globalScore - last.Start) / BeyondStep;
                start = last.Start + extra * BeyondStep;
                next = start + BeyondStep;
                name = extra == 0 ? last.Name : $"{last.Name} {ToRoman(extra + 1)}";
                nextName = $"{last.Name} {ToRoman(extra + 2)}";
                number = Levels.Length + extra;
            }

            var percent = (int)Math.Clamp((globalScore - start) * 100.0 / (next - start), 0, 100);
            return new Level(name, number, start, next, nextName, percent);
        }

        private static string ToRoman(int n)
        {
            var map = new (int Value, string Symbol)[] { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
            var sb = new System.Text.StringBuilder();
            foreach (var (value, symbol) in map)
                while (n >= value) { sb.Append(symbol); n -= value; }
            return sb.ToString();
        }
    }
}

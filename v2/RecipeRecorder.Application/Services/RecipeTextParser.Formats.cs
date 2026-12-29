using System.Text.RegularExpressions;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// The layouts home recipes are written in, one set per section of a recipe. See docs/v2/recipe-formats.md.
    /// <list type="bullet">
    /// <item><b>Header:</b> marked title, plain first line, title in capitals; byline ("By Jane", "From the kitchen of");
    /// meta line ("Serves 4", "Prep: 10 min | Cook: 20 min"); intro paragraph.</item>
    /// <item><b>Ingredients:</b> list with the quantity first; list with the quantity last ("Flour - 2 cups");
    /// quantities and names in two columns; one running line ("2 cups flour, 1 tsp salt, 1 egg"); plain names;
    /// groups ("For the sauce:"); no list at all (ingredients only appear inside the steps).</item>
    /// <item><b>Steps:</b> numbered; bulleted; one per line or per paragraph; one paragraph of sentences;
    /// stages with a heading.</item>
    /// <item><b>Whole page:</b> headed sections; no headings (quantity lines, then steps); ingredients mixed in with
    /// the steps; steps only, with each ingredient and its quantity written in the step.</item>
    /// </list>
    /// </summary>
    public static partial class RecipeTextParser
    {
        // ------------------------------------------------------------------ shared patterns

        private const string UnitWords =
            "cups?|tablespoons?|tbsps?|teaspoons?|tsps?|ounces?|oz|pounds?|lbs?|grams?|g|kilograms?|kg|milliliters?|ml|liters?|l|" +
            "pinch(?:es)?|dash(?:es)?|cloves?|slices?|cans?|stalks?|sprigs?|handfuls?|knob|splash|bunch(?:es)?|sticks?|" +
            "packets?|packages?|jars?|bottles?|drops?";

        private const string NumberPattern =
            @"(?:\d+\s+\d+/\d+|\d+/\d+|\d+(?:\.\d+)?\s*[\u00BC-\u00BE\u2150-\u215E]|[\u00BC-\u00BE\u2150-\u215E]|\d+(?:\.\d+)?)";

        private const string NumberWordsOnly = "one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|half";

        private static readonly Regex QuantityOnly = new(
            $@"^{NumberPattern}(?:\s*(?:{UnitWords})\b\.?)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // ------------------------------------------------------------------ header: meta line and byline

        private static readonly Regex MetaLine = new(
            @"^(?:(?:serves|servings?|makes|yields?)\s*[:\-]?\s*(?:about\s+|approx\w*\s+)?\d" +
            @"|(?:prep|preparation|cook|cooking|total|ready in|active|bake|baking|chill|rest)(?:\s+time)?\s*[:\-]\s*\S" +
            @"|(?:prep|cook|total)(?:\s+time)?\s+\d" +
            @"|(?:difficulty|calories|course|cuisine|category|yield|servings?|serves|time)\s*:\s*\S" +
            @"|\d+\s*(?:servings?|portions?|people|minutes?|mins?|hours?|hrs?|calories|kcal|cals?)\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BylineLine = new(
            @"^(?:(?:By|BY)\s+\p{Lu}|(?i:recipe by|recipe from|from the kitchen of|adapted from|submitted by|contributed by|courtesy of|photo by)\s+\S|(?i:author|source|credit|credits)\s*:\s*\S)",
            RegexOptions.Compiled);

        /// <summary>"Serves 4", "Prep: 10 min | Cook: 20 min", "4 servings". Belongs to the description.</summary>
        private static bool IsMeta(string line) => MetaLine.IsMatch(line);

        /// <summary>"By Jane Smith", "From the kitchen of Grandma", "Source: a cookbook".</summary>
        private static bool IsByline(string line) => BylineLine.IsMatch(line);

        // ------------------------------------------------------------------ ingredients: one running line

        /// <summary>
        /// Splits "2 cups flour, 1 tsp salt and 1 egg" into one ingredient per piece. A piece that has no quantity
        /// ("sifted") is added to the one before it ("flour, sifted"). Returns the line unchanged when fewer than
        /// <paramref name="minimumQuantities"/> pieces start with a quantity.
        /// </summary>
        private static List<string> SplitInlineRun(string line, int minimumQuantities)
        {
            var pieces = SplitTopLevel(line, ';');
            if (pieces.Count < 2) pieces = SplitTopLevel(line, ',');

            var expanded = new List<string>();
            foreach (var piece in pieces)
                expanded.AddRange(Regex.Split(piece, $@"\s+and\s+(?={NumberPattern}\b)", RegexOptions.IgnoreCase));

            var result = new List<string>();
            var quantities = 0;
            foreach (var raw in expanded)
            {
                var piece = Regex.Replace(raw.Trim(), @"^and\s+", "", RegexOptions.IgnoreCase).Trim().TrimEnd('.');
                if (piece.Length == 0) continue;
                if (StartsLikeIngredient(piece)) { result.Add(piece); quantities++; }
                else if (result.Count > 0) result[^1] = result[^1] + ", " + piece;
                else result.Add(piece);
            }
            return quantities >= minimumQuantities ? result : new List<string> { line };
        }

        /// <summary>"salt, pepper, butter": a run of short names with no quantities under an Ingredients heading.</summary>
        private static List<string> SplitPlainNames(string line)
        {
            if (Regex.IsMatch(line, @"\d") || Regex.IsMatch(line, @"[\.!?]$")) return new List<string> { line };
            var pieces = SplitTopLevel(line, ',').Select(p => Regex.Replace(p.Trim(), @"^(?:and|or)\s+", "", RegexOptions.IgnoreCase)).Where(p => p.Length > 0).ToList();
            return pieces.Count >= 3 && pieces.All(p => WordCount(p) <= 4) ? pieces : new List<string> { line };
        }

        private static List<string> SplitTopLevel(string text, char separator)
        {
            var parts = new List<string>();
            var depth = 0;
            var start = 0;
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c == '(') depth++;
                else if (c == ')' && depth > 0) depth--;
                else if (c == separator && depth == 0) { parts.Add(text[start..i]); start = i + 1; }
            }
            parts.Add(text[start..]);
            return parts;
        }

        // ------------------------------------------------------------------ ingredients: quantity last

        private static readonly Regex NameFirst = new(
            $@"^(?<name>\p{{L}}[\p{{L}}\s'\-]{{1,40}}?)\s*(?:[:\u2013\u2014\-]|\.{{2,}}|\s{{2,}})\s*(?<q>{NumberPattern}(?:\s*(?:{UnitWords})\b\.?)?)\s*(?<rest>[,(].*)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>"Flour - 2 cups" or "Sugar: 1 cup" becomes "2 cups Flour". Null when the line is not in that layout.</summary>
        private static string? NameFirstToQuantityFirst(string line)
        {
            var m = NameFirst.Match(line);
            if (!m.Success) return null;
            var rest = m.Groups["rest"].Success ? m.Groups["rest"].Value.Trim() : "";
            var separator = rest.StartsWith(',') ? "" : (rest.Length > 0 ? " " : "");
            return $"{m.Groups["q"].Value.Trim()} {m.Groups["name"].Value.Trim()}{separator}{rest}";
        }

        /// <summary>Rewrites quantity-last lines. Inside an ingredient section every match counts; elsewhere only runs of three or more.</summary>
        private static List<Line> NormalizeNameFirstRuns(List<Line> lines)
        {
            var result = new List<Line>(lines);
            var i = 0;
            while (i < result.Count)
            {
                var j = i;
                while (j < result.Count && result[j].Hint == Hint.None && NameFirstToQuantityFirst(result[j].Text) != null) j++;
                if (j - i >= 3)
                    for (var k = i; k < j; k++) result[k] = result[k] with { Text = NameFirstToQuantityFirst(result[k].Text)! };
                i = Math.Max(j, i + 1);
            }
            return result;
        }

        // ------------------------------------------------------------------ ingredients: two columns

        /// <summary>
        /// OCR of a two-column list reads the quantity column and then the name column:
        /// "2 cups / 1 tsp / 1 / flour / salt / egg". When a block of quantity-only lines is followed by the same number of
        /// name lines, each quantity is joined to the name at the same position. With <paramref name="namesFirst"/> the
        /// order may also be names, then quantities.
        /// </summary>
        private static List<string> ZipColumns(List<string> lines, int minimum, bool namesFirst)
        {
            var result = new List<string>();
            var i = 0;
            while (i < lines.Count)
            {
                var q = i;
                while (q < lines.Count && QuantityOnly.IsMatch(lines[q])) q++;
                var count = q - i;
                if (count >= minimum && q + count <= lines.Count
                    && Enumerable.Range(q, count).All(k => IsNameOnly(lines[k])))
                {
                    for (var k = 0; k < count; k++) result.Add(lines[i + k] + " " + lines[q + k]);
                    i = q + count;
                    continue;
                }

                if (namesFirst)
                {
                    var n = i;
                    while (n < lines.Count && IsNameOnly(lines[n])) n++;
                    var names = n - i;
                    if (names >= minimum && n + names <= lines.Count
                        && Enumerable.Range(n, names).All(k => QuantityOnly.IsMatch(lines[k])))
                    {
                        for (var k = 0; k < names; k++) result.Add(lines[n + k] + " " + lines[i + k]);
                        i = n + names;
                        continue;
                    }
                }

                result.Add(lines[i]);
                i++;
            }
            return result;
        }

        private static bool IsNameOnly(string line) =>
            !Regex.IsMatch(line, @"\d") && WordCount(line) <= 5 && !Regex.IsMatch(line, @"[\.!?]$") && Regex.IsMatch(line, @"\p{L}{2}");

        private static List<Line> ZipColumns(List<Line> lines)
        {
            // Hinted lines (titles and headings) break a column, so zip each run of plain lines on its own.
            var result = new List<Line>();
            var run = new List<Line>();
            void Flush()
            {
                var zipped = ZipColumns(run.Select(l => l.Text).ToList(), 3, namesFirst: false);
                if (zipped.Count == run.Count) result.AddRange(run);
                else result.AddRange(zipped.Select(t => new Line(t, Hint.None)));
                run.Clear();
            }
            foreach (var line in lines)
            {
                if (line.Hint == Hint.None) run.Add(line);
                else { Flush(); result.Add(line); }
            }
            Flush();
            return result;
        }

        // ------------------------------------------------------------------ ingredients written inside the steps

        private static readonly Regex InlineIngredient = new(
            $@"(?<![\w#@/.\-])(?<q>{NumberPattern}|\b(?:{NumberWordsOnly})\b|\ban?(?=\s+(?:{UnitWords})\b))" +
            $@"(?:\s*(?:-|\u2013|to|or)\s*{NumberPattern})?(?:\s*(?<u>{UnitWords})\b\.?)?(?:\s+of)?\s+(?:(?:the|an?|your|more)\s+)?" +
            @"(?<name>[A-Za-z][A-Za-z'\-]*(?:\s+[A-Za-z][A-Za-z'\-]*){0,4})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex WordToken = new(@"[A-Za-z][A-Za-z'\-]*", RegexOptions.Compiled);

        private static readonly HashSet<string> NameStopWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "and", "or", "with", "into", "in", "to", "until", "till", "then", "for", "over", "on", "at", "from", "by", "the",
            "a", "an", "of", "is", "are", "was", "together", "well", "while", "so", "that", "which", "if", "when", "before",
            "after", "separately", "each", "per", "using", "through", "about", "plus", "but", "as", "it", "them", "more",
            "add", "stir", "mix", "beat", "whisk", "combine", "bake", "cook", "pour", "heat", "bring", "let", "place", "set",
            "serve", "season", "simmer", "boil", "fold", "knead", "roll", "cut", "remove", "drain", "cover", "reduce",
            "transfer", "sprinkle", "spread", "toss", "blend", "stirring", "mixing", "whisking", "adding"
        };

        private static readonly HashSet<string> NameDescriptors = new(StringComparer.OrdinalIgnoreCase)
        {
            "chopped", "minced", "diced", "sliced", "grated", "shredded", "crushed", "melted", "softened", "beaten", "sifted",
            "peeled", "cooked", "toasted", "mashed", "cubed", "halved", "drained", "rinsed", "thawed", "divided", "packed",
            "heaping", "finely", "roughly", "freshly", "thinly", "coarsely", "lightly"
        };

        /// <summary>A number followed by one of these is a time, temperature or size, not an ingredient.</summary>
        private static readonly HashSet<string> NotIngredientNouns = new(StringComparer.OrdinalIgnoreCase)
        {
            "minute", "minutes", "min", "mins", "hour", "hours", "hr", "hrs", "second", "seconds", "sec", "degree", "degrees",
            "inch", "inches", "cm", "mm", "time", "times", "day", "days", "week", "weeks", "percent", "pieces", "piece",
            "portions", "wedges", "squares", "strips", "cubes", "balls", "rounds", "rings", "batches", "parts", "layers",
            "servings", "equal", "even", "sections", "halves", "step", "steps",
            "bowl", "bowls", "pan", "pans", "pot", "pots", "skillet", "skillets", "sheet", "sheets", "dish", "dishes",
            "plate", "plates", "tray", "trays", "saucepan", "saucepans", "tin", "tins", "rack", "racks", "whisk", "spoon", "spoons", "fork"
        };

        /// <summary>Things made during the recipe, not bought. "1/4 cup batter" is not a new ingredient.</summary>
        private static readonly HashSet<string> IntermediateNouns = new(StringComparer.OrdinalIgnoreCase)
        {
            "batter", "dough", "mixture", "mix", "filling", "sauce", "liquid", "paste", "syrup", "glaze", "icing", "frosting"
        };

        /// <summary>
        /// Finds "2 cups flour" style mentions in one step ("Whisk 2 cups flour and 1 tsp salt"). Returns lines such as
        /// "2 cups flour" and "1 tsp salt" for <see cref="ParseIngredient"/>. Times ("20 minutes"), temperatures
        /// ("350 degrees"), sizes ("9 inch pan") and equipment ("2 large bowls") are skipped.
        /// </summary>
        private static IEnumerable<string> ExtractInlineIngredients(string step)
        {
            var text = Regex.Replace(step, @"^[^:]{1,40}:\s+", ""); // "Make the batter: ..." stage prefix
            var position = 0;
            while (position < text.Length)
            {
                var m = InlineIngredient.Match(text, position);
                if (!m.Success) yield break;

                var nameGroup = m.Groups["name"];
                position = nameGroup.Index;                               // never re-read the quantity, and always advance

                var tokens = WordToken.Matches(nameGroup.Value).Cast<Match>().ToList();
                var kept = new List<Match>();
                foreach (var token in tokens)
                {
                    if (NameStopWords.Contains(token.Value)) break;
                    kept.Add(token);
                }
                if (kept.Count == 0) continue;

                var leading = new List<string>();
                var trailing = new List<string>();
                var core = new List<Match>(kept);
                while (core.Count > 1 && NameDescriptors.Contains(core[0].Value)) { leading.Add(core[0].Value); core.RemoveAt(0); }
                while (core.Count > 1 && NameDescriptors.Contains(core[^1].Value)) { trailing.Insert(0, core[^1].Value); core.RemoveAt(core.Count - 1); }

                var unit = m.Groups["u"].Success ? m.Groups["u"].Value : "";
                var name = string.Join(" ", core.Select(t => t.Value));
                position = nameGroup.Index + kept[^1].Index + kept[^1].Length;

                if (core.All(t => t.Length == 1)) continue;                                          // "9 x 13"
                if (unit.Length == 0 && NotIngredientNouns.Contains(core[0].Value)) continue;        // "20 minutes"
                if (NotIngredientNouns.Contains(core[^1].Value) && !Regex.IsMatch(unit, "^(?:slices?)$", RegexOptions.IgnoreCase)) continue;
                if (NameDescriptors.Contains(name)) continue;
                if (core.Count == 1 && IntermediateNouns.Contains(name)) continue;                   // "1/4 cup of batter"

                var q = m.Groups["q"].Value.Trim();
                if (Regex.IsMatch(q, "^an?$", RegexOptions.IgnoreCase)) q = "1";
                else if (Regex.IsMatch(q, "^half$", RegexOptions.IgnoreCase)) q = "0.5";
                else if (NumberWords.TryGetValue(q, out var digits)) q = digits;

                var modifiers = leading.Concat(trailing).ToList();
                yield return $"{q}{(unit.Length > 0 ? " " + unit : "")} {name}{(modifiers.Count > 0 ? ", " + string.Join(" ", modifiers) : "")}";
            }
        }

        // ------------------------------------------------------------------ merging repeated ingredients

        /// <summary>
        /// The same ingredient listed twice ("1 cup flour" in one step and "2 tbsp flour" in another, or in two groups)
        /// becomes one row. Same unit: quantities are added. Different unit: the first row stays and the second is
        /// noted in its modifier ("plus 2 tbsp").
        /// </summary>
        private static List<RecipeIngredientDto> MergeDuplicates(List<RecipeIngredientDto> ingredients)
        {
            var result = new List<RecipeIngredientDto>();
            foreach (var ingredient in ingredients)
            {
                var key = Key(ingredient.Ingredient.IngredientName);
                var existing = result.FirstOrDefault(r => Key(r.Ingredient.IngredientName) == key);
                if (existing == null) { result.Add(ingredient); continue; }

                if (string.Equals(existing.QuantityDesc ?? "", ingredient.QuantityDesc ?? "", StringComparison.OrdinalIgnoreCase))
                    existing.Quantity += ingredient.Quantity;
                else
                {
                    var extra = $"plus {ingredient.Quantity:0.##}{(string.IsNullOrWhiteSpace(ingredient.QuantityDesc) ? "" : " " + ingredient.QuantityDesc)}";
                    existing.IngredientNameModifier = string.IsNullOrWhiteSpace(existing.IngredientNameModifier)
                        ? extra : existing.IngredientNameModifier + ", " + extra;
                }
            }
            return result;

            static string Key(string name) => Regex.Replace(name.Trim().ToLowerInvariant(), @"(?:es|s)$", "");
        }

        // ------------------------------------------------------------------ steps written as one paragraph

        private static readonly HashSet<string> AbbreviationsBeforeCapital = new(StringComparer.OrdinalIgnoreCase)
        {
            "tbsp", "tsp", "oz", "lb", "lbs", "approx", "ca", "vs", "e.g", "i.e", "no", "pkg", "doz"
        };

        private static readonly Regex PronounStart = new(@"^(?:it|this|that|they|these|those|you)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// A step with three or more sentences ("Preheat the oven. Mix the flour. Bake for 20 minutes.") is split into one
        /// step per sentence. A sentence that begins with "It", "This", "They" and similar stays with the one before it.
        /// </summary>
        private static List<string> SplitParagraphStep(string step)
        {
            var sentences = new List<string>();
            var start = 0;
            for (var i = 0; i < step.Length - 2; i++)
            {
                if (step[i] is not ('.' or '!' or '?') || step[i + 1] != ' ') continue;

                var next = step.Substring(i + 2).TrimStart();
                if (next.Length == 0 || !(char.IsUpper(next[0]) || next[0] == '"')) continue;

                var wordStart = step.LastIndexOf(' ', i) + 1;
                var word = step[wordStart..i];
                if (step[i] == '.' && (AbbreviationsBeforeCapital.Contains(word) || word.Length == 1)) continue;

                sentences.Add(step[start..(i + 1)].Trim());
                start = i + 2;
            }
            sentences.Add(step[start..].Trim());

            if (sentences.Count < 3) return new List<string> { step };

            var result = new List<string>();
            foreach (var sentence in sentences.Where(s => s.Length > 0))
            {
                if (result.Count > 0 && PronounStart.IsMatch(sentence)) result[^1] += " " + sentence;
                else result.Add(sentence);
            }
            return result;
        }
    }
}

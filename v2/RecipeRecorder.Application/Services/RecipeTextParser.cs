using System.Text.RegularExpressions;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// Turns the plain text of a recipe (pasted, or read from a photo by OCR) into a <see cref="RecipeDto"/>.
    /// <list type="bullet">
    /// <item>Finds headings such as "Ingredients" and "Directions", and the title above them.</item>
    /// <item>Reads formatting hints: a line starting with <c># </c> is a title (large text) and a line starting with
    /// <c>## </c> or wrapped in <c>**</c> is a heading (bold text). The paste box adds these when a recipe is pasted
    /// from a web page or document that has different fonts, and the photo reader adds <c># </c> to large lines.
    /// A <c>#</c> directly in front of a word (<c>#flour</c>) is the ingredient marker and is not a hint.</item>
    /// <item>Recognises ingredient lines by their quantity ("2 cups flour", "one onion", "a pinch of salt", "1-2 tbsp oil")
    /// and by phrases such as "to taste".</item>
    /// <item>Joins lines that OCR split in the middle of a sentence.</item>
    /// <item>Marks each ingredient mentioned in the steps with <c>#</c> (see <see cref="StepIngredientMarker"/>).</item>
    /// </list>
    /// It is a best guess: the import page always shows the result for the user to correct before saving.
    /// </summary>
    public static partial class RecipeTextParser
    {
        private static readonly string[] IngredientHeadings =
            { "ingredients", "ingredient", "you will need", "you'll need", "what you need", "what you'll need" };

        private static readonly string[] StepHeadings =
            { "directions", "direction", "instructions", "instruction", "method", "preparation", "steps", "procedure", "how to make", "how to" };

        private static readonly string[] OtherHeadings =
            { "notes", "note", "tips", "nutrition", "nutrition facts", "variations", "storage", "equipment" };

        private enum Section { Intro, Ingredients, Steps, Other }
        private enum Hint { None, Title, Heading }

        private sealed record Line(string Text, Hint Hint, bool Bullet = false, bool Paragraph = false);

        // ------------------------------------------------------------------ public API

        /// <summary>
        /// Best title in the text: a line marked as a title, else the first bold line, else the first short line
        /// before any heading. Null when there is none.
        /// </summary>
        public static string? GuessTitle(string text)
        {
            var lines = Lines(text);

            var marked = lines.FirstOrDefault(l => l.Hint == Hint.Title);
            if (marked != null) return TitleCase(marked.Text);

            foreach (var line in lines)
            {
                if (HeadingOf(line) != null) return null;
                if (IsMeta(line.Text) || IsByline(line.Text)) return null;
                if (Regex.IsMatch(line.Text, @"^#\w")) return null;                       // an ingredient marker, not a title
                if (line.Hint == Hint.Heading && LooksLikeWords(line.Text)) return TitleCase(line.Text);
                if (line.Text.Length <= 80 && !StartsLikeIngredient(line.Text) && LooksLikeWords(line.Text))
                    return TitleCase(line.Text);
                return null;
            }
            return null;
        }

        /// <summary>
        /// Parses <paramref name="text"/>. When <paramref name="name"/> is blank the guessed title is used.
        /// The title line is not repeated in the description.
        /// </summary>
        public static RecipeDto Parse(string? name, string text)
        {
            var lines = Lines(text);
            var title = string.IsNullOrWhiteSpace(name) ? GuessTitle(text) : name.Trim();
            var dto = new RecipeDto { RecipeName = title ?? "" };

            var intro = new List<string>();
            var ingredientLines = new List<string>();
            var stepLines = new List<Line>();
            var other = new List<string>();

            if (lines.Any(l => HeadingOf(l) is Section.Ingredients or Section.Steps))
            {
                SplitByHeadings(lines, title, intro, ingredientLines, stepLines, other);
                ingredientLines = PrepareIngredientLines(ingredientLines);
            }
            else
                SplitWithoutHeadings(lines, title, intro, ingredientLines, stepLines);

            var ingredients = JoinIngredientLines(ingredientLines).Select(ParseIngredient).ToList();
            var steps = JoinStepLines(stepLines).ToList();

            // No ingredient list: the ingredients are written inside the steps ("Whisk 2 cups flour and 1 tsp salt").
            if (ingredients.Count == 0)
                ingredients = steps.SelectMany(ExtractInlineIngredients).Select(ParseIngredient).ToList();

            foreach (var ingredient in MergeDuplicates(ingredients))
                dto.Ingredients.Add(ingredient);

            var names = dto.Ingredients.Select(i => i.Ingredient.IngredientName).ToList();
            foreach (var step in steps)
                dto.Steps.Add(new RecipeStepDto { Instruction = StepIngredientMarker.Mark(step, names).Text });

            var description = string.Join(" ", intro.Concat(other)).Trim();
            if (description.Length > 0) dto.RecipeDesc = description;

            return dto;
        }

        // ------------------------------------------------------------------ splitting

        private static void SplitByHeadings(List<Line> lines, string? title, List<string> intro,
                                            List<string> ingredients, List<Line> steps, List<string> other)
        {
            var section = Section.Intro;
            var titleConsumed = false;

            foreach (var line in lines)
            {
                var heading = HeadingOf(line);
                if (heading != null) { section = heading.Value; continue; }

                if (!titleConsumed && title != null && (line.Hint == Hint.Title || SameText(line.Text, title))
                    && SameText(line.Text, title))
                {
                    titleConsumed = true;
                    continue;
                }

                // "Serves 4", "Prep: 10 min" and "By Jane" describe the recipe wherever they appear.
                if (IsMeta(line.Text) || (section == Section.Intro && IsByline(line.Text)))
                {
                    intro.Add(line.Text);
                    continue;
                }

                switch (section)
                {
                    case Section.Intro:
                        intro.Add(line.Text);
                        break;

                    case Section.Ingredients:
                        // "For the sauce:" style group labels are not ingredients.
                        if (IsGroupLabel(line)) break;

                        // A long sentence after the list has started means the steps began without a heading.
                        if (ingredients.Count > 0 && LooksLikeStepSentence(line.Text))
                        {
                            section = Section.Steps;
                            steps.Add(line);
                            break;
                        }
                        ingredients.Add(line.Text);
                        break;

                    case Section.Steps:
                        // A bold or title-sized line inside the steps names a stage ("Make the sauce").
                        // It is kept as a heading line and put in front of the next step.
                        steps.Add(line.Hint != Hint.None || IsGroupLabel(line) ? line with { Hint = Hint.Heading } : line);
                        break;
                    default:
                        other.Add(line.Text);
                        break;
                }
            }
        }

        /// <summary>
        /// No Ingredients or Directions headings. Quantity lines are the ingredients. Lines before the first ingredient
        /// are the description, and lines after the ingredients are the steps.
        /// </summary>
        private static void SplitWithoutHeadings(List<Line> lines, string? title, List<string> intro,
                                                 List<string> ingredients, List<Line> steps)
        {
            var titleConsumed = false;
            var rest = new List<Line>();
            foreach (var line in lines)
            {
                if (!titleConsumed && title != null && SameText(line.Text, title)) { titleConsumed = true; continue; }
                rest.Add(line);
            }

            // Layouts that need rewriting before quantity lines can be found: quantity-last lines, two columns,
            // and one running line of ingredients.
            rest = NormalizeNameFirstRuns(rest);
            rest = ZipColumns(rest);
            rest = rest.SelectMany(l => l.Hint == Hint.None && StartsLikeIngredient(l.Text) && !IsMeta(l.Text)
                                        ? SplitInlineRun(l.Text, 3).Select(t => l with { Text = t })
                                        : new[] { l }).ToList();

            var firstIngredient = rest.FindIndex(l => !IsMeta(l.Text) && IsIngredientLine(l.Text));
            if (firstIngredient < 0)
            {
                // Steps only. Any ingredients are written inside the steps and are found later.
                intro.AddRange(rest.Where(l => l.Hint == Hint.None && (IsMeta(l.Text) || IsByline(l.Text))).Select(l => l.Text));
                steps.AddRange(rest.Where(l => l.Hint == Hint.None && !IsMeta(l.Text) && !IsByline(l.Text)));
                return;
            }

            for (var i = 0; i < rest.Count; i++)
            {
                var line = rest[i];
                if (i < firstIngredient || IsMeta(line.Text)) { intro.Add(line.Text); continue; }
                if (line.Hint != Hint.None) continue;

                var stepsStarted = steps.Count > 0;
                if (IsIngredientLine(line.Text) && (!stepsStarted || WordCount(line.Text) <= 8)) ingredients.Add(line.Text);
                else steps.Add(line);
            }
        }

        // ------------------------------------------------------------------ lines, hints and headings

        private static List<Line> Lines(string text)
        {
            var result = new List<Line>();
            var afterBlank = false;
            foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                var hint = Hint.None;
                var s = raw.Trim();
                if (s.Length == 0) { afterBlank = true; continue; }
                var bullet = Regex.IsMatch(s, @"^(?:[\u2022\u25CF\u25E6\u25AA\u2023\u2043\u2610\u2611\u25A1\*\u00B7\u2013\u2014]|-\s)\s*\S");

                // "# Title" and "## Heading" (a space after the hashes). "#flour" is an ingredient marker, not a hint.
                var h = Regex.Match(s, @"^(#{1,3})\s+(\S.*)$");
                if (h.Success)
                {
                    hint = h.Groups[1].Length == 1 ? Hint.Title : Hint.Heading;
                    s = h.Groups[2].Value;
                }
                var bold = Regex.Match(s, @"^(?:\*\*|__)(.+?)(?:\*\*|__):?$");
                if (bold.Success)
                {
                    if (hint == Hint.None) hint = Hint.Heading;
                    s = bold.Groups[1].Value;
                }

                s = CleanLine(s);
                if (s.Length == 0) continue;

                // "Ingredients: 2 cups flour, 1 tsp salt" is a heading followed by its content on the same line.
                var inline = Regex.Match(s, @"^([^:]{3,40}):\s+(\S.*)$");
                if (inline.Success && hint == Hint.None && HeadingOf(new Line(inline.Groups[1].Value, Hint.None)) != null)
                {
                    result.Add(new Line(inline.Groups[1].Value.Trim(), Hint.Heading, false, afterBlank));
                    result.Add(new Line(inline.Groups[2].Value.Trim(), Hint.None));
                }
                else result.Add(new Line(s, hint, bullet, afterBlank));
                afterBlank = false;
            }
            return result;
        }

        /// <summary>Trims bullets, checkboxes and stray OCR marks from the start of a line and collapses spaces.</summary>
        private static string CleanLine(string line)
        {
            var s = Regex.Replace(line, @"\s+", " ").Trim();
            s = Regex.Replace(s, @"^[\u2022\u25CF\u25E6\u25AA\u2023\u2043\u2610\u2611\u25A1\*\u00B7\u2013\u2014~>\[\]|]+\s*", "");
            if (Regex.IsMatch(s, @"^-\s+")) s = s.Substring(1).TrimStart();
            return s.Trim();
        }

        private static Section? HeadingOf(Line line)
        {
            var key = Regex.Replace(line.Text.ToLowerInvariant(), @"[^a-z' ]", "").Trim();
            if (key.Length == 0 || key.Length > 40) return null;
            if (IngredientHeadings.Contains(key) || (key.StartsWith("ingredient") && key.Split(' ').Length <= 4)) return Section.Ingredients;
            if (StepHeadings.Contains(key) || (Regex.IsMatch(key, @"^(?:cooking |preparation |baking )?(?:directions|instructions|method|steps)\b") && key.Split(' ').Length <= 4)) return Section.Steps;
            if (OtherHeadings.Contains(key)) return Section.Other;
            return null;
        }

        /// <summary>"For the sauce:" or a bold line without a quantity: a label for the lines below it.</summary>
        private static bool IsGroupLabel(Line line)
        {
            if (line.Hint != Hint.None && !StartsLikeIngredient(line.Text)) return true;
            if (StartsLikeIngredient(line.Text)) return false;
            return line.Text.EndsWith(':') || Regex.IsMatch(line.Text, @"^for the\b", RegexOptions.IgnoreCase) && WordCount(line.Text) <= 5;
        }

        private static bool LooksLikeWords(string line) => Regex.IsMatch(line, @"[A-Za-z]{3}");

        private static int WordCount(string line) => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

        private static bool SameText(string a, string b) =>
            string.Equals(Regex.Replace(a, @"\W", ""), Regex.Replace(b, @"\W", ""), StringComparison.OrdinalIgnoreCase);

        private static string TitleCase(string line)
        {
            // OCR of titles often comes out in capitals. Convert only when the whole line is upper case.
            if (line.Any(char.IsLower)) return line;
            return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(line.ToLowerInvariant());
        }

        // ------------------------------------------------------------------ ingredient detection

        private const string NumberWordPattern = "one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|half|a|an";
        private const string PortionWordPattern = "pinch|dash|handful|knob|splash|drizzle|sprinkle|glug|few|couple|bunch|sprig|clove|slice|stick|can|jar|packet|package|bottle|cup|tablespoon|teaspoon|head|piece|stalk";

        /// <summary>
        /// True when the line begins like an ingredient: a digit or fraction ("2 cups", "1/2 tsp", "400g"), a number
        /// word ("one onion", "half a lemon"), or a portion ("a pinch of salt", "handful of parsley").
        /// A numbered step such as "1. Mix" or "2) Bake" is not an ingredient.
        /// </summary>
        private static bool StartsLikeIngredient(string line)
        {
            if (Regex.IsMatch(line, @"^\d{1,2}\s*[\.\)]\s+\p{L}")) return false;                   // "1. Mix"
            if (Regex.IsMatch(line, @"^step\s*\d", RegexOptions.IgnoreCase)) return false;
            if (Regex.IsMatch(line, @"^(\d|[\u00BC\u00BD\u00BE\u2150-\u215E])")) return true;
            if (Regex.IsMatch(line, $@"^(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|half)\b", RegexOptions.IgnoreCase)) return true;
            return Regex.IsMatch(line, $@"^(?:a|an|some|few|couple of)\s+(?:{PortionWordPattern})s?\b", RegexOptions.IgnoreCase)
                   || Regex.IsMatch(line, $@"^(?:{PortionWordPattern})(?:es|s)?\s+of\b", RegexOptions.IgnoreCase);
        }

        /// <summary>A short line that starts like an ingredient or contains a phrase only ingredients use.</summary>
        private static bool IsIngredientLine(string line)
        {
            if (WordCount(line) > 14) return false;
            if (StartsLikeIngredient(line)) return true;
            return Regex.IsMatch(line, @"\b(to taste|for (?:serving|garnish|garnishing|frying|greasing|dusting|brushing|drizzling)|as needed|optional)\b", RegexOptions.IgnoreCase)
                   && !Regex.IsMatch(line, @"[\.!?]$");
        }

        /// <summary>
        /// A lowercase line that follows a quantity line is usually the wrapped end of it
        /// ("2 cups all-purpose" / "flour, sifted"). Lines with no quantity at all stay separate.
        /// </summary>
        private static IEnumerable<string> JoinIngredientLines(List<string> lines)
        {
            var result = new List<string>();
            foreach (var line in lines)
            {
                var continuation = result.Count > 0
                    && !StartsLikeIngredient(line)
                    && !IsIngredientLine(line)
                    && char.IsLower(line[0])
                    && StartsLikeIngredient(result[^1]);
                if (continuation) result[^1] = result[^1] + " " + line;
                else result.Add(line);
            }
            return result;
        }

        private static readonly Dictionary<string, string> NumberWords = new(StringComparer.OrdinalIgnoreCase)
        {
            ["one"] = "1", ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5", ["six"] = "6",
            ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["ten"] = "10", ["eleven"] = "11", ["twelve"] = "12"
        };

        /// <summary>
        /// Splits an ingredient line into quantity, unit, name and modifier ("flour, sifted" gives the name
        /// "Flour" and the modifier "sifted"; "salt to taste" gives "Salt" and the modifier "to taste").
        /// </summary>
        private static RecipeIngredientDto ParseIngredient(string line)
        {
            var notes = new List<string>();

            // "(14 oz)" and "(softened)" become modifiers.
            var text = Regex.Replace(line, @"\(([^)]*)\)", m =>
            {
                if (m.Groups[1].Value.Trim().Length > 0) notes.Add(m.Groups[1].Value.Trim());
                return " ";
            });

            // Number words and portions at the start.
            text = Regex.Replace(text.Trim(), @"^half\s+(?:an?\s+)?", "0.5 ", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, $@"^({string.Join("|", NumberWords.Keys)})\b", m => NumberWords[m.Value], RegexOptions.IgnoreCase);
            text = Regex.Replace(text, $@"^(?:a|an)\s+(?=(?:{PortionWordPattern})s?\b)", "1 ", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, $@"^(?:some|few|couple of)\s+(?=(?:{PortionWordPattern})s?\b)", "1 ", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, $@"^(?=(?:{PortionWordPattern})(?:es|s)?\s+of\b)", "1 ", RegexOptions.IgnoreCase);

            // Ranges: "1-2 tbsp" and "1 to 2 tbsp" use the lower number.
            text = Regex.Replace(text, @"^(\d+(?:[./]\d+)?)\s*(?:-|\u2013|\bto\b|\bor\b)\s*\d+(?:[./]\d+)?", "$1");
            text = Regex.Replace(text, @"\s+", " ").Trim();

            var parsed = RecipeImportService.ParseIngredientLine(text);
            var quantity = parsed?.Quantity ?? 1;
            var unit = parsed?.QuantityDesc;
            var name = parsed?.Ingredient.IngredientName ?? text;

            // Everything after the first comma describes the ingredient ("flour, sifted").
            var comma = name.IndexOf(',');
            if (comma >= 0)
            {
                var after = name[(comma + 1)..].Trim();
                if (after.Length > 0) notes.Add(after);
                name = name[..comma];
            }

            name = Regex.Replace(name.Trim(), @"^of\s+", "", RegexOptions.IgnoreCase);

            // "salt to taste", "parsley for garnish"
            var tail = Regex.Match(name, @"\s+(to taste|as needed|optional|for (?:serving|garnish|garnishing|frying|greasing|dusting|brushing|drizzling))$", RegexOptions.IgnoreCase);
            if (tail.Success)
            {
                notes.Add(tail.Groups[1].Value.ToLowerInvariant());
                name = name[..tail.Index];
            }

            name = name.Trim().TrimEnd('.', ';', ':');
            if (name.Length == 0) name = line.Trim();
            name = char.ToUpperInvariant(name[0]) + name[1..];

            return new RecipeIngredientDto
            {
                Quantity = quantity,
                QuantityDesc = string.IsNullOrWhiteSpace(unit) ? null : unit,
                IngredientNameModifier = notes.Count == 0 ? null : string.Join(", ", notes),
                Ingredient = new IngredientDto { IngredientName = name }
            };
        }

        // ------------------------------------------------------------------ steps

        private static readonly Regex StepNumber = new(@"^(?:step\s*)?(\d{1,2})\s*[\.\):\-]\s*(?=\S)|^step\s*(\d{1,2})\s+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Numbered lines start a new step ("1." "2)" "Step 3"). When steps are numbered, any other line continues the
        /// previous step. When they are not, a line continues the previous step unless that step ended with a full stop
        /// and the line starts with a capital letter.
        /// </summary>
        private static IEnumerable<string> JoinStepLines(List<Line> lines)
        {
            var steps = new List<string>();
            var anyNumbered = lines.Any(l => l.Hint == Hint.None && StepNumber.IsMatch(l.Text));
            string? pendingHeading = null;

            foreach (var line in lines)
            {
                if (line.Hint == Hint.Heading)
                {
                    pendingHeading = line.Text.TrimEnd(':').Trim();
                    continue;
                }

                var numbered = StepNumber.Match(line.Text);
                var text = numbered.Success ? line.Text.Substring(numbered.Length).Trim() : line.Text;
                if (text.Length == 0) continue;

                var startsNewStep = numbered.Success || steps.Count == 0 || pendingHeading != null || line.Bullet
                    || (line.Paragraph && !anyNumbered && Regex.IsMatch(steps[^1], @"[\.\!\?""']$"));
                if (!startsNewStep)
                {
                    var previous = steps[^1];
                    var previousEnded = Regex.IsMatch(previous, @"[\.\!\?""']$");
                    if (anyNumbered || !previousEnded || char.IsLower(text[0])) { steps[^1] = previous + " " + text; continue; }
                }

                steps.Add(pendingHeading != null ? pendingHeading + ": " + text : text);
                pendingHeading = null;
            }

            // One paragraph of sentences becomes one step per sentence.
            if (!anyNumbered && steps.Count <= 2) steps = steps.SelectMany(SplitParagraphStep).ToList();

            return steps;
        }

        // ------------------------------------------------------------------ ingredient section clean-up

        /// <summary>A sentence-length line that is not an ingredient: the steps started without a heading.</summary>
        private static bool LooksLikeStepSentence(string line) =>
            WordCount(line) >= 8 && !StartsLikeIngredient(line) && !IsIngredientLine(line) && Regex.IsMatch(line, @"[\.!?]$");

        /// <summary>
        /// Applies the ingredient layouts to the lines found under an Ingredients heading: two columns, quantity last,
        /// one running line, and plain name lists.
        /// </summary>
        private static List<string> PrepareIngredientLines(List<string> lines)
        {
            var result = new List<string>();
            foreach (var line in ZipColumns(lines, 2, namesFirst: true))
            {
                var text = NameFirstToQuantityFirst(line) ?? line;
                var pieces = SplitInlineRun(text, 2);
                if (pieces.Count == 1) pieces = SplitPlainNames(text);
                result.AddRange(pieces);
            }
            return result;
        }
    }
}

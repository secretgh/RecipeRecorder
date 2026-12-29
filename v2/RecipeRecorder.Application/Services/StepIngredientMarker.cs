using System.Text;
using System.Text.RegularExpressions;
using RecipeRecorder.Shared.Classes;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// Finds mentions of a recipe's ingredients in step text and marks each with the <c>#</c> indicator
    /// (for example "Whisk the flour and eggs" becomes "Whisk the #flour and #eggs").
    /// The marker covers one word, so a multi-word ingredient is marked on its main word:
    /// "All-purpose flour" is found as "all-purpose flour", "plain flour" or "flour" and marked <c>#flour</c>.
    /// </summary>
    public static class StepIngredientMarker
    {
        public sealed class MarkResult
        {
            public string Text { get; init; } = "";
            public List<string> Ingredients { get; init; } = new();
        }

        /// <summary>Words that describe an ingredient rather than name it. They may be dropped when matching.</summary>
        private static readonly HashSet<string> Descriptors = new(StringComparer.OrdinalIgnoreCase)
        {
            "fresh", "freshly", "large", "small", "medium", "big", "whole", "ground", "unsalted", "salted", "extra",
            "virgin", "extra-virgin", "plain", "dried", "dry", "ripe", "boneless", "skinless", "lean", "light", "dark",
            "heavy", "hot", "cold", "warm", "chopped", "diced", "minced", "sliced", "grated", "shredded", "crushed",
            "softened", "melted", "cooked", "uncooked", "raw", "frozen", "canned", "organic", "finely", "roughly",
            "thinly", "thick", "thin", "packed", "sifted", "toasted", "all-purpose", "self-raising", "self-rising",
            "granulated", "powdered", "caster", "confectioners", "good", "quality", "optional"
        };

        /// <summary>
        /// Nouns that count a portion of something. For "garlic cloves" the thing to mark is "garlic".
        /// </summary>
        private static readonly HashSet<string> PortionWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "cloves", "clove", "leaves", "leaf", "sprigs", "sprig", "slices", "slice", "pieces", "piece", "halves",
            "florets", "stalks", "stalk", "fillets", "fillet", "breasts", "breast", "thighs", "thigh", "yolks", "yolk",
            "whites", "white", "wedges", "wedge", "heads", "head", "bunch", "bunches", "cubes", "cube"
        };

        /// <summary>Words too general to mark on their own ("sauce" could be any sauce).</summary>
        private static readonly HashSet<string> TooGeneral = new(StringComparer.OrdinalIgnoreCase)
        {
            "sauce", "mix", "mixture", "filling", "topping", "dressing", "seasoning", "and", "or", "of", "the", "for",
            "with", "taste", "other", "more", "ingredients"
        };

        private sealed record Candidate(Regex Pattern, int WordCount, int MarkWordIndex, int IngredientIndex);

        /// <summary>
        /// Marks every mention of <paramref name="ingredientNames"/> in <paramref name="text"/>.
        /// Words that already carry a marker are left alone, so calling this twice is safe.
        /// </summary>
        public static MarkResult Mark(string? text, IEnumerable<string> ingredientNames)
        {
            text ??= "";
            var names = ingredientNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            if (text.Length == 0 || names.Count == 0)
                return new MarkResult { Text = text, Ingredients = StepMarkup.Ingredients(text) };

            var candidates = new List<Candidate>();
            for (var i = 0; i < names.Count; i++)
                candidates.AddRange(CandidatesFor(names[i], i));

            // Collect every match, then keep the longest non-overlapping ones.
            var found = new List<(int Start, int End, int Mark, int WordCount)>();
            foreach (var c in candidates)
            {
                foreach (Match m in c.Pattern.Matches(text))
                {
                    var wordGroup = m.Groups["w" + c.MarkWordIndex];
                    if (!wordGroup.Success) continue;
                    var markPos = wordGroup.Index;
                    if (markPos > 0 && text[markPos - 1] == '#') continue;      // already marked
                    if (m.Value.Contains('#') || m.Value.Contains('@')) continue;
                    found.Add((m.Index, m.Index + m.Length, markPos, c.WordCount));
                }
            }

            var accepted = new List<(int Start, int End, int Mark, int WordCount)>();
            foreach (var f in found.OrderByDescending(f => f.WordCount).ThenBy(f => f.Start))
                if (!accepted.Any(a => f.Start < a.End && a.Start < f.End))
                    accepted.Add(f);

            var sb = new StringBuilder(text);
            foreach (var a in accepted.OrderByDescending(a => a.Mark))
                sb.Insert(a.Mark, '#');

            var marked = sb.ToString();
            return new MarkResult { Text = marked, Ingredients = StepMarkup.Ingredients(marked) };
        }

        // ------------------------------------------------------------------ candidates

        private static IEnumerable<Candidate> CandidatesFor(string rawName, int ingredientIndex)
        {
            var words = Words(Clean(rawName));
            if (words.Count == 0) yield break;

            var core = words.ToList();
            while (core.Count > 1 && Descriptors.Contains(core[0])) core.RemoveAt(0);
            var noDescriptors = words.Where(w => !Descriptors.Contains(w)).ToList();
            if (noDescriptors.Count == 0) noDescriptors = core;

            // Distinct word sequences to look for, longest first.
            var phrases = new List<List<string>> { words, core, noDescriptors };
            var headIndexInNoDescriptors = HeadIndex(noDescriptors);
            phrases.Add(new List<string> { noDescriptors[headIndexInNoDescriptors] });
            if (headIndexInNoDescriptors != noDescriptors.Count - 1)
                phrases.Add(noDescriptors.GetRange(headIndexInNoDescriptors, noDescriptors.Count - headIndexInNoDescriptors));

            var seen = new HashSet<string>();
            foreach (var phrase in phrases.OrderByDescending(p => p.Count))
            {
                if (phrase.Count == 0) continue;
                if (phrase.Count == 1 && (TooGeneral.Contains(phrase[0]) || phrase[0].Length < 3)) continue;
                if (phrase.Count == 1 && Descriptors.Contains(phrase[0])) continue;

                var key = string.Join(" ", phrase);
                if (!seen.Add(key)) continue;

                // The word that carries the # marker: the main noun of the phrase.
                var markIndex = HeadIndex(phrase);

                // The last word may be written in the singular or plural ("egg" / "eggs").
                foreach (var form in Forms(phrase[^1]))
                {
                    var parts = phrase.Take(phrase.Count - 1).Append(form).ToList();
                    var sb = new StringBuilder(@"(?<![#\w])");
                    for (var i = 0; i < parts.Count; i++)
                    {
                        if (i > 0) sb.Append(@"[\s\-]+");
                        sb.Append("(?<w").Append(i).Append(">").Append(Regex.Escape(parts[i])).Append(")");
                    }
                    sb.Append(@"(?![\w])");
                    yield return new Candidate(new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.Compiled),
                                               parts.Count, markIndex, ingredientIndex);
                }
            }
        }

        /// <summary>Index of the main noun: the last word, or the one before it when the last counts a portion.</summary>
        private static int HeadIndex(List<string> words)
        {
            var last = words.Count - 1;
            return last > 0 && PortionWords.Contains(words[last]) ? last - 1 : last;
        }

        /// <summary>Lower-case name without brackets and anything after the first comma.</summary>
        private static string Clean(string name)
        {
            var s = Regex.Replace(name, @"\([^)]*\)", " ");
            var comma = s.IndexOf(',');
            if (comma >= 0) s = s[..comma];
            return s.ToLowerInvariant();
        }

        private static List<string> Words(string s) =>
            Regex.Matches(s, @"[a-z][a-z'\-]*").Select(m => m.Value.Trim('-', '\'')).Where(w => w.Length > 0).ToList();

        /// <summary>The word with common singular and plural spellings.</summary>
        private static IEnumerable<string> Forms(string w)
        {
            var forms = new HashSet<string> { w };

            // singular from plural
            if (w.EndsWith("ies") && w.Length > 4) forms.Add(w[..^3] + "y");
            else if (w.EndsWith("ves") && w.Length > 4) { forms.Add(w[..^3] + "f"); forms.Add(w[..^3] + "fe"); }
            else if (w.EndsWith("oes") && w.Length > 4) forms.Add(w[..^2]);
            else if (Regex.IsMatch(w, "(ss|x|z|ch|sh)es$")) forms.Add(w[..^2]);
            else if (w.EndsWith("s") && !w.EndsWith("ss") && w.Length > 3) forms.Add(w[..^1]);

            // plural from singular
            if (w.EndsWith("y") && w.Length > 2 && !"aeiou".Contains(w[^2])) forms.Add(w[..^1] + "ies");
            else if (w.EndsWith("f")) forms.Add(w[..^1] + "ves");
            else if (w.EndsWith("fe")) forms.Add(w[..^2] + "ves");
            else if (Regex.IsMatch(w, "(s|x|z|ch|sh|o)$")) forms.Add(w + "es");
            if (!w.EndsWith("s")) forms.Add(w + "s");

            return forms;
        }
    }
}

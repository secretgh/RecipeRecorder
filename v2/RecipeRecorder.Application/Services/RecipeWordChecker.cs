using System.Text.RegularExpressions;

namespace RecipeRecorder.Application.Services
{
    /// <summary>A word that looks misread or cut short, with the word it probably should be.</summary>
    public record WordSuggestion(string Word, string Replacement, string Reason);

    /// <summary>
    /// Finds words in recipe text that OCR probably misread or cut short, and suggests the recipe word they were
    /// meant to be. Words it does not know are left alone, so it only speaks up when it has a close match.
    /// The match words are a built-in recipe vocabulary plus the user's own ingredient names.
    /// Suggestions are never applied automatically.
    /// </summary>
    public static class RecipeWordChecker
    {
        private static readonly Regex WordPattern = new(@"[A-Za-z][A-Za-z']{2,}", RegexOptions.Compiled);

        /// <param name="text">The text to check.</param>
        /// <param name="extraWords">More words to treat as correct and to suggest from, such as ingredient names.</param>
        public static IReadOnlyList<WordSuggestion> Check(string? text, IEnumerable<string>? extraWords = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<WordSuggestion>();

            var vocabulary = new HashSet<string>(CookingVocabulary.All, StringComparer.OrdinalIgnoreCase);
            foreach (var phrase in extraWords ?? Array.Empty<string>())
                foreach (Match m in WordPattern.Matches(phrase ?? ""))
                    vocabulary.Add(m.Value);

            var candidates = vocabulary.Where(w => w.Length >= 3).Select(w => w.ToLowerInvariant()).Distinct().OrderBy(w => w).ToList();
            var withEndings = candidates.SelectMany(Inflections).Distinct().OrderBy(w => w).ToList();
            var result = new List<WordSuggestion>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match m in WordPattern.Matches(text))
            {
                var word = m.Value.Trim('\'');
                if (word.Length < 4 || !seen.Add(word)) continue;
                var lower = word.ToLowerInvariant();

                if (IsKnown(lower, vocabulary)) continue;

                var suggestion = Truncated(lower, candidates) ?? Misread(lower, withEndings);
                if (suggestion == null) continue;

                var reason = suggestion.StartsWith(lower, StringComparison.Ordinal) ? "looks cut short" : "looks misread";
                result.Add(new WordSuggestion(word, MatchCase(word, suggestion), reason));
            }
            return result;
        }

        /// <summary>Replaces every whole-word occurrence of <paramref name="word"/> with <paramref name="replacement"/>.</summary>
        public static string Apply(string text, string word, string replacement) =>
            Regex.Replace(text, $@"(?<![A-Za-z']){Regex.Escape(word)}(?![A-Za-z'])", replacement, RegexOptions.None);

        // ------------------------------------------------------------------ matching

        /// <summary>A word and its common endings, so a misread "minutes" can be matched to "minute".</summary>
        private static IEnumerable<string> Inflections(string w)
        {
            yield return w;
            yield return Regex.IsMatch(w, "(s|x|z|ch|sh)$") ? w + "es" : w.EndsWith("y") && w.Length > 3 ? w[..^1] + "ies" : w + "s";
            yield return w.EndsWith("e") ? w + "d" : w + "ed";
            yield return w.EndsWith("e") ? w[..^1] + "ing" : w + "ing";
        }

        /// <summary>True when the word, or its singular or plural, is a known word.</summary>
        private static bool IsKnown(string w, HashSet<string> vocabulary)
        {
            if (vocabulary.Contains(w)) return true;
            if (w.EndsWith("ies") && vocabulary.Contains(w[..^3] + "y")) return true;
            if (w.EndsWith("es") && vocabulary.Contains(w[..^2])) return true;
            if (w.EndsWith("s") && vocabulary.Contains(w[..^1])) return true;
            if (w.EndsWith("ed") && StemKnown(w[..^2], vocabulary)) return true;      // simmered, chopped, baked
            if (w.EndsWith("ing") && StemKnown(w[..^3], vocabulary)) return true;     // stirring, baking, simmering
            if (w.EndsWith("ly") && vocabulary.Contains(w[..^2])) return true;
            return vocabulary.Contains(w + "s") || vocabulary.Contains(w + "es");
        }

        /// <summary>The stem as written ("simmer"), without a final e ("bak" for baked) or with a doubled letter ("stirr").</summary>
        private static bool StemKnown(string stem, HashSet<string> vocabulary) =>
            stem.Length >= 3 && (vocabulary.Contains(stem) || vocabulary.Contains(stem + "e")
                || (stem.Length > 3 && stem[^1] == stem[^2] && vocabulary.Contains(stem[..^1])));
        /// <summary>The one word that starts with <paramref name="w"/>, when w is a cut-off beginning of it.</summary>
        private static string? Truncated(string w, List<string> candidates)
        {
            if (w.Length < 4) return null;
            var matches = candidates.Where(c => c.Length > w.Length && c.Length <= w.Length + 8 && c.StartsWith(w, StringComparison.Ordinal)).ToList();
            return matches.Count == 1 ? matches[0] : null;
        }

        /// <summary>The nearest word within one letter (two for long words), starting with the same letter.</summary>
        private static string? Misread(string w, List<string> candidates)
        {
            if (w.Length < 5) return null;
            var max = w.Length >= 8 ? 2 : 1;

            var best = new List<string>();
            var bestDistance = int.MaxValue;
            foreach (var c in candidates)
            {
                if (c[0] != w[0] || Math.Abs(c.Length - w.Length) > max) continue;
                var d = Distance(w, c, max);
                if (d == 0 || d > max) continue;
                if (d < bestDistance) { best.Clear(); bestDistance = d; }
                if (d == bestDistance) best.Add(c);
            }

            if (best.Count <= 1) return best.FirstOrDefault();

            // A tie such as "minute", "minutes" and "mints" for "minuts": prefer the word that shares the longest
            // start with the misread one, then the one that ends the same way. If that still does not decide, skip.
            static int CommonStart(string a, string b)
            {
                var i = 0;
                while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
                return i;
            }
            var ranked = best
                .Select(c => (Word: c, Start: CommonStart(w, c), End: c[^1] == w[^1] ? 1 : 0))
                .OrderByDescending(x => x.Start).ThenByDescending(x => x.End).ToList();
            var top = ranked.Where(x => x.Start == ranked[0].Start && x.End == ranked[0].End).ToList();
            return top.Count == 1 ? top[0].Word : null;
        }

        /// <summary>Levenshtein distance, giving up once it is larger than <paramref name="limit"/>.</summary>
        private static int Distance(string a, string b, int limit)
        {
            var previous = Enumerable.Range(0, b.Length + 1).ToArray();
            for (var i = 1; i <= a.Length; i++)
            {
                var current = new int[b.Length + 1];
                current[0] = i;
                var rowMin = current[0];
                for (var j = 1; j <= b.Length; j++)
                {
                    var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                    rowMin = Math.Min(rowMin, current[j]);
                }
                if (rowMin > limit) return limit + 1;
                previous = current;
            }
            return previous[b.Length];
        }

        private static string MatchCase(string original, string suggestion)
        {
            if (original.All(char.IsUpper)) return suggestion.ToUpperInvariant();
            if (char.IsUpper(original[0])) return char.ToUpperInvariant(suggestion[0]) + suggestion[1..];
            return suggestion;
        }
    }
}

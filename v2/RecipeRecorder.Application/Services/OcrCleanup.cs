using System.Text.RegularExpressions;

namespace RecipeRecorder.Application.Services
{
    /// <summary>
    /// Fixes the mistakes OCR makes that can be corrected with certainty, before the user reviews the text:
    /// words split by a hyphen at the end of a line, ligature characters, and digits read as letters in quantities.
    /// Anything uncertain is left for the user (see <see cref="RecipeWordChecker"/>).
    /// </summary>
    public static class OcrCleanup
    {
        private static readonly Dictionary<string, string> Ligatures = new()
        {
            ["\uFB00"] = "ff", ["\uFB01"] = "fi", ["\uFB02"] = "fl", ["\uFB03"] = "ffi", ["\uFB04"] = "ffl",
            ["\u2019"] = "'", ["\u2018"] = "'", ["\u201C"] = "\"", ["\u201D"] = "\"", ["\u00AD"] = "", ["\u200B"] = ""
        };

        public static string Fix(string? text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var s = text.Replace("\r", "");

            foreach (var (from, to) in Ligatures) s = s.Replace(from, to);

            // "ingre-\ndients" is one word split across two lines.
            s = Regex.Replace(s, @"(?<=\p{L}{2})-[ \t]*\n[ \t]*(?=\p{Ll})", "");

            // A lowercase L or capital I standing in for the digit 1 in a fraction or a quantity.
            s = Regex.Replace(s, @"(?<![\p{L}\d])[lI](?=\s*/\s*\d)", "1");
            s = Regex.Replace(s, @"(?<=\d)\s*[lI](?=\s*/\s*\d)", "1");
            s = Regex.Replace(s, @"(?m)^[lI](?=\s+(?:cups?|tbsp|tsp|tablespoons?|teaspoons?|lbs?|oz|ounces?|cans?|cloves?|eggs?|pinch)\b)", "1");

            // The letter O standing in for a zero next to digits ("1O minutes", "35O degrees").
            s = Regex.Replace(s, @"(?<=\d)[Oo](?![\p{L}])", "0");
            s = Regex.Replace(s, @"(?<![\p{L}])[Oo](?=\d)", "0");

            return s;
        }
    }
}

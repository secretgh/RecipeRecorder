using System.Text;

namespace RecipeRecorder.Application.Services
{
    /// <summary>One line of text from OCR with the height of its letters in pixels.</summary>
    public record OcrLine(string Text, double Height);

    /// <summary>
    /// Uses the height of each recognised line to tell titles from body text, which is how a photo shows
    /// "different fonts". Larger lines are written with the <c># </c> (title) and <c>## </c> (heading) hints that
    /// <see cref="RecipeTextParser"/> understands.
    /// </summary>
    public static class OcrLayout
    {
        /// <summary>Lines at least this many times taller than the typical line count as large text.</summary>
        public const double LargeTextRatio = 1.4;

        public static string ToText(IReadOnlyList<OcrLine> lines)
        {
            var clean = lines.Where(l => !string.IsNullOrWhiteSpace(l.Text)).ToList();
            if (clean.Count == 0) return string.Empty;

            // With only a few lines there is no reliable "typical" height to compare with.
            double typical = clean.Count >= 4 ? Median(clean.Select(l => l.Height).Where(h => h > 0).ToList()) : 0;

            var sb = new StringBuilder();
            var largeSeen = false;
            foreach (var line in clean)
            {
                var text = line.Text.Trim();
                var large = typical > 0 && line.Height >= typical * LargeTextRatio
                            && text.Length <= 80 && text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 10
                            && !char.IsDigit(text[0]);

                if (large)
                {
                    sb.Append(largeSeen ? "## " : "# ");
                    largeSeen = true;
                }
                sb.AppendLine(text);
            }
            return sb.ToString().TrimEnd();
        }

        private static double Median(List<double> values)
        {
            if (values.Count == 0) return 0;
            values.Sort();
            var mid = values.Count / 2;
            return values.Count % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) / 2;
        }
    }
}

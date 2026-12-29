using System.Globalization;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.SharedComponents.Components.Books;

/// <summary>Helpers for recipe book cover colors and for previewing tag rules on the client.</summary>
public static class BookCover
{
    public const string DefaultColor = "#6c757d";

    /// <summary>Swatches offered in the book editor. Any #RRGGBB value is also accepted.</summary>
    public static readonly string[] Presets =
    {
        "#c0392b", "#e67e22", "#f1c40f", "#27ae60", "#16a085",
        "#2980b9", "#8e44ad", "#d35400", "#6c757d", "#2c3e50"
    };

    /// <summary>Returns white or near-black, whichever is readable on <paramref name="hex"/>.</summary>
    public static string TextColor(string? hex)
    {
        if (hex is { Length: 7 } && hex[0] == '#'
            && int.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
        {
            var r = (rgb >> 16) & 0xFF;
            var g = (rgb >> 8) & 0xFF;
            var b = rgb & 0xFF;
            var luminance = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            return luminance > 0.6 ? "#212529" : "#ffffff";
        }
        return "#ffffff";
    }

    /// <summary>
    /// Client-side preview of the server's tag rule: does a recipe satisfy <paramref name="tags"/>?
    /// The server stays the source of truth for real membership.
    /// </summary>
    public static bool MatchesTags(RecipeDto recipe, IReadOnlyCollection<string> tags, bool requireAll)
    {
        if (tags.Count == 0) return false;
        var set = new HashSet<string>(recipe.Tags.Select(t => t.Tag), StringComparer.OrdinalIgnoreCase);
        return requireAll ? tags.All(set.Contains) : tags.Any(set.Contains);
    }
}

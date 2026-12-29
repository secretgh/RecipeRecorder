using System.Security.Cryptography;
using System.Text;
using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Local;

/// <summary>
/// Reduces a recipe or book to a stable fingerprint of what the user can see and edit.
/// Ids, ingredient casing and tag order are ignored, so the same content gives the same hash on the
/// phone and on the server.
/// </summary>
public static class ContentHasher
{
    private static string Norm(string? s) => (s ?? "").Trim();
    private static string NormKey(string? s) => Norm(s).ToLowerInvariant();

    public static string Hash(RecipeDto r)
    {
        var sb = new StringBuilder();
        sb.Append("N:").Append(Norm(r.RecipeName)).Append('\n');
        sb.Append("D:").Append(Norm(r.RecipeDesc)).Append('\n');

        foreach (var tag in r.Tags.Select(t => NormKey(t.Tag)).Distinct().OrderBy(t => t, StringComparer.Ordinal))
            sb.Append("T:").Append(tag).Append('\n');

        // Ingredient and step order is part of the content.
        foreach (var i in r.Ingredients)
            sb.Append("I:").Append(NormKey(i.Ingredient?.IngredientName)).Append('|')
              .Append(i.Quantity.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|')
              .Append(Norm(i.QuantityDesc)).Append('|')
              .Append(Norm(i.IngredientNameModifier)).Append('\n');

        foreach (var s in r.Steps)
            sb.Append("S:").Append(Norm(s.Instruction)).Append('|').Append(Norm(s.SubText)).Append('\n');

        return Sha(sb.ToString());
    }

    /// <summary>
    /// Fingerprint of a book. <paramref name="mapRecipeId"/> turns a recipe id from this side into the
    /// shared (server) id, or null when that recipe is not on both sides. Recipes that exist on one side
    /// only are left out so they cannot make the two sides look different forever.
    /// </summary>
    public static string Hash(RecipeBookDto b, Func<int, int?> mapRecipeId)
    {
        var sb = new StringBuilder();
        sb.Append("N:").Append(Norm(b.Name)).Append('\n');
        sb.Append("D:").Append(Norm(b.Description)).Append('\n');
        sb.Append("C:").Append(NormKey(b.CoverColor)).Append('\n');
        sb.Append("L:").Append(b.UseLiveTagRules).Append("|A:").Append(b.RequireAllTags).Append('\n');

        foreach (var tag in b.Tags.Select(NormKey).Distinct().OrderBy(t => t, StringComparer.Ordinal))
            sb.Append("T:").Append(tag).Append('\n');

        foreach (var id in b.IncludedRecipeIds.Select(mapRecipeId).Where(i => i.HasValue).Select(i => i!.Value).Distinct().OrderBy(i => i))
            sb.Append("I:").Append(id).Append('\n');

        foreach (var id in b.ExcludedRecipeIds.Select(mapRecipeId).Where(i => i.HasValue).Select(i => i!.Value).Distinct().OrderBy(i => i))
            sb.Append("X:").Append(id).Append('\n');

        return Sha(sb.ToString());
    }

    private static string Sha(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

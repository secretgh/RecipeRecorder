using System.Text.RegularExpressions;

namespace RecipeRecorder.Domain;

/// <summary>
/// A user-created group of recipes. Membership comes from three sources:
/// <list type="bullet">
/// <item>Manual picks (<see cref="RecipeBookRecipe"/> with <c>IsExcluded = false</c>).</item>
/// <item>Live tag rules: when <see cref="UseLiveTagRules"/> is true, every recipe matching
/// <see cref="Tags"/> is a member, including recipes created or tagged later. If
/// <see cref="RequireAllTags"/> is true a recipe needs every tag, otherwise any one tag.</item>
/// <item>A blacklist (<see cref="RecipeBookRecipe"/> with <c>IsExcluded = true</c>) that always wins.</item>
/// </list>
/// </summary>
public class RecipeBook
{
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 1000;
    public const string DefaultCoverColor = "#6c757d";

    private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    public int Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public string CoverColor { get; private set; } = DefaultCoverColor;
    public bool UseLiveTagRules { get; private set; } = true;
    public bool RequireAllTags { get; private set; }
    public List<RecipeBookTag> Tags { get; private set; } = new();
    public List<RecipeBookRecipe> Recipes { get; private set; } = new();

    // EF constructor
    private RecipeBook() { }

    public RecipeBook(string name, string? description = null, string? coverColor = null)
    {
        UpdateDetails(name, description, coverColor);
    }

    public void UpdateDetails(string name, string? description, string? coverColor)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Book name is required.", nameof(name));
        name = name.Trim();
        if (name.Length > MaxNameLength)
            throw new ArgumentException($"Book name cannot be longer than {MaxNameLength} characters.", nameof(name));

        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description is { Length: > MaxDescriptionLength })
            throw new ArgumentException($"Description cannot be longer than {MaxDescriptionLength} characters.", nameof(description));

        coverColor = string.IsNullOrWhiteSpace(coverColor) ? DefaultCoverColor : coverColor.Trim();
        if (!HexColor.IsMatch(coverColor))
            throw new ArgumentException("Cover color must be a hex value such as #3366CC.", nameof(coverColor));

        Name = name;
        Description = description;
        CoverColor = coverColor.ToLowerInvariant();
    }

    /// <summary>Sets how tags are applied. Does not change the tag list.</summary>
    public void SetTagRules(bool useLiveTagRules, bool requireAllTags)
    {
        UseLiveTagRules = useLiveTagRules;
        RequireAllTags = requireAllTags;
    }

    /// <summary>
    /// Replaces the tag list. Blank entries are dropped and duplicates ignoring case are collapsed.
    /// Existing rows are kept when unchanged so EF only writes the difference.
    /// </summary>
    public void SetTags(IEnumerable<string> tags)
    {
        var wanted = new List<string>();
        foreach (var tag in tags.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            var clean = tag.Trim();
            if (!wanted.Any(t => t.Equals(clean, StringComparison.OrdinalIgnoreCase)))
                wanted.Add(clean);
        }

        Tags.RemoveAll(t => !wanted.Any(w => w.Equals(t.Tag, StringComparison.OrdinalIgnoreCase)));
        foreach (var tag in wanted)
            if (!Tags.Any(t => t.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)))
                Tags.Add(new RecipeBookTag(tag));
    }
    /// <summary>True when a recipe carrying <paramref name="recipeTags"/> satisfies this book's tag list.</summary>
    public bool MatchesTags(IEnumerable<string> recipeTags)
    {
        if (Tags.Count == 0) return false;

        var set = new HashSet<string>(recipeTags, StringComparer.OrdinalIgnoreCase);
        return RequireAllTags
            ? Tags.All(t => set.Contains(t.Tag))
            : Tags.Any(t => set.Contains(t.Tag));
    }

    /// <summary>Adds a recipe by hand. Clears a blacklist entry for the same recipe.</summary>
    public void IncludeRecipe(int recipeId)
    {
        var entry = Recipes.FirstOrDefault(r => r.RecipeId == recipeId);
        if (entry == null) Recipes.Add(new RecipeBookRecipe(recipeId, isExcluded: false));
        else entry.SetExcluded(false);
    }

    /// <summary>Blacklists a recipe so it never appears in this book.</summary>
    public void ExcludeRecipe(int recipeId)
    {
        var entry = Recipes.FirstOrDefault(r => r.RecipeId == recipeId);
        if (entry == null) Recipes.Add(new RecipeBookRecipe(recipeId, isExcluded: true));
        else entry.SetExcluded(true);
    }

    /// <summary>
    /// Takes a recipe out of the book. If a live tag rule matches it the recipe is blacklisted,
    /// because deleting the manual pick alone would leave it in the book. Otherwise the manual pick is deleted.
    /// </summary>
    public void RemoveRecipe(int recipeId, bool matchedByLiveTagRule)
    {
        if (matchedByLiveTagRule) ExcludeRecipe(recipeId);
        else Recipes.RemoveAll(r => r.RecipeId == recipeId);
    }

    /// <summary>Forgets any manual pick or blacklist entry for a recipe.</summary>
    public void ClearRecipeEntry(int recipeId) => Recipes.RemoveAll(r => r.RecipeId == recipeId);

    /// <summary>
    /// Replaces all manual picks and blacklist entries. A recipe in both lists is blacklisted.
    /// Existing rows are updated in place so EF only writes the difference.
    /// </summary>
    public void SetRecipeEntries(IEnumerable<int> included, IEnumerable<int> excluded)
    {
        var excludedSet = excluded.Where(id => id > 0).ToHashSet();
        var includedSet = included.Where(id => id > 0 && !excludedSet.Contains(id)).ToHashSet();

        Recipes.RemoveAll(r => !excludedSet.Contains(r.RecipeId) && !includedSet.Contains(r.RecipeId));
        foreach (var id in excludedSet) ExcludeRecipe(id);
        foreach (var id in includedSet) IncludeRecipe(id);
    }
    /// <summary>
    /// Turns the tag rules into manual picks: every recipe the tags match right now is added by hand
    /// (blacklisted recipes stay out), then the tag list is cleared and live rules are switched off.
    /// </summary>
    public void FreezeTagRules(IReadOnlyDictionary<int, IReadOnlyCollection<string>> recipeTags)
    {
        foreach (var (recipeId, tags) in recipeTags)
        {
            if (!MatchesTags(tags)) continue;
            if (Recipes.Any(r => r.RecipeId == recipeId)) continue;
            Recipes.Add(new RecipeBookRecipe(recipeId, isExcluded: false));
        }

        Tags.Clear();
        UseLiveTagRules = false;
    }

    /// <summary>
    /// The ids of the recipes that belong to this book:
    /// (manual picks + live tag matches) minus the blacklist.
    /// </summary>
    public HashSet<int> ResolveRecipeIds(IReadOnlyDictionary<int, IReadOnlyCollection<string>> recipeTags)
    {
        var ids = Recipes.Where(r => !r.IsExcluded).Select(r => r.RecipeId).ToHashSet();

        if (UseLiveTagRules && Tags.Count > 0)
            foreach (var (recipeId, tags) in recipeTags)
                if (MatchesTags(tags)) ids.Add(recipeId);

        foreach (var blocked in Recipes.Where(r => r.IsExcluded))
            ids.Remove(blocked.RecipeId);

        return ids;
    }
}

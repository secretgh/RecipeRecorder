namespace RecipeRecorder.Domain;

/// <summary>A tag rule on a <see cref="RecipeBook"/>. Recipes carrying the tag(s) match the book.</summary>
public class RecipeBookTag
{
    public const int MaxLength = 100;

    public int Id { get; private set; }
    public int RecipeBookId { get; private set; }
    public string Tag { get; private set; } = null!;

    // EF constructor
    private RecipeBookTag() { }

    public RecipeBookTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            throw new ArgumentException("Tag cannot be empty.", nameof(tag));

        tag = tag.Trim();
        if (tag.Length > MaxLength)
            throw new ArgumentException($"Tag cannot be longer than {MaxLength} characters.", nameof(tag));

        Tag = tag;
    }
}

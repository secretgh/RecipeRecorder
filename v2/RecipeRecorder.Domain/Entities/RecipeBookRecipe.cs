namespace RecipeRecorder.Domain;

/// <summary>
/// A per-recipe override on a <see cref="RecipeBook"/>.
/// <c>IsExcluded = false</c>: the recipe was added by hand.
/// <c>IsExcluded = true</c>: the recipe is blacklisted and never appears in the book,
/// even when a tag rule matches it.
/// A book has at most one entry per recipe.
/// </summary>
public class RecipeBookRecipe
{
    public int Id { get; private set; }
    public int RecipeBookId { get; private set; }
    public int RecipeId { get; private set; }
    public bool IsExcluded { get; private set; }

    // EF constructor
    private RecipeBookRecipe() { }

    public RecipeBookRecipe(int recipeId, bool isExcluded)
    {
        if (recipeId <= 0)
            throw new ArgumentException("Recipe id must be positive.", nameof(recipeId));

        RecipeId = recipeId;
        IsExcluded = isExcluded;
    }

    public void SetExcluded(bool isExcluded) => IsExcluded = isExcluded;
}

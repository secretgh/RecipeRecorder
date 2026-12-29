namespace RecipeRecorder.Shared.DTOs
{
    /// <summary>
    /// A recipe book as sent over the API. <see cref="RecipeIds"/> is filled in by the server
    /// and ignored on create and update.
    /// </summary>
    public class RecipeBookDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = null!;           // required
        public string? Description { get; set; }
        public string CoverColor { get; set; } = "#6c757d"; // #RRGGBB

        /// <summary>
        /// True: tag rules are applied live, so recipes tagged later join the book.
        /// False on save: the recipes matching <see cref="Tags"/> at that moment are copied into
        /// <see cref="IncludedRecipeIds"/> and the tag list is not stored.
        /// </summary>
        public bool UseLiveTagRules { get; set; } = true;

        /// <summary>True: a recipe needs every tag in <see cref="Tags"/>. False: any one tag is enough.</summary>
        public bool RequireAllTags { get; set; }

        public List<string> Tags { get; set; } = new();

        /// <summary>Recipes added by hand.</summary>
        public List<int> IncludedRecipeIds { get; set; } = new();

        /// <summary>Blacklisted recipes. They never appear in the book, even if a tag rule matches.</summary>
        public List<int> ExcludedRecipeIds { get; set; } = new();

        /// <summary>Server-resolved membership: manual picks plus live tag matches, minus the blacklist.</summary>
        public List<int> RecipeIds { get; set; } = new();
    }
}

namespace RecipeRecorder.Shared.DTOs
{
    /// <summary>
    /// Request body for the ingredient consolidation endpoint.
    /// </summary>
    public class ConsolidateIngredientsRequest
    {
        /// <summary>The ingredient id to keep.</summary>
        public int KeepId { get; set; }

        /// <summary>The ingredient ids whose recipes will be re-pointed to KeepId, then deleted.</summary>
        public List<int> MergeIds { get; set; } = new();
    }
}

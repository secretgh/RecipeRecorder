namespace RecipeRecorder.Shared.DTOs;

/// <summary>
/// Returned by POST /api/import/url.
/// <see cref="Recipe"/> is populated on success (full or partial).
/// <see cref="IsPartial"/> is true when Schema.org data was found but
/// some fields (e.g. quantities) could not be parsed confidently.
/// <see cref="FallbackText"/> is populated instead when no structured
/// data was found at all — the client should show the paste fallback.
/// </summary>
public class ImportedRecipeResult
{
    /// <summary>Parsed recipe — always present on success, even if partial.</summary>
    public RecipeDto? Recipe { get; set; }

    /// <summary>True when the recipe was parsed but some fields are incomplete.</summary>
    public bool IsPartial { get; set; }

    /// <summary>
    /// Raw text extracted from the page when no Schema.org data was found.
    /// The client should pre-fill the paste fallback textarea with this.
    /// </summary>
    public string? FallbackText { get; set; }

    /// <summary>Human-readable notes about what could and couldn't be parsed.</summary>
    public List<string> ParseWarnings { get; set; } = new();

    /// <summary>The original URL that was imported.</summary>
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>Error message set when the fetch itself failed (network, 4xx/5xx).</summary>
    public string? FetchError { get; set; }

    public bool Success => FetchError == null && (Recipe != null || FallbackText != null);
}

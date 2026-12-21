namespace RecipeRecorder.Application;

/// <summary>Validation and normalization for user-entered API base URLs.</summary>
public static class ApiUrl
{
    /// <summary>Default for desktop and browser clients: the API's https dev profile.</summary>
    public const string LocalDefault = "https://localhost:7187/";

    /// <summary>
    /// Accepts an absolute http or https URL and returns it with a trailing slash.
    /// Returns false (and an error message) for anything else.
    /// </summary>
    public static bool TryNormalize(string? input, out string normalized, out string? error)
    {
        normalized = string.Empty;
        error = null;

        var text = input?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            error = "Enter a URL.";
            return false;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "The URL must start with http:// or https://.";
            return false;
        }

        // Drop any query/fragment; the base address should only be scheme + host + path.
        var builder = new UriBuilder(uri) { Query = string.Empty, Fragment = string.Empty };
        var result = builder.Uri.ToString();
        normalized = result.EndsWith('/') ? result : result + "/";
        return true;
    }
}

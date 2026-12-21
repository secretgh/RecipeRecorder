namespace RecipeRecorder.Application.Interfaces;

/// <summary>
/// Stores the base URL of the RecipeRecorder API that the client talks to.
/// Each host provides its own storage: the web app uses browser localStorage,
/// the MAUI app uses platform Preferences.
/// </summary>
public interface IApiSettings
{
    /// <summary>The URL used when the user has not saved one.</summary>
    Uri DefaultBaseAddress { get; }

    /// <summary>The URL the user saved, or null when the default is in use.</summary>
    Task<string?> GetSavedAsync();

    /// <summary>The URL requests should go to right now (saved value, else default).</summary>
    Task<Uri> GetBaseAddressAsync();

    /// <summary>Saves a normalized URL. Pass null to clear it and return to the default.</summary>
    Task SetAsync(string? normalizedUrl);
}

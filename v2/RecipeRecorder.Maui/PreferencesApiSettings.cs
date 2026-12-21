using RecipeRecorder.Application;
using RecipeRecorder.Application.Interfaces;

namespace RecipeRecorder.Maui;

/// <summary>
/// <see cref="IApiSettings"/> backed by MAUI <see cref="Preferences"/>, which persists
/// in native storage and is not affected by WebView storage being cleared.
/// </summary>
public class PreferencesApiSettings : IApiSettings
{
    private const string PreferenceKey = "rr_api_base_url";

    // The Android emulator reaches the host PC through 10.0.2.2, not localhost.
    // Physical phones have no usable default: set a Dev Tunnel or LAN URL on the Config page.
    public Uri DefaultBaseAddress { get; } = DeviceInfo.Platform == DevicePlatform.Android
        ? new Uri("https://10.0.2.2:7187/")
        : new Uri(ApiUrl.LocalDefault);

    public Task<string?> GetSavedAsync()
    {
        var saved = Preferences.Get(PreferenceKey, string.Empty);
        return Task.FromResult<string?>(string.IsNullOrWhiteSpace(saved) ? null : saved);
    }

    public async Task<Uri> GetBaseAddressAsync()
    {
        var saved = await GetSavedAsync();
        return saved != null && Uri.TryCreate(saved, UriKind.Absolute, out var uri) ? uri : DefaultBaseAddress;
    }

    public Task SetAsync(string? normalizedUrl)
    {
        if (normalizedUrl == null)
            Preferences.Remove(PreferenceKey);
        else
            Preferences.Set(PreferenceKey, normalizedUrl);

        return Task.CompletedTask;
    }
}

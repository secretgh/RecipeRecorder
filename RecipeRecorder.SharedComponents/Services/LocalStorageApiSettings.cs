using Microsoft.JSInterop;
using RecipeRecorder.Application;
using RecipeRecorder.Application.Interfaces;

namespace RecipeRecorder.SharedComponents.Services;

/// <summary>
/// <see cref="IApiSettings"/> backed by browser localStorage.
/// Used by the Blazor WebAssembly host.
/// </summary>
public class LocalStorageApiSettings : IApiSettings
{
    private const string StorageKey = "rr_api_base_url";
    private readonly IJSRuntime _js;

    public LocalStorageApiSettings(IJSRuntime js) => _js = js;

    public Uri DefaultBaseAddress { get; } = new(ApiUrl.LocalDefault);

    public async Task<string?> GetSavedAsync()
    {
        try
        {
            var saved = await _js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            return string.IsNullOrWhiteSpace(saved) ? null : saved;
        }
        catch
        {
            return null;
        }
    }

    public async Task<Uri> GetBaseAddressAsync()
    {
        var saved = await GetSavedAsync();
        return saved != null && Uri.TryCreate(saved, UriKind.Absolute, out var uri) ? uri : DefaultBaseAddress;
    }

    public async Task SetAsync(string? normalizedUrl)
    {
        if (normalizedUrl == null)
            await _js.InvokeVoidAsync("localStorage.removeItem", StorageKey);
        else
            await _js.InvokeVoidAsync("localStorage.setItem", StorageKey, normalizedUrl);
    }
}

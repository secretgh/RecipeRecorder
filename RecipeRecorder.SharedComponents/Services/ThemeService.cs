using Microsoft.JSInterop;

namespace RecipeRecorder.SharedComponents.Services;

/// <summary>
/// Manages the light/dark theme preference.
/// Persists via localStorage on web; components apply the preference by
/// calling <see cref="ApplyAsync"/> after the DOM is ready.
/// </summary>
public class ThemeService
{
    private const string StorageKey = "rr_theme";
    private const string Dark  = "dark";
    private const string Light = "light";

    private readonly IJSRuntime _js;

    public string Current { get; private set; } = Light;
    public bool IsDark => Current == Dark;

    public event Action? OnChanged;

    public ThemeService(IJSRuntime js)
    {
        _js = js;
    }

    /// <summary>
    /// Loads the saved preference from localStorage and applies it to the
    /// document. Call this once from the root layout's OnAfterRenderAsync.
    /// </summary>
    public async Task InitAsync()
    {
        try
        {
            var saved = await _js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
            Current = saved == Dark ? Dark : Light;
        }
        catch
        {
            Current = Light;
        }

        await ApplyAsync();
    }

    public async Task SetThemeAsync(string theme)
    {
        Current = theme == Dark ? Dark : Light;

        try
        {
            await _js.InvokeVoidAsync("localStorage.setItem", StorageKey, Current);
        }
        catch { /* localStorage unavailable — apply in memory only */ }

        await ApplyAsync();
        OnChanged?.Invoke();
    }

    public Task ToggleAsync() => SetThemeAsync(IsDark ? Light : Dark);

    // Writes data-bs-theme="dark|light" onto <html> — Bootstrap 5.3 picks this up natively.
    private async Task ApplyAsync()
    {
        try
        {
            await _js.InvokeVoidAsync(
                "eval",
                $"document.documentElement.setAttribute('data-bs-theme','{Current}')");
        }
        catch { /* pre-render / JS unavailable */ }
    }
}

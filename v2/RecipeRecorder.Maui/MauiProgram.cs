using Microsoft.Extensions.Logging;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using RecipeRecorder.SharedComponents.Services;

namespace RecipeRecorder.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddMauiBlazorWebView();

        // HTTP client pointing at the API — same approach as the web project.
        // The base address can be overridden by the user via the Config page
        // (stored in localStorage / Preferences) in a future iteration.
        builder.Services.AddScoped(sp =>
            new HttpClient { BaseAddress = new Uri("https://localhost:7187/") });

        builder.Services.AddScoped<IRecipeService, RecipeAppService>();

        // Theme persistence — scoped so each BlazorWebView gets its own instance.
        builder.Services.AddScoped<ThemeService>();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}

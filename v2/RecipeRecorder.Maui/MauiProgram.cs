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

        // The API base address is not fixed here. RecipeAppService reads it from
        // IApiSettings on every request, and the user edits it on the Config page.
        builder.Services.AddScoped(_ => new HttpClient());
        builder.Services.AddSingleton<IApiSettings, PreferencesApiSettings>();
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

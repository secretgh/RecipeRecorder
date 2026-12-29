using Microsoft.Extensions.Logging;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using RecipeRecorder.Local;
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

        // The phone database is the main data source. IRecipeService and IRecipeBookService run the
        // same services as the API, against a SQLite file in the app's private storage.
        builder.Services.AddLocalData(Path.Combine(FileSystem.AppDataDirectory, "recipes.db"));

        // URL import fetches the page from the phone, so it works without the API server.
        builder.Services.AddTransient<IRecipeImportService>(_ =>
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; RecipeRecorder/2.0)");
            return new RecipeImportService(http);
        });

        // Recipe photos: camera and gallery through MediaPicker, text read on the phone with a free engine.
        builder.Services.AddSingleton<IPhotoCapture, MauiPhotoCapture>();
#if ANDROID
        builder.Services.AddSingleton<IPhotoTextRecognizer, AndroidPhotoTextRecognizer>();
#elif WINDOWS
        builder.Services.AddSingleton<IPhotoTextRecognizer, WindowsPhotoTextRecognizer>();
#endif

        // The API server is only used by Sync. Its base address comes from IApiSettings on every
        // request, and the user edits it on the Config page.
        builder.Services.AddSingleton<IApiSettings, PreferencesApiSettings>();
        builder.Services.AddSingleton<IRemoteServer>(sp =>
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var settings = sp.GetRequiredService<IApiSettings>();
            return new RemoteServer(new RecipeAppService(http, settings), new RecipeBookAppService(http, settings));
        });
        builder.Services.AddPhoneSync();

        // Config page connection test uses this client.
        builder.Services.AddScoped(_ => new HttpClient());

        // Theme persistence — scoped so each BlazorWebView gets its own instance.
        builder.Services.AddScoped<ThemeService>();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}

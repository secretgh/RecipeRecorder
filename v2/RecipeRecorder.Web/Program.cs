using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using RecipeRecorder.Web;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using RecipeRecorder.SharedComponents.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<IApiSettings, LocalStorageApiSettings>();
builder.Services.AddScoped<IRecipeService, RecipeAppService>();
builder.Services.AddScoped<IRecipeBookService, RecipeBookAppService>();
builder.Services.AddScoped<ThemeService>();
builder.Services.AddScoped<IPhotoTextRecognizer, WebPhotoTextRecognizer>();

await builder.Build().RunAsync();

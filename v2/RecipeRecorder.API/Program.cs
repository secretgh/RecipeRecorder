using Microsoft.EntityFrameworkCore;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using RecipeRecorder.Domain.Interfaces;
using RecipeRecorder.Infrastructure;
using RecipeRecorder.Infrastructure.Repos;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddDbContext<RecipeDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("local")));

// Register custom interfaces
builder.Services.AddScoped<IRecipeRepo, RecipeRepo>();
builder.Services.AddScoped<IIngredientRepo, IngredientRepo>();
builder.Services.AddScoped<IRecipeService, RecipeAPIService>();
builder.Services.AddScoped<IRecipeBookRepo, RecipeBookRepo>();
builder.Services.AddScoped<IRecipeBookService, RecipeBookAPIService>();

// Recipe import — uses a named HttpClient with a browser-like User-Agent
// so recipe sites don't reject the server-side fetch.
builder.Services.AddHttpClient<IRecipeImportService, RecipeImportService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(
        "Mozilla/5.0 (compatible; RecipeRecorder/2.0; +https://github.com/RecipeRecorder)");
});

builder.Services.AddControllers();

builder.Services.AddCors(
    options =>
    {
        options.AddPolicy(
            name: "AllowedOrigins",
            policy =>
            {
                policy.WithOrigins(
                    "https://localhost:7187",
                    "https://localhost:7063"
                ).AllowAnyHeader().AllowAnyMethod();
            }
        );
    }    
);

var app = builder.Build();

app.UseCors("AllowedOrigins");

// Development only: Dev Tunnels forward to the plain-HTTP port, and redirecting those
// requests to https://localhost would break remote clients. The tunnel itself serves HTTPS.
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthorization();

app.MapControllers();

app.Run();
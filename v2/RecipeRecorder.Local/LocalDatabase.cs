using Microsoft.EntityFrameworkCore;
using RecipeRecorder.Application.Sync;

namespace RecipeRecorder.Local;

/// <summary>
/// Creates the phone database on first use and makes sure ids created on the phone start at
/// <see cref="LocalIds.Start"/>, a range the server will never reach.
/// </summary>
public class LocalDatabase
{
    // Tables whose ids are visible to the user or used as sync keys.
    private static readonly string[] SeededTables = { "Recipes", "RecipeBooks", "Ingredients" };

    private readonly IDbContextFactory<LocalDbContext> _factory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _ready;

    public LocalDatabase(IDbContextFactory<LocalDbContext> factory)
    {
        _factory = factory;
    }

    public async Task EnsureReadyAsync()
    {
        if (_ready) return;

        await _gate.WaitAsync();
        try
        {
            if (_ready) return;

            await using var context = await _factory.CreateDbContextAsync();
            var created = await context.Database.EnsureCreatedAsync();

            if (created)
            {
                // AUTOINCREMENT tables hand out max(seq) + 1, so seeding seq = Start - 1 makes the first
                // phone-created row get exactly Start. Downloaded rows use explicit (lower) ids and
                // never move the counter below this value.
                foreach (var table in SeededTables)
                {
                    await context.Database.ExecuteSqlRawAsync(
                        $"INSERT INTO sqlite_sequence (name, seq) SELECT '{table}', {LocalIds.Start - 1} " +
                        $"WHERE NOT EXISTS (SELECT 1 FROM sqlite_sequence WHERE name = '{table}')");
                }
            }

            _ready = true;
        }
        finally
        {
            _gate.Release();
        }
    }
}

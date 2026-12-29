using Microsoft.EntityFrameworkCore;
using RecipeRecorder.Infrastructure;

namespace RecipeRecorder.Local;

/// <summary>
/// The phone database context: everything in <see cref="RecipeDbContext"/> plus <see cref="SyncLinks"/>.
/// Sync links are not part of <see cref="RecipeDbContext"/>, so the SQL Server schema is unaffected.
/// </summary>
public class LocalDbContext : RecipeDbContext
{
    public LocalDbContext(DbContextOptions<LocalDbContext> options) : base(options) { }

    public DbSet<SyncLink> SyncLinks => Set<SyncLink>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<SyncLink>(entity =>
        {
            entity.HasKey(l => l.Id);
            entity.HasIndex(l => new { l.EntityType, l.LocalId }).IsUnique();
            entity.HasIndex(l => new { l.EntityType, l.ServerId }).IsUnique();
        });
    }
}

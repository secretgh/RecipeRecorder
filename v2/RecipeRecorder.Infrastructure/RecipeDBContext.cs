using Microsoft.EntityFrameworkCore;
using RecipeRecorder.Domain;

namespace RecipeRecorder.Infrastructure
{
    public class RecipeDbContext : DbContext
    {
        public RecipeDbContext(DbContextOptions<RecipeDbContext> options) : base(options) { }

        /// <summary>For derived contexts, such as the phone database context.</summary>
        protected RecipeDbContext(DbContextOptions options) : base(options) { }

        public DbSet<Recipe> Recipes => Set<Recipe>();
        public DbSet<Ingredient> Ingredients => Set<Ingredient>();
        public DbSet<RecipeIngredient> RecipeIngredients => Set<RecipeIngredient>();
        public DbSet<RecipeStep> RecipeSteps => Set<RecipeStep>();
        public DbSet<RecipeTag> RecipeTags => Set<RecipeTag>();
        public DbSet<RecipeBook> RecipeBooks => Set<RecipeBook>();
        public DbSet<RecipeBookTag> RecipeBookTags => Set<RecipeBookTag>();
        public DbSet<RecipeBookRecipe> RecipeBookRecipes => Set<RecipeBookRecipe>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Recipe
            modelBuilder.Entity<Recipe>(entity =>
            {
                entity.HasKey(r => r.Id);
                entity.Property(r => r.RecipeName).IsRequired();

                // Relationships
                entity.HasMany(r => r.RecipeIngredients)
                      .WithOne()
                      .HasForeignKey(ri => ri.RecipeId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasMany(r => r.RecipeSteps)
                      .WithOne()
                      .HasForeignKey(rs => rs.RecipeId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasMany(r => r.RecipeTags)
                      .WithOne()
                      .HasForeignKey(rt => rt.RecipeId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // Ingredient
            modelBuilder.Entity<Ingredient>(entity =>
            {
                entity.HasKey(i => i.Id);
                entity.Property(i => i.NormalizedName).IsRequired();
                entity.Property(i => i.IngredientName).IsRequired();
                entity.HasIndex(i => i.NormalizedName).IsUnique();
            });

            // RecipeIngredient
            modelBuilder.Entity<RecipeIngredient>(entity =>
            {
                entity.HasKey(ri => ri.IngId);
                entity.Property(ri => ri.Quantity).IsRequired();
            });

            // RecipeStep
            modelBuilder.Entity<RecipeStep>(entity =>
            {
                entity.HasKey(rs => rs.Id);
                entity.Property(rs => rs.Instruction).IsRequired();
            });

            // RecipeTag
            modelBuilder.Entity<RecipeTag>(entity =>
            {
                entity.HasKey(rt => rt.Id);
                entity.Property(rt => rt.Tag).IsRequired();
            });

            // RecipeBook
            modelBuilder.Entity<RecipeBook>(entity =>
            {
                entity.HasKey(b => b.Id);
                entity.Property(b => b.Name).IsRequired().HasMaxLength(RecipeBook.MaxNameLength);
                entity.Property(b => b.Description).HasMaxLength(RecipeBook.MaxDescriptionLength);
                entity.Property(b => b.CoverColor).IsRequired().HasMaxLength(7);

                entity.HasMany(b => b.Tags)
                      .WithOne()
                      .HasForeignKey(t => t.RecipeBookId)
                      .OnDelete(DeleteBehavior.Cascade);

                entity.HasMany(b => b.Recipes)
                      .WithOne()
                      .HasForeignKey(r => r.RecipeBookId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // RecipeBookTag
            modelBuilder.Entity<RecipeBookTag>(entity =>
            {
                entity.HasKey(t => t.Id);
                entity.Property(t => t.Tag).IsRequired().HasMaxLength(RecipeBookTag.MaxLength);
                entity.HasIndex(t => new { t.RecipeBookId, t.Tag }).IsUnique();
            });

            // RecipeBookRecipe: deleting a recipe removes its book entries
            modelBuilder.Entity<RecipeBookRecipe>(entity =>
            {
                entity.HasKey(r => r.Id);
                entity.HasIndex(r => new { r.RecipeBookId, r.RecipeId }).IsUnique();
                entity.HasOne<Recipe>()
                      .WithMany()
                      .HasForeignKey(r => r.RecipeId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            base.OnModelCreating(modelBuilder);
        }
    }
}

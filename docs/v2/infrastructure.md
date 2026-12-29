# v2 — Infrastructure Layer

**Project:** `v2/RecipeRecorder.Infrastructure`  
**Namespace:** `RecipeRecorder.Infrastructure`

The Infrastructure layer implements the repository interfaces defined in the Domain, using Entity Framework Core against a SQL Server database. It also contains a connectivity guard (`ConnectionChecker`) that all repos use before executing any database call.

---

## RecipeDbContext
**File:** `Infrastructure/RecipeDBContext.cs`  
**Namespace:** `RecipeRecorder.Infrastructure`  
**Base class:** `DbContext`

The EF Core database context. Configures all entity relationships, constraints, and indexes. Registered as scoped in `API/Program.cs`.

### Constructor: `RecipeDbContext(DbContextOptions<RecipeDbContext> options)`
Accepts EF Core options. Connection string is supplied via `API/Program.cs`.  
**Used by:** `API/Program.cs` → `builder.Services.AddDbContext<RecipeDbContext>(...)`, injected into `RecipeRepo` and `IngredientRepo`.

### DbSet Properties

| Property | Entity | Notes |
|---|---|---|
| `Recipes` | `Recipe` | Via `Set<Recipe>()` |
| `Ingredients` | `Ingredient` | Via `Set<Ingredient>()` |
| `RecipeIngredients` | `RecipeIngredient` | Via `Set<RecipeIngredient>()` |
| `RecipeSteps` | `RecipeStep` | Via `Set<RecipeStep>()` |
| `RecipeTags` | `RecipeTag` | Via `Set<RecipeTag>()` |
| `RecipeBooks` | `RecipeBook` | Via `Set<RecipeBook>()` |
| `RecipeBookTags` | `RecipeBookTag` | Via `Set<RecipeBookTag>()` |
| `RecipeBookRecipes` | `RecipeBookRecipe` | Via `Set<RecipeBookRecipe>()` |

### `OnModelCreating(ModelBuilder modelBuilder)`
Configures all entity shapes and relationships:

| Entity | Configuration |
|---|---|
| `Recipe` | PK on `Id`; required `RecipeName`; cascade-delete for `RecipeIngredients`, `RecipeSteps`, `RecipeTags` (FK = `RecipeId`) |
| `Ingredient` | PK on `Id`; required `NormalizedName` and `IngredientName`; unique index on `NormalizedName` |
| `RecipeIngredient` | PK on `IngId`; required `Quantity` |
| `RecipeStep` | PK on `Id`; required `Instruction` |
| `RecipeTag` | PK on `Id`; required `Tag` |
| `RecipeBook` | PK on `Id`; required `Name` (max 100) and `CoverColor` (max 7); `Description` max 1000; cascade-delete for `Tags` and `Recipes` (FK = `RecipeBookId`) |
| `RecipeBookTag` | PK on `Id`; required `Tag` (max 100); unique index on (`RecipeBookId`, `Tag`) |
| `RecipeBookRecipe` | PK on `Id`; unique index on (`RecipeBookId`, `RecipeId`); FK to `Recipe` with cascade delete, so deleting a recipe removes its book entries |

**Used by:** Called internally by EF Core during model initialization.

---

## ConnectionChecker
**File:** `Infrastructure/Repos/ConnectionChecker.cs`

Static utility called by all repository methods before touching the database. Guards against running queries when SQL Server is unreachable.

#### `IsDBUp(RecipeDbContext context)` → `Task<bool>` _(static)_
Attempts to open a connection using `context.Database.CanConnectAsync()`.  
Returns `true` if reachable, `false` otherwise.  
**Used by:** Every method in `RecipeRepo` and `IngredientRepo`.

---

## RecipeRepo
**File:** `Infrastructure/Repos/RecipeRepo.cs`  
**Namespace:** `RecipeRecorder.Infrastructure.Repos`  
**Implements:** `IRecipeRepo`  
**Dependencies:** `RecipeDbContext`

EF Core implementation of the recipe repository. All methods check `ConnectionChecker.IsDBUp()` before executing. Methods degrade gracefully (return empty/null) when the DB is down rather than throwing.

### Constructor: `RecipeRepo(RecipeDbContext context)`
**Used by:** DI — registered in `API/Program.cs` → `builder.Services.AddScoped<IRecipeRepo, RecipeRepo>()`

### Methods

#### `AddAsync(Recipe recipe)` → `Task<Recipe>`
Adds the recipe to the context and calls `SaveChangesAsync()` — EF assigns the `Id` at this point.  
Returns the recipe (with populated `Id`) regardless of DB state.  
**Called by:** `RecipeAPIService.CreateAsync()`

#### `GetAllAsync()` → `Task<List<Recipe>>`
Fetches all recipes with full includes:
- `RecipeIngredients` → `ThenInclude(ri => ri.Ingredient)`
- `RecipeSteps`
- `RecipeTags`

Uses `.AsSplitQuery()` for better performance on multiple collection includes.  
Returns empty list if DB is down.  
**Called by:** `RecipeAPIService.GetAllAsync()`

#### `GetByIdAsync(int id)` → `Task<Recipe?>`
Fetches a single recipe with the same full includes as `GetAllAsync`, filtered by `r.Id == id`.  
Uses `.AsSplitQuery()`.  
Returns null if not found or DB is down.  
**Called by:** `RecipeAPIService.GetByIdAsync()`, `RecipeAPIService.UpdateAsync()`, `RecipeAPIService.DeleteAsync()`

#### `UpdateAsync(Recipe recipe)`
Calls `_context.Recipes.Update(recipe)` and `SaveChangesAsync()`.  
**Called by:** `RecipeAPIService.UpdateAsync()`

#### `DeleteAsync(int id)`
Finds the recipe by id, removes it, and calls `SaveChangesAsync()`. No-ops if the recipe doesn't exist or the DB is down.  
**Called by:** `RecipeAPIService.DeleteAsync()`

---

## IngredientRepo
**File:** `Infrastructure/Repos/IngredientRepo.cs`  
**Namespace:** `RecipeRecorder.Infrastructure.Repos`  
**Implements:** `IIngredientRepo`  
**Dependencies:** `RecipeDbContext`

EF Core implementation of the ingredient repository. All methods use `ConnectionChecker.IsDBUp()` before executing. Has a private `NormalizeName` helper that mirrors the domain entity's logic to ensure consistent lookups.

### Constructor: `IngredientRepo(RecipeDbContext context)`
**Used by:** DI — registered in `API/Program.cs` → `builder.Services.AddScoped<IIngredientRepo, IngredientRepo>()`

### Methods

#### `GetByIdAsync(int id, CancellationToken)` → `Task<Ingredient?>`
Finds an ingredient by PK using `FindAsync`. Returns null if not found or DB is down.  
**Called by:** `IngredientRepo.DeleteAsync()` (internally), and available for direct use.

#### `GetByNameAsync(string name, CancellationToken)` → `Task<Ingredient?>`
Normalizes the name and queries `NormalizedName == normalized`. Returns null if not found.  
**Called by:** (available for future use)

#### `GetAllAsync(CancellationToken)` → `Task<List<Ingredient>>`
Fetches all ingredients ordered by `IngredientName`. Returns empty list if DB is down.  
**Called by:** (available for direct use or future endpoints)

#### `AddAsync(Ingredient ingredient, CancellationToken)` → `Task<Ingredient>`
Sets `NormalizedName` before inserting, then calls `SaveChangesAsync()`.  
**Called by:** (available; prefer `GetOrCreateAsync` when uniqueness matters)

#### `UpdateAsync(Ingredient ingredient, CancellationToken)` → `Task<Ingredient>`
Sets `NormalizedName` and calls `_context.Ingredients.Update()` + `SaveChangesAsync()`.  
**Called by:** (available for ingredient edit flows)

#### `DeleteAsync(int id, CancellationToken)`
Looks up the ingredient via `GetByIdAsync`, removes it if found, and calls `SaveChangesAsync()`.  
**Called by:** `RecipeAPIService` (future delete-ingredient endpoint)

#### `GetOrCreateAsync(string name, CancellationToken)` → `Task<Ingredient>`
Upsert operation:
1. Normalizes the name.
2. Queries for an existing ingredient by `NormalizedName`.
3. If found, returns it immediately.
4. If not found, creates a new `Ingredient(name.Trim())`, adds it, and saves.

Returns an empty `Ingredient()` object if the DB is down (safe fallback).  
**Called by:** `RecipeAPIService.CreateAsync()` — ensures ingredients exist before linking them to a recipe.

#### `SearchAsync(string searchTerm, int maxResults, CancellationToken)` → `Task<List<Ingredient>>`
Normalizes `searchTerm`, queries `NormalizedName.Contains(normalized)`, orders by `IngredientName`, and takes up to `maxResults`.  
Returns empty list if DB is down.  
**Called by:** `RecipeAPIService.SearchIngredientsAsync()` → `RecipesController.SearchIngredients()`

#### `MergeIngredientsAsync(int keepId, List<int> mergeIds, CancellationToken)` → `Task<bool>`
Consolidates duplicate ingredient records into one:
1. Validates input — returns `false` if `mergeIds` is empty, `keepId` is in `mergeIds`, or the DB is down.
2. Loads the keep `Ingredient` entity; returns `false` if not found.
3. Loads all `RecipeIngredient` rows (with `Ingredient` navigation) whose ingredient id is in `mergeIds`.
4. Replaces the `Ingredient` navigation reference on each row with the keep ingredient (EF change tracking handles the FK update).
5. Removes the duplicate `Ingredient` records from the `Ingredients` table.
6. Saves all changes in one `SaveChangesAsync` call.

Returns `true` on success.  
**Called by:** `RecipeAPIService.ConsolidateIngredientsAsync()` → `RecipesController.ConsolidateIngredients()`

#### `NormalizeName(string name)` → `string` _(private static)_
Trims and lowercases the name. Used internally before any name-based query or insert.


---

## RecipeRepo additions

#### `GetTagsByRecipeAsync()` → `Task<Dictionary<int, IReadOnlyCollection<string>>>`
Returns every recipe id mapped to its tag names (an empty collection for untagged recipes). Reads only ids and tag text with `AsNoTracking`, so it is cheaper than `GetAllAsync()`. Returns an empty dictionary when the DB is down.  
**Called by:** `RecipeBookAPIService`

---

## RecipeBookRepo
**File:** `Infrastructure/Repos/RecipeBookRepo.cs`  
**Implements:** `IRecipeBookRepo`  
**Dependencies:** `RecipeDbContext`  
**Registered by:** `API/Program.cs` → `AddScoped<IRecipeBookRepo, RecipeBookRepo>()`

Same DB-down behavior as the other repos (`ConnectionChecker.IsDBUp()` first, empty or null results otherwise).

| Method | Description |
|---|---|
| `GetAllAsync()` | Books with `Tags` and `Recipes` included (split query), ordered by name |
| `GetByIdAsync(int id)` | One book with `Tags` and `Recipes`, tracked by EF |
| `AddAsync(RecipeBook)` | Add and save; EF assigns the id |
| `UpdateAsync(RecipeBook)` | Calls `SaveChangesAsync()` only. The book is already tracked from `GetByIdAsync`, so EF saves the added, changed and removed child rows. `DbSet.Update()` is not used because it mishandles new children of a tracked graph |
| `DeleteAsync(int id)` | Removes the book; tags and entries cascade |

---

## Migrations
Migrations live in `Infrastructure/Migrations`. The API does not apply them on start-up. Run `dotnet ef database update` as described in [recipe-books.md](./recipe-books.md#applying-the-migration). The `dotnet-ef` tool is pinned as a local tool in `v2/.config/dotnet-tools.json` (`dotnet tool restore`).

| Migration | Adds |
|---|---|
| `20250817165958_InitCreate` | Initial schema |
| `20250826230733_IngredientsEdit` | Ingredient normalized name |
| `20261222182626_RecipeBooks` | `RecipeBooks`, `RecipeBookTags`, `RecipeBookRecipes` tables and indexes |


---

## RecipeDbContext and the phone database
`RecipeDbContext` has a second, `protected` constructor taking non-generic `DbContextOptions`. `RecipeRecorder.Local.LocalDbContext` derives from it for the phone's SQLite database and adds a `SyncLinks` table. The same repositories (`RecipeRepo`, `IngredientRepo`, `RecipeBookRepo`) run unchanged on SQLite. The SQL Server migrations apply to SQL Server only. See [phone-database-and-sync.md](./phone-database-and-sync.md).

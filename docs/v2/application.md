# v2 — Application Layer

**Project:** `v2/RecipeRecorder.Application`  
**Namespace:** `RecipeRecorder.Application`

The Application layer contains the use-case logic. It depends on the Domain (entities and interfaces) and on `RecipeRecorder.Shared` (DTOs), but never on Infrastructure or any HTTP framework directly.

Two concrete implementations of `IRecipeService` exist — one runs **server-side** (orchestrates repositories), the other runs **client-side** (makes HTTP calls to the API).

---

## IRecipeService
**File:** `Application/Interfaces/IRecipeService.cs`  
**Namespace:** `RecipeRecorder.Application.Interfaces`

The single application-layer contract shared by both the API and the browser clients.

| Method | Returns | Description |
|---|---|---|
| `GetAllAsync()` | `Task<List<RecipeDto>>` | Fetch all recipes as DTOs |
| `GetByIdAsync(int id)` | `Task<RecipeDto?>` | Fetch a single recipe DTO by id, null if not found |
| `CreateAsync(RecipeDto dto)` | `Task<RecipeDto>` | Create a new recipe, return the created DTO (with id) |
| `UpdateAsync(int id, RecipeDto dto)` | `Task<bool>` | Update an existing recipe; returns `false` if not found |
| `DeleteAsync(int id)` | `Task<bool>` | Delete a recipe by id; returns `false` if not found |
| `SearchIngredientsAsync(string query, int limit)` | `Task<List<IngredientDto>>` | Autocomplete ingredient search |
| `GetAllIngredientsAsync()` | `Task<List<IngredientDto>>` | Fetch all ingredients ordered by name |
| `ConsolidateIngredientsAsync(int keepId, List<int> mergeIds)` | `Task<bool>` | Merge duplicate ingredients into one; re-points all affected recipes |

**Implemented by:**
- `RecipeAPIService` — server-side (registered in `API/Program.cs`)
- `RecipeAppService` — client-side (registered in `Web/Program.cs`)

**Used by:**
- `RecipesController` (API layer)
- `RecipeList.razor`, and other Blazor pages via `@inject IRecipeService`

---

## RecipeAPIService _(server-side)_
**File:** `Application/Services/RecipeAPIService.cs`  
**Namespace:** `RecipeRecorder.Application.Services`  
**Implements:** `IRecipeService`  
**Dependencies:** `IRecipeRepo`, `IIngredientRepo`

Runs inside `RecipeRecorder.API`. Orchestrates repository operations, maps between domain entities and DTOs, and enforces application-level rules (e.g. ingredient upsert on create).

### Constructor: `RecipeAPIService(IRecipeRepo repository, IIngredientRepo ingredientRepo)`
Receives both repositories via DI.  
**Registered by:** `API/Program.cs` → `builder.Services.AddScoped<IRecipeService, RecipeAPIService>()`

---

### Methods

#### `GetAllAsync()` → `Task<List<RecipeDto>>`
Calls `IRecipeRepo.GetAllAsync()`, maps each `Recipe` to a `RecipeDto` via `MapToDto()`.  
**Called by:** `RecipesController.GetAll()`

#### `GetByIdAsync(int id)` → `Task<RecipeDto?>`
Calls `IRecipeRepo.GetByIdAsync(id)`. Returns null if not found, otherwise maps with `MapToDto()`.  
**Called by:** `RecipesController.Get(int id)`

#### `CreateAsync(RecipeDto dto)` → `Task<RecipeDto>`
Full create flow:
1. Constructs a new `Recipe` domain entity from the DTO name/desc.
2. For each ingredient DTO → calls `IIngredientRepo.GetOrCreateAsync()` to upsert the ingredient, then `Recipe.AddIngredient(new RecipeIngredient(...))`.
3. For each step DTO → `Recipe.AddStep(new RecipeStep(...))`.
4. For each tag DTO → `Recipe.AddTag(new RecipeTag(...))`.
5. Calls `IRecipeRepo.AddAsync(recipe)`.
6. Maps the persisted entity back to a DTO and returns it.

The DTO arriving here must have `Steps`, `Ingredients`, and `Tags` already populated. The client ensures this by calling `RecipeWizardData.SyncToRecipe()` before invoking the API (see `RecipeWizardRoot.SaveRecipe()`).

**Called by:** `RecipesController.Create(RecipeDto dto)`

#### `UpdateAsync(int id, RecipeDto dto)` → `Task<bool>`
1. Loads the existing recipe via `IRecipeRepo.GetByIdAsync(id)`. Returns `false` if not found.
2. Updates name and description via domain methods.
3. Clears and rebuilds ingredients (creates transient `Ingredient` objects — does not upsert), steps, and tags.
4. Calls `IRecipeRepo.UpdateAsync(existingRecipe)`.
5. Returns `true`.

**Called by:** `RecipesController.Update(int id, RecipeDto dto)`

#### `DeleteAsync(int id)` → `Task<bool>`
Checks existence via `IRecipeRepo.GetByIdAsync(id)`, returns `false` if missing. Calls `IRecipeRepo.DeleteAsync(id)` and returns `true`.  
**Called by:** `RecipesController.Delete(int id)`

#### `SearchIngredientsAsync(string query, int limit)` → `Task<List<IngredientDto>>`
Calls `IIngredientRepo.SearchAsync(query, limit)`, maps results to `IngredientDto` list.  
**Called by:** `RecipesController.SearchIngredients(string query, int limit)`

#### `GetAllIngredientsAsync()` → `Task<List<IngredientDto>>`
Calls `IIngredientRepo.GetAllAsync()`, maps every result to an `IngredientDto` ordered by name.  
**Called by:** `RecipesController.GetAllIngredients()`

#### `ConsolidateIngredientsAsync(int keepId, List<int> mergeIds)` → `Task<bool>`
Delegates to `IIngredientRepo.MergeIngredientsAsync(keepId, mergeIds)`. Returns `true` on success, `false` if the keep ingredient is missing or the DB is unavailable.  
**Called by:** `RecipesController.ConsolidateIngredients()`

#### `MapToDto(Recipe r)` → `RecipeDto` _(private static)_
Central mapping helper. Converts a fully-loaded `Recipe` entity (including all navigation properties) to a `RecipeDto`, recursively mapping `RecipeIngredient`, `RecipeStep`, and `RecipeTag` collections.  
**Called by:** `GetAllAsync()`, `GetByIdAsync()`, `CreateAsync()`

---

## RecipeAppService _(client-side)_
**File:** `Application/Services/RecipeAppService.cs`  
**Namespace:** `RecipeRecorder.Application.Services`  
**Implements:** `IRecipeService`  
**Dependencies:** `HttpClient`

Runs inside `RecipeRecorder.Web` (Blazor WASM) and `RecipeRecorder.Maui`. Makes HTTP calls to `RecipeRecorder.API`. The API base address is not fixed: it comes from `IApiSettings` and is read on every request (see [Dev Tunnels and API Connection Settings](./dev-tunnels.md)).

### Constructor: `RecipeAppService(HttpClient client, IApiSettings settings)`
Stores both. Adds the `X-Tunnel-Skip-AntiPhishing-Page` header so Dev Tunnels does not return its browser warning page. Each method builds an absolute URI from `IApiSettings.GetBaseAddressAsync()` and does not set `HttpClient.BaseAddress`.  
**Registered by:** `Web/Program.cs` and `Maui/MauiProgram.cs` → `AddScoped<IRecipeService, RecipeAppService>()`, alongside the host's own `IApiSettings`.

---

### Methods

#### `GetAllAsync()` → `Task<List<RecipeDto>>`
GET `api/recipes`. Returns deserialized list of recipe DTOs.  
**API endpoint:** `RecipesController.GetAll()`  
**Called by:** `RecipeList.razor` on `OnInitialized`

#### `GetByIdAsync(int id)` → `Task<RecipeDto?>`
GET `api/recipes/{id}`. Returns the recipe DTO or null if not found.  
**API endpoint:** `RecipesController.Get(int id)`

#### `CreateAsync(RecipeDto dto)` → `Task<RecipeDto>`
POST `api/recipes` with the DTO body. Returns the created DTO (with server-assigned id).  
**API endpoint:** `RecipesController.Create(RecipeDto dto)`

#### `UpdateAsync(int id, RecipeDto dto)` → `Task<bool>`
PUT `api/recipes/{id}` with the DTO body. Returns `true` if the response is successful.  
**API endpoint:** `RecipesController.Update(int id, RecipeDto dto)`

#### `DeleteAsync(int id)` → `Task<bool>`
DELETE `api/recipes/{id}`. Returns `true` if successful.  
**API endpoint:** `RecipesController.Delete(int id)`

#### `SearchIngredientsAsync(string query, int limit)` → `Task<List<IngredientDto>>`
GET `api/ingredients/search?query={query}&limit={limit}`. Returns matching ingredient DTOs.  
**API endpoint:** `RecipesController.SearchIngredients()`

#### `GetAllIngredientsAsync()` → `Task<List<IngredientDto>>`
GET `api/ingredients`. Returns all ingredient DTOs ordered by name.  
**API endpoint:** `RecipesController.GetAllIngredients()`  
**Called by:** `IngredientRegistry.razor` on `OnInitializedAsync`

#### `ConsolidateIngredientsAsync(int keepId, List<int> mergeIds)` → `Task<bool>`
POST `api/ingredients/consolidate` with a `ConsolidateIngredientsRequest` body (`{ KeepId, MergeIds }`). Returns `true` if the response is successful.  
**API endpoint:** `RecipesController.ConsolidateIngredients()`  
**Called by:** `IngredientRegistry.razor` on consolidation confirmation


---

## IRecipeBookService
**File:** `Application/Interfaces/IRecipeBookService.cs`  
**Namespace:** `RecipeRecorder.Application.Interfaces`

The contract for recipe books (see [recipe-books.md](./recipe-books.md)). Kept separate from `IRecipeService` so the recipe service does not keep growing.

| Method | Returns | Description |
|---|---|---|
| `GetAllAsync()` | `Task<List<RecipeBookDto>>` | All books ordered by name, each with resolved `RecipeIds` |
| `GetByIdAsync(int id)` | `Task<RecipeBookDto?>` | One book, or null |
| `CreateAsync(RecipeBookDto dto)` | `Task<RecipeBookDto>` | Create a book. Server side throws `ArgumentException` for invalid input |
| `UpdateAsync(int id, RecipeBookDto dto)` | `Task<bool>` | Replace details, tag rules, manual picks and blacklist. `false` if not found |
| `DeleteAsync(int id)` | `Task<bool>` | Delete the book only. `false` if not found |
| `AddRecipeAsync(int bookId, int recipeId)` | `Task<bool>` | Manual pick; lifts a blacklist entry. `false` if the book or recipe is missing |
| `RemoveRecipeAsync(int bookId, int recipeId)` | `Task<bool>` | Remove a recipe (blacklists it when a live tag rule matches). `false` if the book or recipe is missing |

**Implemented by:** `RecipeBookAPIService` (server, registered in `API/Program.cs`) and `RecipeBookAppService` (client, registered in `Web/Program.cs` and `Maui/MauiProgram.cs`).

---

## RecipeBookAPIService _(server-side)_
**File:** `Application/Services/RecipeBookAPIService.cs`  
**Implements:** `IRecipeBookService`  
**Dependencies:** `IRecipeBookRepo`, `IRecipeRepo`

- **Reads** load the books, then call `IRecipeRepo.GetTagsByRecipeAsync()` once and let `RecipeBook.ResolveRecipeIds()` work out membership. `MapToDto` fills `Tags`, `IncludedRecipeIds`, `ExcludedRecipeIds` and `RecipeIds`.
- **`CreateAsync` / `UpdateAsync`** apply details through the domain entity, then `ApplyRulesAsync`: set tags, set the live and any/all flags, replace manual picks and blacklist, and when `UseLiveTagRules` is false call `FreezeTagRules` so the matching recipes become manual picks and the tags are dropped. Domain validation errors surface as `ArgumentException`, which `RecipeBooksController` turns into HTTP 400.
- **`AddRecipeAsync`** checks that the recipe exists, then calls `RecipeBook.IncludeRecipe`.
- **`RemoveRecipeAsync`** decides whether a live tag rule matches the recipe and calls `RecipeBook.RemoveRecipe`, which blacklists or deletes the entry.

## RecipeBookAppService _(client-side)_
**File:** `Application/Services/RecipeBookAppService.cs`  
**Implements:** `IRecipeBookService`  
**Dependencies:** `HttpClient`, `IApiSettings`

Calls `api/recipebooks` over HTTP. Like `RecipeAppService` it builds each URL from `IApiSettings.GetBaseAddressAsync()` and sends the Dev Tunnels skip header. A 400 response on create or update is thrown as an `InvalidOperationException` carrying the API's message so the editor can show it. `GetByIdAsync` returns null on 404.


---

## ISyncService and sync models
**Files:** `Application/Sync/ISyncService.cs`, `Application/Sync/SyncModels.cs`  
**Namespace:** `RecipeRecorder.Application.Sync`

The contract the Sync page uses. Only the MAUI host registers an implementation (`RecipeRecorder.Local.SyncService`). Pages ask for it with `IServiceProvider.GetService(typeof(ISyncService))` so shared pages work in the web app, where it is null. Full behavior is in [phone-database-and-sync.md](./phone-database-and-sync.md).

| Method | Description |
|---|---|
| `GetOverviewAsync()` | Phone and server rows with a `SyncStatus`. Never throws; a server failure is in `SyncOverview.ServerError` |
| `DownloadRecipesAsync` / `UploadRecipesAsync` | Copy recipes by server id / phone id. Items needing a decision come back as `RecipeConflict`s |
| `DownloadBooksAsync` / `UploadBooksAsync` | Same for books, including the recipes they depend on |
| `DeleteServerRecipeAsync` / `DeleteServerBookAsync` | Delete on the server only |
| `ResolveRecipeConflictAsync` / `ResolveBookConflictAsync` | Apply a `ConflictResolution` (UseLocal, UseServer, Merge, RenameLocal, RenameServer, Skip) |
| `GetRecipeIdentityAsync(localId)` | Linked server id and whether the recipe was created on the phone |

`LocalIds.Start` (1,000,000,000) is the first id used for items created on the phone. `SyncResult` carries counts, messages, errors and conflicts. Download and upload methods report failures (including an unreachable server) in `SyncResult.Errors` instead of throwing.

### RecipeAPIService.UpdateAsync change
Ingredient lines now go through `IIngredientRepo.GetOrCreateAsync` instead of creating a new `Ingredient` per line, so updating a recipe that uses an existing ingredient no longer collides with the unique normalized-name index.

### Local implementations (MAUI)
`RecipeRecorder.Local` provides `LocalRecipeService : IRecipeService` and `LocalRecipeBookService : IRecipeBookService`. They run `RecipeAPIService` and `RecipeBookAPIService` on the phone database, each call in its own DI scope. `LocalRecipeService.ImportFromUrlAsync` uses `IRecipeImportService` on the phone. Deleting a phone recipe or book also removes its sync link.


---

## Photo import contracts and parser
**Files:** `Application/Interfaces/IPhotoTextRecognizer.cs`, `Application/Services/RecipeTextParser.cs`

- `IPhotoTextRecognizer.RecognizeAsync(byte[] image, string? contentType, CancellationToken)` returns a `PhotoTextResult` (text or error) and never throws. Implemented per host: ML Kit (Android), Windows OCR (Windows), Tesseract.js in the browser (web).
- `IPhotoCapture` (MAUI only): `IsCameraAvailable`, `TakePhotoAsync()`, `PickPhotosAsync()`.
- `RecipeTextParser.Parse(name, text)` and `GuessTitle(text)` turn plain text into a `RecipeDto`. Used by `RecipeImport.razor`.
- `RecipeImportService.ParseIngredientLine` is now `public static`.

See [photo-import.md](./photo-import.md).

`StepIngredientMarker.Mark(text, ingredientNames)` adds `#` to ingredient mentions in step text. `OcrLayout.ToText(lines)` turns OCR lines with heights into text with `# ` and `## ` hints. `RecipeTextParser` reads those hints and marks ingredients in the steps it produces.

`OcrCleanup.Fix(text)` repairs certain OCR slips (hyphenated line breaks, ligatures, `l`/`O` for digits). `RecipeWordChecker.Check(text, extraWords)` suggests corrections (`WordSuggestion`: word, replacement, reason) for cut-short or misread words, using `CookingVocabulary` and the user's ingredient names. `RecipeWordChecker.Apply` replaces a word everywhere in a text. See [photo-import.md](./photo-import.md).

`RecipeScore` (`Application/Services/RecipeScore.cs`) calculates the recipe score, the kitchen score, tiers and levels shown on the Home page and recipe view. See [recipe-score.md](./recipe-score.md).

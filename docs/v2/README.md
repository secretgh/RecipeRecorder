# RecipeRecorder v2 — Architecture Overview

## Pattern
v2 adopts **Clean Architecture** with clear separation between Domain, Application, Infrastructure, and presentation layers. A dedicated REST API (`RecipeRecorder.API`) sits between the data store and the clients. Two client frontends exist: `RecipeRecorder.Web` (Blazor WASM) and `RecipeRecorder.Maui` (.NET MAUI Blazor Hybrid). Both share all pages and components via `RecipeRecorder.SharedComponents`.

## Project Structure

| Project | Layer | Role |
|---|---|---|
| `v2/RecipeRecorder.Domain` | Domain | Entities with encapsulated business rules, repository interfaces |
| `v2/RecipeRecorder.Application` | Application | Use-case services, application-level interfaces |
| `v2/RecipeRecorder.Infrastructure` | Infrastructure | EF Core DbContext, repository implementations |
| `v2/RecipeRecorder.API` | Presentation (API) | REST API — thin controllers that delegate to Application services |
| `v2/RecipeRecorder.Shared` | Shared (cross-cutting) | DTOs and wizard data classes shared between API and clients |
| `v2/RecipeRecorder.Web` | Presentation (Web) | Blazor WASM browser client — hosts SharedComponents pages |
| `v2/RecipeRecorder.Maui` | Presentation (Mobile/Desktop) | .NET MAUI Blazor Hybrid client — hosts SharedComponents pages |
| `v2/RecipeRecorder.Local` | Phone data (MAUI only) | SQLite phone database, local `IRecipeService`/`IRecipeBookService`, sync engine. See [Phone Database and Sync](./phone-database-and-sync.md) |
| `RecipeRecorder.SharedComponents` | Shared UI | All pages, wizard components, `ThemeService` — referenced by both clients |
| `v2/RecipeRecorder.Application.Tests` | Tests | Unit tests for Application services |
| `v2/RecipeRecorder.Local.Tests` | Tests | Sync engine tests against two SQLite databases |

## Dependency Flow

```
RecipeRecorder.Web / RecipeRecorder.Maui
  │  both render pages from RecipeRecorder.SharedComponents
  └─ RecipeAppService  ──HTTP──►  RecipeRecorder.API
                                        └─ RecipesController
                                              └─ IRecipeService (Application)
                                                    └─ RecipeAPIService
                                                          ├─ IRecipeRepo  →  RecipeRepo
                                                          └─ IIngredientRepo  →  IngredientRepo
                                                                                    └─ RecipeDbContext
                                                                                          └─ SQL Server
                                    ◄──── RecipeRecorder.Shared (DTOs) ────►
```

### MAUI data flow

The MAUI app does not call the API for normal use. `IRecipeService` and `IRecipeBookService` resolve to `LocalRecipeService` and `LocalRecipeBookService`, which run `RecipeAPIService` and `RecipeBookAPIService` against a SQLite database on the phone. The API is only used by the Sync page. Details: [phone-database-and-sync.md](./phone-database-and-sync.md).

```
RecipeRecorder.Maui
  ├─ pages ──► LocalRecipeService ──► RecipeAPIService ──► repos ──► SQLite (phone)
  └─ Sync page ──► SyncService ──► phone database  <──compare/copy──►  RecipeAppService ──HTTP──► API
```

## Shared UI Model

Both `RecipeRecorder.Web` and `RecipeRecorder.Maui` render the same pages by referencing `RecipeRecorder.SharedComponents` as a Razor class library. The router in each host project adds the SharedComponents assembly as an additional routable assembly.

**Web (`App.razor`):**
```razor
<Router AppAssembly="@typeof(App).Assembly"
        AdditionalAssemblies="@(new[] { typeof(RecipeRecorder.SharedComponents.Pages.Home).Assembly })">
```

**MAUI (`Routes.razor`):**
```razor
<Router AppAssembly="@typeof(MauiProgram).Assembly"
        AdditionalAssemblies="@(new[] { typeof(RecipeRecorder.SharedComponents.Pages.Home).Assembly })">
```

Both hosts use the same `MainLayout.razor` pattern: `TabNav` navigation bar + `@Body`.

## Theme System

`ThemeService` (`SharedComponents/Services/ThemeService.cs`) is a scoped service registered in both host projects. It:
- Reads/writes the preference (`"light"` or `"dark"`) from `localStorage` via `IJSRuntime`.
- Applies `data-bs-theme="dark|light"` to `<html>` — Bootstrap 5.3 handles the rest natively.
- Exposes an `OnChanged` event so layouts re-render when the theme changes.
- Is initialised from `MainLayout.OnAfterRenderAsync(firstRender: true)` in both hosts.

The user controls the theme from the Config page (`/config`).

## Implemented Pages

| Page | Route | Description |
|---|---|---|
| Home | `/` | Dashboard: kitchen score and level, recipe/ingredient/tag stats, recent recipes with scores, quick actions, top tags. See [Recipe Score](./recipe-score.md) |
| RecipeList | `/recipes` | Recipe list with name and tag filters, Import and Create buttons |
| RecipeView | `/recipes/{id}` | Recipe detail — ingredients, steps, inline ingredient badges, delete |
| RecipeCreate | `/recipes/create` | Two-step creation wizard |
| RecipeEdit | `/recipes/{id}/edit` | Edit page — pre-fills wizard step 2, delete button |
| RecipeImport | `/recipes/import` | Add a recipe from a web link (Schema.org JSON-LD), a photo (OCR) or pasted text, chosen on three tabs. `?mode=url`, `?mode=photo` or `?mode=text` opens one tab |
| IngredientRegistry | `/ingredients` | Ingredient list with search, sort, multi-select, merge/consolidate |
| Recipe Books | `/books` | User-made books: recipes picked by hand and/or by live tag rules, cover color, blacklist. See [Recipe Books](./recipe-books.md) |
| BookCreate | `/books/create` | Create a book (`?tag=x` pre-fills a tag rule) |
| BookDetail | `/books/{id}` | Book contents: add and remove recipes, edit, delete |
| BookEdit | `/books/{id}/edit` | Edit book details, tag rules, manual picks, blacklist |
| Collections (legacy) | `/collections` | Redirects to `/books` |
| Config | `/config` | API URL (read, save, reset, test), theme toggle |
| Sync (MAUI only) | `/sync` | Upload, download and delete-on-server for recipes and books, conflict resolution. See [Phone Database and Sync](./phone-database-and-sync.md) |

## Key Architecture Files

| File | Layer | Description |
|---|---|---|
| `Domain/Entities/Recipe.cs` | Domain | Root aggregate entity with encapsulated mutation methods |
| `Domain/Entities/RecipeIngredient.cs` | Domain | Join entity with validation on quantity |
| `Domain/Entities/Ingredient.cs` | Domain | Ingredient with normalized name for uniqueness |
| `Domain/Entities/RecipeStep.cs` | Domain | Instruction step entity |
| `Domain/Entities/RecipeTag.cs` | Domain | Tag entity |
| `Domain/Interfaces/IRecipeRepo.cs` | Domain | Repository contract for recipes |
| `Domain/Interfaces/IIngredientRepo.cs` | Domain | Repository contract for ingredients (with search + upsert) |
| `Application/Interfaces/IRecipeService.cs` | Application | Application service contract |
| `Application/Services/RecipeAPIService.cs` | Application | Server-side service — orchestrates repos, maps domain → DTOs |
| `Application/Services/RecipeAppService.cs` | Application | Client-side service — HTTP calls to the API |
| `Infrastructure/RecipeDBContext.cs` | Infrastructure | EF Core DbContext with full relationship configuration |
| `Infrastructure/Repos/RecipeRepo.cs` | Infrastructure | EF Core implementation of `IRecipeRepo` |
| `Infrastructure/Repos/IngredientRepo.cs` | Infrastructure | EF Core implementation of `IIngredientRepo` |
| `API/Controllers/RecipesController.cs` | API | Thin REST controller — delegates everything to `IRecipeService` |
| `API/Program.cs` | API | DI registration, middleware, CORS |
| `Shared/DTOs/RecipeDto.cs` | Shared | DTO used for all recipe API traffic |
| `Shared/DTOs/RecipeIngredientDto.cs` | Shared | DTO for recipe ingredient lines |
| `Shared/Classes/RecipeWizardData.cs` | Shared | Wizard state wrapper around `RecipeDto` |
| `Shared/DTOs/ConsolidateIngredientsRequest.cs` | Shared | Request body DTO for ingredient consolidation |
| `SharedComponents/Services/ThemeService.cs` | Shared UI | Light/dark theme — localStorage persistence, Bootstrap 5.3 `data-bs-theme` |
| `Application/Interfaces/IApiSettings.cs` | Application | Storage contract for the API base URL |
| `Application/ApiUrl.cs` | Application | Validates and normalizes user-entered API URLs |
| `SharedComponents/Services/LocalStorageApiSettings.cs` | Shared UI | `IApiSettings` for the web host (localStorage) |
| `Maui/PreferencesApiSettings.cs` | MAUI | `IApiSettings` for the MAUI host (Preferences) |
| `scripts/start-devtunnel.ps1` | Tooling | Creates and hosts a persistent Dev Tunnel for the API |
| `SharedComponents/Pages/Home.razor` | UI | Dashboard |
| `SharedComponents/Pages/Recipes/RecipeList.razor` | UI | Recipe list with filters |
| `SharedComponents/Pages/Recipes/RecipeView.razor` | UI | Recipe detail with delete |
| `SharedComponents/Pages/Recipes/RecipeEdit.razor` | UI | Edit page with delete |
| `SharedComponents/Pages/Recipes/RecipeCreate.razor` | UI | Creation wizard wrapper |
| `SharedComponents/Pages/Ingredients/IngredientRegistry.razor` | UI | Ingredient management |
| `SharedComponents/Pages/Books/BookList.razor` | UI | Recipe book list, tag shortcuts |
| `SharedComponents/Pages/Books/BookDetail.razor` | UI | One book: recipes, add/remove, delete |
| `SharedComponents/Pages/Books/BookCreate.razor` / `BookEdit.razor` | UI | Create and edit pages around `BookEditor` |
| `SharedComponents/Components/Books/BookEditor.razor` | UI | Shared book form: details, cover color, tag rules, recipe picker |
| `SharedComponents/Components/Books/BookCover.cs` | UI | Cover color presets, readable text color, client-side tag match preview |
| `SharedComponents/Pages/Collections/CollectionRedirect.razor` | UI | Redirects old `/collections` links to `/books` |
| `Domain/Entities/RecipeBook.cs` | Domain | Book aggregate: tag rules, manual picks, blacklist, membership resolution |
| `Domain/Entities/RecipeBookTag.cs` / `RecipeBookRecipe.cs` | Domain | Book tag rule and per-recipe pick/blacklist entry |
| `Domain/Interfaces/IRecipeBookRepo.cs` | Domain | Repository contract for books |
| `Application/Interfaces/IRecipeBookService.cs` | Application | Recipe book service contract |
| `Application/Services/RecipeBookAPIService.cs` | Application | Server-side book service |
| `Application/Services/RecipeBookAppService.cs` | Application | Client-side book service (HTTP) |
| `Infrastructure/Repos/RecipeBookRepo.cs` | Infrastructure | EF Core implementation of `IRecipeBookRepo` |
| `API/Controllers/RecipeBooksController.cs` | API | `api/recipebooks` endpoints |
| `Shared/DTOs/RecipeBookDto.cs` | Shared | Book DTO for API traffic |
| `Local/LocalDbContext.cs` | Phone data | `RecipeDbContext` plus `SyncLinks` |
| `Local/LocalDatabase.cs` | Phone data | Creates the SQLite file, starts phone-created ids at 1,000,000,000 |
| `Local/LocalRecipeService.cs` | Phone data | Local `IRecipeService` and `IRecipeBookService` (a fresh scope per call) |
| `Local/SyncService.cs`, `SyncSession.cs` | Phone data | Sync engine: download, upload, conflicts, links |
| `Local/ContentHasher.cs` | Phone data | Content fingerprints used to detect changes |
| `Application/Sync/ISyncService.cs`, `SyncModels.cs` | Application | Sync contract, statuses, conflicts, `LocalIds` |
| `SharedComponents/Pages/Sync/SyncPage.razor` | UI | Sync page (MAUI) |
| `SharedComponents/Components/Sync/*ConflictResolver.razor` | UI | Side-by-side conflict resolution |
| `SharedComponents/Pages/Config/Config.razor` | UI | App configuration — API URL, theme |
| `SharedComponents/Pages/Recipes/RecipeImport.razor` | UI | Web link, photo and pasted-text import on tabs, with Schema.org parsing |
| `SharedComponents/Components/NewRecipeMenu.razor` | UI | "Add Recipe" split button used on Home and Recipes: write a recipe, import from a web link, take or choose a photo (when OCR is available), paste text |
| `API/Controllers/ImportController.cs` | API | POST /api/import/url — delegates to IRecipeImportService |
| `Application/Interfaces/IRecipeImportService.cs` | Application | Import service contract |
| `Application/Services/RecipeImportService.cs` | Application | Schema.org JSON-LD scraper + ingredient line parser |
| `Application/Services/RecipeTextParser.cs` | Application | Splits pasted or photo text into title, ingredients and steps |
| `Application/Services/RecipeTextParser.Formats.cs` | Application | Recipe layouts: bylines, running or two-column ingredient lists, quantity-last lines, ingredients inside steps, paragraph and bulleted steps |
| `Application/Services/StepIngredientMarker.cs` | Application | Marks ingredient mentions in step text with `#` |
| `Application/Services/OcrLayout.cs` | Application | Turns OCR line heights into `# ` title and `## ` heading hints |
| `Application/Services/OcrCleanup.cs` | Application | Fixes certain OCR slips before review |
| `Application/Services/RecipeScore.cs` | Application | Recipe score, kitchen score, tiers and levels |
| `Application/Services/RecipeWordChecker.cs` | Application | Suggests fixes for cut-short or misread words |
| `Application/Services/CookingVocabulary.cs` | Application | Built-in recipe word list used by the checker |
| `Shared/Classes/StepMarkup.cs` | Shared | Reads `#ingredient` and `@time` markers from step text |
| `SharedComponents/wwwroot/pasteFormat.js` | Shared UI | Keeps fonts (large and bold text) when text is pasted into the import box |
| `SharedComponents/Components/RecipeCreationWizard/SectionEditor/StepsSectionEditor.razor` | UI | Step editor: delete steps, mark ingredients |
| `Application/Interfaces/IPhotoTextRecognizer.cs` | Application | OCR contract (`IPhotoTextRecognizer`) and camera contract (`IPhotoCapture`, MAUI only) |
| `SharedComponents/Services/WebPhotoTextRecognizer.cs` | Shared UI | Browser OCR through Tesseract.js (`Web/wwwroot/js/recipeOcr.js`) |
| `Maui/MauiPhotoCapture.cs` | MAUI | Camera and gallery through `MediaPicker` |
| `Maui/Platforms/Android/AndroidPhotoTextRecognizer.cs` | MAUI | Google ML Kit OCR (on device, free) |
| `Maui/Platforms/Windows/WindowsPhotoTextRecognizer.cs` | MAUI | Windows built-in OCR |
| `Shared/DTOs/ImportedRecipeResult.cs` | Shared | Import result DTO — parsed recipe, warnings, fallback text |

## Detailed Documentation

- [Domain — Entities & Interfaces](./domain.md)
- [Application — Services & Interfaces](./application.md)
- [Infrastructure — DbContext & Repositories](./infrastructure.md)
- [API — Controller & Program.cs](./api.md)
- [Shared — DTOs & WizardData](./shared.md)
- [Import — URL import & Schema.org parsing](./import.md)
- [Recipe Books - rules, pages, API, database migration](./recipe-books.md)
- [Phone Database and Sync - MAUI offline database, id ranges, upload/download, conflicts](./phone-database-and-sync.md)
- [Photo Import - read a recipe from a photo (camera, gallery, OCR)](./photo-import.md)
- [Recipe Formats - the recipe layouts the text parser recognises (header, ingredients, steps)](./recipe-formats.md)
- [Recipe Score - recipe score, kitchen score and levels on the Home page](./recipe-score.md)
- [Dev Tunnels — reaching the API from a phone, and the API URL setting](./dev-tunnels.md)

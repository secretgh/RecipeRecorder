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
| `RecipeRecorder.SharedComponents` | Shared UI | All pages, wizard components, `ThemeService` — referenced by both clients |
| `v2/RecipeRecorder.Application.Tests` | Tests | Unit tests for Application services |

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
| Home | `/` | Dashboard — recipe/ingredient/tag stats, recent recipes, quick actions, top tags |
| RecipeList | `/recipes` | Recipe list with name and tag filters, Import and Create buttons |
| RecipeView | `/recipes/{id}` | Recipe detail — ingredients, steps, inline ingredient badges, delete |
| RecipeCreate | `/recipes/create` | Two-step creation wizard |
| RecipeEdit | `/recipes/{id}/edit` | Edit page — pre-fills wizard step 2, delete button |
| RecipeImport | `/recipes/import` | Import from URL (Schema.org JSON-LD) with manual paste fallback |
| IngredientRegistry | `/ingredients` | Ingredient list with search, sort, multi-select, merge/consolidate |
| Collections | `/collections` | Recipes grouped by tag — filterable cards, per-collection modal |
| Config | `/config` | API URL (read, save, reset, test), theme toggle |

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
| `SharedComponents/Pages/Collections/CollectionList.razor` | UI | Tag-based recipe groupings |
| `SharedComponents/Pages/Config/Config.razor` | UI | App configuration — API URL, theme |
| `SharedComponents/Pages/Recipes/RecipeImport.razor` | UI | URL import with Schema.org parsing and paste fallback |
| `API/Controllers/ImportController.cs` | API | POST /api/import/url — delegates to IRecipeImportService |
| `Application/Interfaces/IRecipeImportService.cs` | Application | Import service contract |
| `Application/Services/RecipeImportService.cs` | Application | Schema.org JSON-LD scraper + ingredient line parser |
| `Shared/DTOs/ImportedRecipeResult.cs` | Shared | Import result DTO — parsed recipe, warnings, fallback text |

## Detailed Documentation

- [Domain — Entities & Interfaces](./domain.md)
- [Application — Services & Interfaces](./application.md)
- [Infrastructure — DbContext & Repositories](./infrastructure.md)
- [API — Controller & Program.cs](./api.md)
- [Shared — DTOs & WizardData](./shared.md)
- [Import — URL import & Schema.org parsing](./import.md)
- [Dev Tunnels — reaching the API from a phone, and the API URL setting](./dev-tunnels.md)

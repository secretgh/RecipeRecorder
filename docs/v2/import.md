# v2 — Recipe Import

**Route:** `POST /api/import/url`  
**UI:** `SharedComponents/Pages/Recipes/RecipeImport.razor` (`/recipes/import`)

---

## Overview

The import feature lets a user paste a recipe website URL and have the app automatically extract the recipe into an editable `RecipeDto`. It uses a hybrid approach:

1. **Primary path** — the API fetches the page server-side and parses Schema.org `Recipe` structured data (JSON-LD). This works on ~80% of major recipe sites.
2. **Fallback path** — when no structured data is found, the page's visible text is extracted and returned to the client, pre-filling a manual paste editor.

The fetch happens server-side to avoid CORS restrictions in the browser.

---

## Architecture

```
RecipeImport.razor
  └─ IRecipeService.ImportFromUrlAsync(url)
       └─ RecipeAppService → POST api/import/url
                                  └─ ImportController
                                        └─ IRecipeImportService.ImportFromUrlAsync(url)
                                              └─ RecipeImportService
                                                    ├─ HttpClient.GetAsync(url)
                                                    ├─ ExtractJsonLdBlocks()   → regex scrape
                                                    ├─ TryParseSchemaOrgRecipe() → System.Text.Json
                                                    └─ ExtractVisibleText()    → fallback
```

---

## Server-side: `RecipeImportService`

**File:** `Application/Services/RecipeImportService.cs`  
**Interface:** `IRecipeImportService`  
**Registered:** `API/Program.cs` via `AddHttpClient<IRecipeImportService, RecipeImportService>` with a 15-second timeout and a browser-like `User-Agent` header.

### Flow

1. **Fetch** — `HttpClient.GetAsync(url)`. Returns a `FetchError` on network failure or non-2xx response.
2. **Extract JSON-LD** — regex matches all `<script type="application/ld+json">` blocks in the HTML. Multiple blocks are tried in order.
3. **Find Recipe type** — each block is parsed with `System.Text.Json`. Looks for `@type: "Recipe"` at the root or inside a `@graph` array.
4. **Map to DTO** — `MapSchemaOrgToDto()` reads:
   - `name` / `headline` → `RecipeName`
   - `description` → `RecipeDesc` (HTML stripped)
   - `keywords` + `recipeCategory` → `Tags`
   - `recipeIngredient[]` → parsed with `ParseIngredientLine()` → `Ingredients`
   - `recipeInstructions` (string, string[], HowToStep[], HowToSection) → `Steps`
5. **Partial flag** — `IsPartial = true` when warnings were generated (e.g. unparseable ingredient quantities).
6. **Fallback** — when no Recipe JSON-LD is found: strips script/style tags, removes all HTML tags, decodes HTML entities, truncates at 8 000 characters, returns in `FallbackText`.

### Ingredient line parsing

`ParseIngredientLine(string raw)` handles:
- Unicode fraction characters (½ ⅓ ¾ etc.) normalised to ASCII fractions
- Fractional quantities (`1/2`, `3/4`, mixed numbers like `1 1/2`)
- A fixed dictionary of ~40 common unit strings
- Pattern: `{quantity} {unit?} {name + modifier}`

Lines that don't match return null, triggering a warning and a default quantity of 1.

---

## API: `ImportController`

**File:** `API/Controllers/ImportController.cs`  
**Route:** `POST /api/import/url`  
**Request body:** `{ "url": "https://..." }`  
**Response:** `ImportedRecipeResult`

Validates that the URL is an absolute http/https URI before delegating to `IRecipeImportService`. Always returns `200 OK` with the result object — the client checks `FetchError` for failures.

---

## Shared DTO: `ImportedRecipeResult`

**File:** `Shared/DTOs/ImportedRecipeResult.cs`

| Member | Type | Description |
|---|---|---|
| `Recipe` | `RecipeDto?` | Parsed recipe — present on successful Schema.org parse |
| `IsPartial` | `bool` | True when the recipe was parsed but some fields are incomplete |
| `FallbackText` | `string?` | Raw page text — present when no structured data was found |
| `ParseWarnings` | `List<string>` | Human-readable notes about parsing issues |
| `SourceUrl` | `string` | The original URL |
| `FetchError` | `string?` | Network/HTTP error message; null on success |
| `Success` | `bool` (computed) | True when no fetch error and at least one of Recipe/FallbackText is set |

---

## Client-side: `RecipeImport.razor`

**Route:** `/recipes/import`  
**Reachable from:** RecipeList header button, Home page Quick Actions

The page is a three-state machine:

| State | Trigger | UI |
|---|---|---|
| `UrlEntry` | Initial / Reset | URL input + Import button; "paste manually" link |
| `Preview` | Successful Schema.org parse (full or partial) | Source URL banner, parse warnings, editable recipe name, `RecipeWizardStep2` editor, Save button |
| `PasteFallback` | No structured data found, or user clicks "paste manually" | Warning banner, recipe name input, pre-filled textarea, Parse & Edit button |

The **Parse & Edit** button in the fallback state runs a simple heuristic over the pasted text (lines starting with a digit → ingredients, everything else → steps) and transitions to the Preview state with a `RecipeWizardData` built from the result.

The **Save** button calls `SyncToRecipe()` then `service.CreateAsync(wizardData.Recipe)` and navigates to `/recipes` on success — the same save pattern used by `RecipeCreate`.

---

## Limitations

- Sites that block server-side fetching (Cloudflare, login-gated pages) will return a `FetchError`.
- Sites without Schema.org markup (some blogs, PDFs, behind-subscription sites) fall back to text extraction.
- The ingredient parser handles common patterns but will not perfectly parse every format — partial results are always editable before saving.
- Schema.org `recipeYield`, `cookTime`, `prepTime`, and `nutrition` are intentionally ignored — the domain model has no corresponding fields.


---

## Photo import

The paste screen (reached from "paste recipe text manually" or "read a recipe photo") can fill its text box from photos of a recipe, using a free OCR engine on the device. "Parse & Edit" now uses `RecipeTextParser`, which detects `Ingredients` and `Directions` headings, numbered steps and quantity lines, instead of treating every line that starts with a digit as an ingredient. The same parser is used for pasted text and for the fallback text of a URL import. Full details: [photo-import.md](./photo-import.md).

The parser also reads fonts: pasting from a web page or document keeps large text as `# Title` and bold lines as `## Heading` (see the paste script `pasteFormat.js`), and it marks every ingredient mentioned in the steps with `#`. Details in [photo-import.md](./photo-import.md).

# v2 - Recipe Books

**Replaces:** the old tag-based "Collections" pages (one automatic collection per tag).  
**Related code:**
`Domain/Entities/RecipeBook.cs`, `RecipeBookTag.cs`, `RecipeBookRecipe.cs`, `Domain/Interfaces/IRecipeBookRepo.cs`,
`Infrastructure/Repos/RecipeBookRepo.cs`, `Application/Services/RecipeBookAPIService.cs`, `RecipeBookAppService.cs`,
`API/Controllers/RecipeBooksController.cs`, `Shared/DTOs/RecipeBookDto.cs`,
`SharedComponents/Pages/Books/*`, `SharedComponents/Components/Books/*`

A recipe book is a group of recipes that the user creates on purpose. In the web app books live on the server. In the MAUI app they live in the phone database and are copied to or from the server on the Sync page (the book brings its recipes; see [phone-database-and-sync.md](./phone-database-and-sync.md)). Books work the same in the Blazor web app and the MAUI app because both render the pages in `RecipeRecorder.SharedComponents`.

---

## What a book contains

| Field | Meaning |
|---|---|
| Name | Required, up to 100 characters. |
| Description | Optional, up to 1000 characters. |
| Cover color | `#RRGGBB`. Defaults to `#6c757d`. Shown as the book's header on the list and detail pages. Text color (white or dark) is chosen from the color's brightness by `BookCover.TextColor`. |
| Tags | Zero or more tag rules. |
| Require all tags | `false` (default): a recipe needs **any** one of the tags. `true`: a recipe needs **all** of them. Tag comparison ignores case. |
| Live tag rules | `true` (default): tag rules stay active. `false`: tags are applied once at save time (see below). |
| Manual picks | Recipes added by hand. |
| Blacklist | Recipes that never appear in the book, even when a tag rule matches. |

### Membership

```
members = (manual picks  +  recipes matching the tags, only when live tag rules are on)
          minus the blacklist
```

- A book with no tags and live rules on matches nothing from tags. With "all" mode and no tags it also matches nothing.
- The blacklist always wins. A recipe has at most one entry per book, so it is either a manual pick or blacklisted, never both.
- Deleting a recipe removes it from every book (database cascade). Deleting a book never deletes recipes.

### Live and non-live tag rules

| Setting | Behavior |
|---|---|
| Live (default) | Tags are stored on the book. A recipe created or tagged later joins the book automatically. A recipe that loses the tag leaves the book. |
| Not live (backup option) | On **save**, every recipe that matches the tags at that moment is copied into the manual picks, then the tag list is cleared and not stored. Recipes tagged later do not join. Recipes already blacklisted are not copied. |

Turning "live" off on an existing book freezes its current matches the same way. To add more recipes by tag later, enter tags again and save with live off.

### Removing a recipe from a book

`Remove` behaves differently depending on why the recipe is in the book:

| Why the recipe is in the book | What Remove does |
|---|---|
| Manual pick only | Deletes the manual pick. |
| Matched by a live tag rule (with or without a manual pick) | Adds it to the blacklist, because deleting a manual pick would leave it in the book. |

A blacklisted recipe is restored from the book's **Edit** page (**Restore** button). Adding the recipe again with **Add** also lifts the blacklist entry.

---

## Pages

Both hosts show a **Books** tab (icon `bi-book`) in place of the old Collections tab.

| Page | Route | Description |
|---|---|---|
| `BookList` | `/books` | One card per book with its cover color, description, recipe count and tags. Filter by name or tag. "Start a book from a tag" buttons (the 8 most-used tags) open the create page with that tag filled in. |
| `BookCreate` | `/books/create` | Create form. Optional query `?tag=dessert` pre-fills the name and a tag rule. |
| `BookDetail` | `/books/{id}` | Cover header, tag rule summary, recipe cards. **Add recipes** opens a searchable picker. Each card has **Remove** (with a confirmation). **Edit** and **Delete** are in the header. |
| `BookEdit` | `/books/{id}/edit` | Same form as create, filled with the saved book. |
| `CollectionRedirect` | `/collections`, `/collections/...` | Redirects to `/books` so old links keep working. |

### `BookEditor` component
**File:** `SharedComponents/Components/Books/BookEditor.razor`

The form used by create and edit. The parent page owns saving; the editor edits a `RecipeBookDto` in place.

- **Details:** name, description, preset color swatches plus a custom color input, and a live cover preview.
- **Tag rules:** tag input with suggestions from existing recipe tags, chips, an Any/All switch (shown when there are two or more tags), the live toggle and a count of recipes the tags match right now. That count is a client-side preview (`BookCover.MatchesTags`); the server decides real membership.
- **Recipes:** a searchable list of all recipes. Each row shows a badge (Added, By tag or Added on save, Blacklisted) and one action: **Add**, **Remove**, **Blacklist** or **Restore**.

### Home page
- The quick link now reads "Recipe books" and goes to `/books`.
- Top-tag buttons now open `/recipes?tag={tag}`, which opens the recipe list with its tag filter applied (`RecipeList` reads the `tag` query parameter).

---

## API

Controller: `API/Controllers/RecipeBooksController.cs`, route `api/recipebooks`. It only delegates to `IRecipeBookService`. Validation errors from the domain (`ArgumentException`) become `400 Bad Request` with the message as the body.

| Verb and route | Body | Result |
|---|---|---|
| `GET api/recipebooks` | | All books ordered by name, each with resolved `RecipeIds`. |
| `GET api/recipebooks/{id}` | | One book, or 404. |
| `POST api/recipebooks` | `RecipeBookDto` | 201 with the created book, or 400. |
| `PUT api/recipebooks/{id}` | `RecipeBookDto` | 204, 404, or 400. Replaces details, tags, tag settings, manual picks and blacklist. |
| `DELETE api/recipebooks/{id}` | | 204 or 404. Recipes are kept. |
| `POST api/recipebooks/{id}/recipes/{recipeId}` | | 204. Adds a manual pick and lifts a blacklist entry. 404 if the book or recipe is missing. |
| `DELETE api/recipebooks/{id}/recipes/{recipeId}` | | 204. Removes the recipe as described above. 404 if the book or recipe is missing. |

`RecipeBookDto` is described in [shared.md](./shared.md). The server fills `RecipeIds`; the client ignores it on create and update.

---

## Database

Three new tables, created by the EF Core migration `RecipeBooks`
(`Infrastructure/Migrations/<timestamp>_RecipeBooks.cs`). Existing tables are not changed.

| Table | Columns | Notes |
|---|---|---|
| `RecipeBooks` | `Id`, `Name` (100), `Description` (1000, null), `CoverColor` (7), `UseLiveTagRules`, `RequireAllTags` | One row per book. |
| `RecipeBookTags` | `Id`, `RecipeBookId`, `Tag` (100) | Unique on (`RecipeBookId`, `Tag`). Cascade delete with the book. |
| `RecipeBookRecipes` | `Id`, `RecipeBookId`, `RecipeId`, `IsExcluded` | Unique on (`RecipeBookId`, `RecipeId`). `IsExcluded = 0` is a manual pick, `1` is a blacklist entry. Cascade delete with the book and with the recipe. |

### Applying the migration

The API does not migrate the database on start-up. Apply it yourself, once, after pulling this change.

1. Start SQL Server: run `v2/RecipeRecorder.API/Properties/start-sql-container.bat` (it starts the `dbest` Docker container, or creates it on first run). The `https` launch profile also runs this as a pre-launch task.
2. From the `v2` folder, restore the local tool and update the database:

```powershell
cd v2
dotnet tool restore
dotnet ef database update --project RecipeRecorder.Infrastructure --startup-project RecipeRecorder.API
```

`dotnet tool restore` installs the `dotnet-ef` version pinned in `v2/.config/dotnet-tools.json`. The command reads the `"local"` connection string from `API/appsettings.json` (`localhost,1433`, database `DEV-01`, user `sa`), so the container must be running. It applies only the migrations that are not yet recorded in the `__EFMigrationsHistory` table.

**Alternative, SQL script:** `scripts/sql/2026-recipe-books.sql` is an idempotent script (it checks `__EFMigrationsHistory` first and can be run twice safely). Run it against the database with SSMS, Azure Data Studio, or `sqlcmd`. Use this if you prefer not to run `dotnet ef`.

**Visual Studio:** in Package Manager Console, set Default project to `RecipeRecorder.Infrastructure` and Startup project to `RecipeRecorder.API`, then run `Update-Database`.

**Undo:** `dotnet ef database update 20250826230733_IngredientsEdit ...` (same project flags) rolls the database back to the migration before this one, which drops the three new tables and their data.

**New migrations in future:** `dotnet ef migrations add <Name> --project RecipeRecorder.Infrastructure --startup-project RecipeRecorder.API` from `v2`.

### Docker notes

- The `dbest` container only hosts SQL Server. It never runs the migration, so step 2 above is always needed after a new migration.
- Run `dotnet ef` on the host, not inside the API container. `API/Dockerfile` builds only the API image and does not include `dotnet-ef`.
- If you recreate the container (`docker rm dbest`, then the `.bat` again) the database is empty, and `dotnet ef database update` rebuilds every table from the first migration.
- Container data is not stored in a volume by `start-sql-container.bat`, so removing the container also removes the data.

---

## Tests

`v2/RecipeRecorder.Application.Tests/RecipeBookTests.cs` covers the rules in this document: any and all mode, case-insensitive matching, live and non-live tags, blacklist precedence, remove behavior, validation of name and color, and the service methods. The migration and the book service were also run against a throwaway SQL Server database (create, remove, blacklist, freeze, update with a repeated tag, cascade on recipe and book delete).

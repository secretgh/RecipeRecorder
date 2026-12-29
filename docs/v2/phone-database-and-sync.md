# v2 - Phone Database and Sync

**Applies to:** the MAUI app only. The Blazor web app is unchanged and talks to the API directly.  
**Related code:**
`RecipeRecorder.Local/*` (phone database, sync engine), `Application/Sync/*` (sync contract and models),
`Maui/MauiProgram.cs`, `SharedComponents/Pages/Sync/SyncPage.razor`, `SharedComponents/Components/Sync/*`,
`SharedComponents/Pages/Recipes/RecipeView.razor`, `SharedComponents/Pages/Config/Config.razor`

---

## What changed

The MAUI app no longer needs the API to work. It keeps its recipes, ingredients and recipe books in a SQLite database on the phone (the "phone database", also called the mdb). The API server is optional. You open the **Sync** tab when you want to copy items to or from it, and you only need a Dev Tunnel (or other route to the API) while you do that.

| Host | `IRecipeService` / `IRecipeBookService` talk to | Main source of truth |
|---|---|---|
| Blazor web (`RecipeRecorder.Web`) | The API over HTTP (`RecipeAppService`, `RecipeBookAppService`) | SQL Server |
| MAUI (`RecipeRecorder.Maui`) | The phone database (`LocalRecipeService`, `LocalRecipeBookService`) | SQLite file on the phone |

```
MAUI app
  pages (SharedComponents)
    ├─ IRecipeService / IRecipeBookService ──► LocalRecipeService ──► RecipeAPIService ──► repos ──► SQLite (recipes.db)
    └─ ISyncService ──► SyncService ──► SyncSession
                                          ├─ phone side: same services and SQLite file as above
                                          └─ IRemoteServer ──► RecipeAppService / RecipeBookAppService ──HTTP──► API ──► SQL Server
```

The phone runs the same `RecipeAPIService` and `RecipeBookAPIService` that the API runs, so recipes, tags, books, blacklists and ingredient merging behave the same on both. URL import also runs on the phone (`IRecipeImportService` is created in `MauiProgram`), so it works without the server.

---

## The phone database

| Item | Value |
|---|---|
| File | `recipes.db` in the app's private storage (`FileSystem.AppDataDirectory`) |
| Created | On first use (`LocalDatabase.EnsureReadyAsync`), with `Database.EnsureCreated()` |
| Schema | The same entities as SQL Server (`RecipeDbContext`) plus a `SyncLinks` table (`LocalDbContext`) |
| Migrations | None. The SQL Server migrations are not used on the phone. See Limits |
| Scopes | Every call runs in its own DI scope with a fresh `LocalDbContext`, because the Blazor WebView keeps one DI scope for the whole app and a long-lived context would hold stale tracked data |

`RecipeDbContext` gained a `protected` constructor taking non-generic `DbContextOptions` so that `LocalDbContext` can derive from it. `SyncLinks` is not on `RecipeDbContext`, so the SQL Server schema and migrations are unchanged.

---

## Ids

The database tables use integer ids. The phone database uses a different id range so you can tell where a recipe was created.

| Where the item came from | Phone id | Example |
|---|---|---|
| Created on the phone | From `1,000,000,000` upward (`LocalIds.Start`) | `1000000000`, `1000000001` |
| Downloaded from the server | **The server id is kept** | `42` |

How it works: `LocalDatabase` creates the SQLite tables with `AUTOINCREMENT` and sets the `sqlite_sequence` counter for `Recipes`, `RecipeBooks` and `Ingredients` to `999,999,999`, so the first phone-created row gets exactly `1,000,000,000`. Downloaded rows are inserted with their server id, which is always lower, and never move the counter. `LocalIds.IsPhoneCreated(id)` is `id >= Start`.

When a phone-created recipe is uploaded, the server assigns its own id. The phone id never changes. The link (below) records the pair, so a phone recipe can have two ids.

**Where ids are shown.** `RecipeView` shows small text above the title:

| App | Text |
|---|---|
| Web | `ID 42` |
| MAUI, downloaded | `Phone ID 42 | Server ID 42 | downloaded from server` |
| MAUI, created on phone, not uploaded | `Phone ID 1000000000 | not on server | created on phone` |
| MAUI, created on phone, uploaded | `Phone ID 1000000000 | Server ID 57 | created on phone` |

The sync page lists both ids for every row.

---

## Links and change detection

A `SyncLink` (phone database only) records that a phone item and a server item are the same thing:

| Column | Meaning |
|---|---|
| `EntityType` | Recipe or Book |
| `LocalId`, `ServerId` | The pair. Each is unique per entity type |
| `LocalHash`, `ServerHash` | Fingerprints of each side's content at the last sync |
| `LastSyncedUtc` | When they were last made equal |

`ContentHasher` builds the fingerprint (SHA-256) from what the user can edit: name, description, tags (order and case ignored), ingredients (name ignoring case, quantity, unit text, modifier, in order) and steps (in order). Ids are not part of it. Books hash name, description, color, live/any/all flags, tags, and manual picks and blacklist.

A side has **changed** when its current hash differs from the stored hash. This needs no extra columns on the server, so there is no server migration.

| Phone changed | Server changed | State | Upload does | Download does |
|---|---|---|---|---|
| no | no | In sync | Skips | Skips |
| yes | no | Changed on phone | Updates the server | Skips and says to upload |
| no | yes | Changed on server | Skips and says to download | Updates the phone |
| yes | yes, now equal | Converged | Records the new baseline | Records the new baseline |
| yes | yes, different | **Conflict** | Asks you | Asks you |

Other cases:

- **Server copy deleted.** A linked phone item whose server copy no longer exists is shown as "Phone only - deleted on the server". Upload recreates it as a new server item with a new server id.
- **Phone copy deleted.** Deleting a linked phone item removes its link. The server copy stays and shows as "Not on phone". Downloading it again works.
- **Not linked, same name** (case-insensitive) on both sides: same content is linked silently. Different content is a **possible duplicate** that you decide on.
- **Not linked, different name:** an upload creates a new server item. A download creates a new phone item with the server id.

---

## Sync page (MAUI only)

Route `/sync`, tab **Sync**. On the web app the route exists but shows "Sync is only available in the mobile app".

- Pill switch **Recipes / Books**.
- **On this phone** list: select rows, **Upload selected**.
- **On the server** list: select rows, **Download selected** or **Delete on server** (with a confirmation). Select all is available on both.
- Each row shows a status badge and its ids: In sync, Not on phone, Phone only, Changed on phone, Changed on server, Conflict, Same name.
- If the server cannot be reached the page says so, the phone list still works, and Upload and Download are disabled. Nothing else in the app depends on the server.
- A result banner summarizes created, updated, skipped, conflicts, messages and errors.

Server address: the Config page "Sync Server" card (same `IApiSettings` as before, now used only by sync). See [dev-tunnels.md](./dev-tunnels.md).

### Recipes and books together

- **Upload a book:** the recipes it depends on are uploaded first (its manual picks and its current members, whether picked by hand or matched by tags). Linked and unchanged recipes are skipped. Changed ones go through the same checks as any upload and can raise conflicts. Then the book is created or updated on the server with phone recipe ids converted to server ids. A live tag rule is uploaded with the book.
- **Download a book:** the same in reverse. Dependent recipes come first, then the book, with server recipe ids converted to phone ids.
- Entries for recipes that exist on one side only are kept when the other side's version is applied, so a sync does not silently drop them. Those entries are ignored when comparing, so they never cause a permanent "changed" state.
- A live tag rule is resolved on each side from the recipes that side has, so the same book can show different members until the matching recipes are synced.

### Deleting on the server

**Delete on server** removes only the server copy and the link. The phone copy stays and becomes phone-only. Deleting on the phone never touches the server. Add and delete are independent in both directions.

---

## Resolving conflicts

Items that need a decision come back from Upload and Download and appear above the lists. Nothing is overwritten until you choose.

### Changed on both sides (recipes)

`RecipeConflictResolver` shows Phone and Server side by side for **Name, Description, Tags, Ingredients, Steps**. Identical parts are shown once. Differing parts are highlighted with a radio choice (Keep phone, Keep server; for tags also Keep both, which combines them). Buttons:

| Button | Result |
|---|---|
| Save my choices on both | Builds one recipe from the choices and saves it to the phone and the server |
| Keep phone version | Writes the phone version to the server |
| Keep server version | Writes the server version to the phone |
| Decide later | Closes the card. The item stays in conflict |

After any choice both sides are equal and the link baseline is updated.

### Same name, not linked (possible duplicate)

The same panel is shown with the question "same recipe or two different recipes?":

- **Same recipe:** use any of the three buttons above. The two are linked and made equal.
- **Different recipes:** type a new name and press **Rename phone copy** or **Rename server copy**. The rename is saved, and the original upload or download then continues, so you end up with two separate recipes, one on each side.

### Books

`BookConflictResolver` shows name, description, cover, tag rule and recipe count side by side. Books are resolved as a whole: keep the phone version, keep the server version, or (for duplicates) rename one. There is no per-part merge for books.

---

## Fix made along the way

`RecipeAPIService.UpdateAsync` created a new `Ingredient` object for every ingredient line, which could collide with the unique `NormalizedName` index when the ingredient already existed. It now uses `GetOrCreateAsync`, like `CreateAsync`. Updates are used by the sync, so this matters for uploads to the server and for edits on the phone.

---

## Limits

- **No automatic sync.** You press the buttons. Nothing syncs in the background.
- **Phone schema changes.** `EnsureCreated` does not alter an existing database. If a later version adds a column to the entities, the phone database needs a migration or a rebuild, and that is not built yet. Until then, a schema change means clearing app data and downloading again, which loses phone-only items. Upload them first.
- **Ingredient registry** merges done on the phone are not sent to the server except through the recipes that use them. Ingredients are matched by normalized name.
- **Deletes are not synced.** That is deliberate (see Deleting on the server).
- **Server rename of a recipe** is detected as a change like any other edit.
- **Large syncs** run one item at a time over HTTP with a 30 second request timeout.
- **Remote HTTP** uses the existing `RecipeAppService` and `RecipeBookAppService`, so it needs the API reachable and the Dev Tunnel anonymous, as described in [dev-tunnels.md](./dev-tunnels.md).
- **Security.** The API still has no authentication. See the Security section of the Dev Tunnels doc.

---

## Tests

`v2/RecipeRecorder.Local.Tests` runs the whole engine against two real SQLite databases: a phone database (ids from 1,000,000,000) and a stand-in server (ids from 1) running the same services the API runs. It covers id ranges, download, upload, edits in each direction, both-sides conflicts and all three resolutions, possible duplicates (linking, renaming either side), server-side deletion and re-upload, phone-side deletion, books with their dependent recipes, book blacklists, book conflicts, and an unreachable server.

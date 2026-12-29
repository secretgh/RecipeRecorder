namespace RecipeRecorder.Application.Sync;

/// <summary>
/// Moves recipes and recipe books between the phone database and the API server.
/// Only the MAUI host registers an implementation. The web app talks to the API directly and has no sync.
/// </summary>
public interface ISyncService
{
    /// <summary>Lists phone and server items with their sync status. Never throws; a server failure is in <see cref="SyncOverview.ServerError"/>.</summary>
    Task<SyncOverview> GetOverviewAsync();

    /// <summary>Copies server recipes to the phone. Items that need a decision come back as conflicts.</summary>
    Task<SyncResult> DownloadRecipesAsync(IEnumerable<int> serverIds);

    /// <summary>Copies phone recipes to the server. Items that need a decision come back as conflicts.</summary>
    Task<SyncResult> UploadRecipesAsync(IEnumerable<int> localIds);

    /// <summary>Copies server books and the recipes they depend on to the phone.</summary>
    Task<SyncResult> DownloadBooksAsync(IEnumerable<int> serverIds);

    /// <summary>Copies phone books and the recipes they depend on to the server.</summary>
    Task<SyncResult> UploadBooksAsync(IEnumerable<int> localIds);

    /// <summary>Deletes a recipe on the server only. The phone copy stays and becomes phone-only.</summary>
    Task<bool> DeleteServerRecipeAsync(int serverId);

    /// <summary>Deletes a book on the server only. The phone copy stays and becomes phone-only.</summary>
    Task<bool> DeleteServerBookAsync(int serverId);

    Task<SyncResult> ResolveRecipeConflictAsync(RecipeConflict conflict, ConflictResolution resolution);

    Task<SyncResult> ResolveBookConflictAsync(BookConflict conflict, ConflictResolution resolution);

    /// <summary>The server id a phone recipe is linked to, and whether it was created on the phone.</summary>
    Task<RecipeIdentity> GetRecipeIdentityAsync(int localId);
}

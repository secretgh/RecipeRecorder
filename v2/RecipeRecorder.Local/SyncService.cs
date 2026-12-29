using Microsoft.Extensions.DependencyInjection;
using RecipeRecorder.Application.Sync;

namespace RecipeRecorder.Local;

/// <summary>
/// <see cref="ISyncService"/> for the phone. Each call opens its own scope (and so its own database
/// context) and hands the work to a <see cref="SyncSession"/>.
/// </summary>
public class SyncService : ISyncService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly LocalDatabase _database;
    private readonly IRemoteServer _remote;

    public SyncService(IServiceScopeFactory scopes, LocalDatabase database, IRemoteServer remote)
    {
        _scopes = scopes;
        _database = database;
        _remote = remote;
    }

    private async Task<T> Run<T>(Func<SyncSession, Task<T>> action)
    {
        await _database.EnsureReadyAsync();
        using var scope = _scopes.CreateScope();
        return await action(new SyncSession(scope.ServiceProvider, _remote));
    }

    /// <summary>Like <see cref="Run{T}"/>, but turns an unexpected failure (such as an unreachable server) into a result error.</summary>
    private async Task<SyncResult> RunResult(Func<SyncSession, Task<SyncResult>> action)
    {
        try { return await Run(action); }
        catch (Exception ex)
        {
            var result = new SyncResult();
            result.Errors.Add(ex is HttpRequestException or TaskCanceledException
                ? $"The server could not be reached: {ex.Message}"
                : ex.Message);
            return result;
        }
    }

    public Task<SyncOverview> GetOverviewAsync() => Run(s => s.GetOverviewAsync());
    public Task<SyncResult> DownloadRecipesAsync(IEnumerable<int> serverIds) => RunResult(s => s.DownloadRecipesAsync(serverIds.ToList()));
    public Task<SyncResult> UploadRecipesAsync(IEnumerable<int> localIds) => RunResult(s => s.UploadRecipesAsync(localIds.ToList()));
    public Task<SyncResult> DownloadBooksAsync(IEnumerable<int> serverIds) => RunResult(s => s.DownloadBooksAsync(serverIds.ToList()));
    public Task<SyncResult> UploadBooksAsync(IEnumerable<int> localIds) => RunResult(s => s.UploadBooksAsync(localIds.ToList()));
    public Task<bool> DeleteServerRecipeAsync(int serverId) => Run(s => s.DeleteServerRecipeAsync(serverId));
    public Task<bool> DeleteServerBookAsync(int serverId) => Run(s => s.DeleteServerBookAsync(serverId));
    public Task<SyncResult> ResolveRecipeConflictAsync(RecipeConflict conflict, ConflictResolution resolution) =>
        RunResult(s => s.ResolveRecipeConflictAsync(conflict, resolution));
    public Task<SyncResult> ResolveBookConflictAsync(BookConflict conflict, ConflictResolution resolution) =>
        RunResult(s => s.ResolveBookConflictAsync(conflict, resolution));
    public Task<RecipeIdentity> GetRecipeIdentityAsync(int localId) => Run(s => s.GetRecipeIdentityAsync(localId));
}

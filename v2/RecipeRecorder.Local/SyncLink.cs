namespace RecipeRecorder.Local;

public enum SyncEntityType { Recipe = 0, Book = 1 }

/// <summary>
/// Says "this phone item and this server item are the same thing". It is the only record of that.
/// The two hashes are the content of each side at the last sync. If a side's current content no longer
/// matches its hash, that side changed since the last sync. Lives in the phone database only.
/// </summary>
public class SyncLink
{
    public int Id { get; set; }
    public SyncEntityType EntityType { get; set; }
    public int LocalId { get; set; }
    public int ServerId { get; set; }
    public string LocalHash { get; set; } = "";
    public string ServerHash { get; set; } = "";
    public DateTime LastSyncedUtc { get; set; }
}

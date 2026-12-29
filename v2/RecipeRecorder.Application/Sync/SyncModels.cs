using RecipeRecorder.Shared.DTOs;

namespace RecipeRecorder.Application.Sync;

/// <summary>
/// Ids on the phone database (the "mdb"). Recipes and books created on the phone get ids at or above
/// <see cref="Start"/>. Items downloaded from the server keep their server id, which is always below it.
/// The two ranges never overlap, so an id alone tells where a recipe was created.
/// </summary>
public static class LocalIds
{
    public const int Start = 1_000_000_000;

    public static bool IsPhoneCreated(int id) => id >= Start;
}

public enum SyncStatus
{
    /// <summary>Linked, and neither side changed since the last sync.</summary>
    InSync,
    /// <summary>On the server only.</summary>
    NotOnPhone,
    /// <summary>On the phone only (never uploaded, or deleted on the server).</summary>
    NotOnServer,
    /// <summary>Linked. Only the phone copy changed since the last sync.</summary>
    PhoneChanged,
    /// <summary>Linked. Only the server copy changed since the last sync.</summary>
    ServerChanged,
    /// <summary>Linked. Both copies changed and now differ.</summary>
    Conflict,
    /// <summary>Not linked, but a phone item and a server item share a name and differ.</summary>
    PossibleDuplicate
}

/// <summary>One row on the sync page. A row can exist on the phone, the server, or both.</summary>
public class SyncItem
{
    public int? LocalId { get; set; }
    public int? ServerId { get; set; }
    public string Name { get; set; } = "";
    public SyncStatus Status { get; set; }
    public string? Detail { get; set; }
}

public class SyncOverview
{
    public List<SyncItem> Recipes { get; set; } = new();
    public List<SyncItem> Books { get; set; } = new();

    /// <summary>Set when the server could not be reached. Lists then only show the phone side.</summary>
    public string? ServerError { get; set; }
}

public enum ConflictKind
{
    /// <summary>The two copies are linked and both changed since the last sync.</summary>
    Changed,
    /// <summary>The copies are not linked, but have the same name and different content.</summary>
    PossibleDuplicate
}

public enum SyncDirection { Upload, Download }

public enum ConflictAction
{
    Skip,
    /// <summary>Keep the phone version and write it to the server.</summary>
    UseLocal,
    /// <summary>Keep the server version and write it to the phone.</summary>
    UseServer,
    /// <summary>Save <see cref="ConflictResolution.Merged"/> on both sides.</summary>
    Merge,
    /// <summary>Different recipes: rename the phone copy, then carry on in the original direction.</summary>
    RenameLocal,
    /// <summary>Different recipes: rename the server copy, then carry on in the original direction.</summary>
    RenameServer
}

public class ConflictResolution
{
    public ConflictAction Action { get; set; }
    public RecipeDto? Merged { get; set; }
    public string? NewName { get; set; }
}

public class RecipeConflict
{
    public ConflictKind Kind { get; set; }
    public SyncDirection Direction { get; set; }
    public int LocalId { get; set; }
    public int ServerId { get; set; }
    public RecipeDto Local { get; set; } = null!;
    public RecipeDto Server { get; set; } = null!;
}

public class BookConflict
{
    public ConflictKind Kind { get; set; }
    public SyncDirection Direction { get; set; }
    public int LocalId { get; set; }
    public int ServerId { get; set; }
    public RecipeBookDto Local { get; set; } = null!;
    public RecipeBookDto Server { get; set; } = null!;
}

public class SyncResult
{
    public int Created { get; set; }
    public int Updated { get; set; }
    public int Skipped { get; set; }
    public List<string> Messages { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public List<RecipeConflict> RecipeConflicts { get; set; } = new();
    public List<BookConflict> BookConflicts { get; set; } = new();

    public bool HasConflicts => RecipeConflicts.Count > 0 || BookConflicts.Count > 0;

    public void Add(SyncResult other)
    {
        Created += other.Created;
        Updated += other.Updated;
        Skipped += other.Skipped;
        Messages.AddRange(other.Messages);
        Errors.AddRange(other.Errors);
        RecipeConflicts.AddRange(other.RecipeConflicts);
        BookConflicts.AddRange(other.BookConflicts);
    }
}

/// <summary>Where a recipe on the phone came from and which server recipe it is linked to.</summary>
public class RecipeIdentity
{
    public int LocalId { get; set; }
    public int? ServerId { get; set; }
    public bool CreatedOnPhone { get; set; }
}

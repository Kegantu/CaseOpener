using SQLite;

namespace CaseOpener.Data;

public static class SyncOperation
{
    public const string Insert = "Insert";
    public const string Update = "Update";
    public const string Delete = "Delete";
}

/// <summary>
/// Table "SyncQueue": changes made locally that the server has not received yet.
/// Every CRUD operation appends a row; the SyncService sends them in order (by Id) and deletes them once accepted.
/// </summary>
[Table("SyncQueue")]
public class SyncQueueItem
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    /// <summary>What kind of record changed, e.g. "InventoryItem".</summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>Uid of the changed record (lets the server address it, also for Delete).</summary>
    public string EntityUid { get; set; } = string.Empty;

    /// <summary>"Insert", "Update" or "Delete" (see <see cref="SyncOperation"/>).</summary>
    public string Operation { get; set; } = string.Empty;

    /// <summary>JSON snapshot of the record at the time of the change (the private note stays encrypted).</summary>
    public string PayloadJson { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    /// <summary>How many times the server rejected this change (network failures are not counted).</summary>
    public int Attempts { get; set; }

    public string? LastError { get; set; }
}

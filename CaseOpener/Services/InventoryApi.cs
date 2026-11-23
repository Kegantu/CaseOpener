using System.Text.Json;
using CaseOpener.Data;

namespace CaseOpener.Services;

/// <summary>What is sent to the server for one inventory item. The private note is the CIPHERTEXT.</summary>
public sealed class InventorySyncDto
{
    public string Uid { get; set; } = string.Empty;
    public string Weapon { get; set; } = string.Empty;
    public string Finish { get; set; } = string.Empty;
    public int Rarity { get; set; }
    public string? ImageFile { get; set; }
    public double Float { get; set; }
    public string Wear { get; set; } = string.Empty;
    public bool StatTrak { get; set; }
    public string CaseName { get; set; } = string.Empty;
    public DateTime ObtainedAt { get; set; }
    public int Value { get; set; }
    public string Nickname { get; set; } = string.Empty;
    public string PrivateNoteEncrypted { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }

    public static InventorySyncDto From(InventoryItemEntity e) => new()
    {
        Uid = e.Uid,
        Weapon = e.Weapon,
        Finish = e.Finish,
        Rarity = e.Rarity,
        ImageFile = e.ImageFile,
        Float = e.Float,
        Wear = e.Wear,
        StatTrak = e.StatTrak,
        CaseName = e.CaseName,
        ObtainedAt = e.ObtainedAt,
        Value = e.Value,
        Nickname = e.Nickname,
        PrivateNoteEncrypted = e.PrivateNoteEncrypted,
        UpdatedAt = e.UpdatedAt
    };
}

public enum SyncOutcome
{
    /// <summary>The server stored the change.</summary>
    Applied,

    /// <summary>The server already had a NEWER version of this record, so the change was dropped (last write wins).</summary>
    ServerWins
}

/// <summary>
/// The server side of the sync. Implement this with an HttpClient (POST /inventory/...) to talk to a real
/// REST API; throw <see cref="HttpRequestException"/> when the server can't be reached so the change stays queued.
/// </summary>
public interface IInventoryApi
{
    Task<SyncOutcome> SendAsync(SyncQueueItem change, CancellationToken cancellationToken = default);

    /// <summary>Number of (non-deleted) items the server holds. Used by the Settings screen to show that sync worked.</summary>
    Task<int> GetRecordCountAsync();
}

/// <summary>
/// Local stand-in for a server (the lab allows a stub API). Keeps its "database" in a JSON file next to the app
/// data so it survives restarts. Conflict rule: LAST WRITE WINS, decided by the record's UpdatedAt timestamp.
/// </summary>
public sealed class LocalInventoryApi : IInventoryApi
{
    private sealed class ServerRecord
    {
        public InventorySyncDto? Data { get; set; }   // null when the record was deleted
        public bool Deleted { get; set; }             // tombstone: stops a late, older update from bringing it back
        public DateTime UpdatedAt { get; set; }
    }

    private readonly string _path = Path.Combine(FileSystem.AppDataDirectory, "fake_server.json");
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Dictionary<string, ServerRecord>? _records;

    public async Task<SyncOutcome> SendAsync(SyncQueueItem change, CancellationToken cancellationToken = default)
    {
        var dto = JsonSerializer.Deserialize<InventorySyncDto>(change.PayloadJson)
                  ?? throw new InvalidOperationException("Empty payload.");

        await Task.Delay(120, cancellationToken); // pretend network latency, so "Syncing…" is visible

        await _lock.WaitAsync(cancellationToken);
        try
        {
            var records = await LoadAsync();

            // Last write wins: a change older than what the server already has is ignored.
            if (records.TryGetValue(dto.Uid, out var existing) && existing.UpdatedAt > dto.UpdatedAt)
                return SyncOutcome.ServerWins;

            records[dto.Uid] = change.Operation == SyncOperation.Delete
                ? new ServerRecord { Deleted = true, UpdatedAt = dto.UpdatedAt }
                : new ServerRecord { Data = dto, UpdatedAt = dto.UpdatedAt };

            await SaveAsync(records);
            return SyncOutcome.Applied;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<int> GetRecordCountAsync()
    {
        await _lock.WaitAsync();
        try
        {
            return (await LoadAsync()).Values.Count(r => !r.Deleted);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<Dictionary<string, ServerRecord>> LoadAsync()
    {
        if (_records is not null) return _records;

        _records = new Dictionary<string, ServerRecord>();
        if (File.Exists(_path))
        {
            try
            {
                var json = await File.ReadAllTextAsync(_path);
                _records = JsonSerializer.Deserialize<Dictionary<string, ServerRecord>>(json) ?? _records;
            }
            catch (JsonException)
            {
                // a damaged stub file is not worth crashing for: start with an empty "server"
            }
        }
        return _records;
    }

    private Task SaveAsync(Dictionary<string, ServerRecord> records) =>
        File.WriteAllTextAsync(_path, JsonSerializer.Serialize(records));
}

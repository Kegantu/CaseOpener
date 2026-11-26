using CaseOpener.Services;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Data;

/// <summary>Data access for inventory items. Nothing above this layer touches SQLite directly.</summary>
public interface IInventoryRepository
{
    Task<List<InventoryItemEntity>> GetAllAsync();
    Task<InventoryItemEntity?> GetByIdAsync(int id);
    Task<InventoryItemEntity?> GetByUidAsync(string uid);

    /// <summary>Inserts when <c>Id == 0</c>, otherwise updates. Returns the number of rows written.</summary>
    Task<int> SaveAsync(InventoryItemEntity item);

    Task<int> DeleteAsync(InventoryItemEntity item);
}

public sealed class InventoryRepository : IInventoryRepository
{
    private readonly IAppDatabase _db;
    private readonly IEncryptionService _crypto;
    private readonly ILogger<InventoryRepository> _log;

    public InventoryRepository(IAppDatabase db, IEncryptionService crypto, ILogger<InventoryRepository> log)
    {
        _db = db;
        _crypto = crypto;
        _log = log;
    }

    public async Task<List<InventoryItemEntity>> GetAllAsync()
    {
        var conn = await _db.GetConnectionAsync();
        var rows = await conn.Table<InventoryItemEntity>()
            .OrderByDescending(i => i.ObtainedAt)
            .ToListAsync();

        foreach (var row in rows) await DecryptAsync(row);
        _log.LogDebug("Read {Count} inventory row(s)", rows.Count);
        return rows;
    }

    public async Task<InventoryItemEntity?> GetByIdAsync(int id)
    {
        var conn = await _db.GetConnectionAsync();
        var row = await conn.FindAsync<InventoryItemEntity>(id);
        if (row is not null) await DecryptAsync(row);
        return row;
    }

    public async Task<InventoryItemEntity?> GetByUidAsync(string uid)
    {
        var conn = await _db.GetConnectionAsync();
        var row = await conn.Table<InventoryItemEntity>().Where(i => i.Uid == uid).FirstOrDefaultAsync();
        if (row is not null) await DecryptAsync(row);
        return row;
    }

    public async Task<int> SaveAsync(InventoryItemEntity item)
    {
        var conn = await _db.GetConnectionAsync();

        // Encrypt the sensitive field right before it is written; the plaintext property is [Ignore]d.
        item.PrivateNoteEncrypted = await _crypto.EncryptAsync(item.PrivateNote);

        var isInsert = item.Id == 0;
        var written = isInsert
            ? await conn.InsertAsync(item)     // also fills item.Id with the new row number
            : await conn.UpdateAsync(item);
        _log.LogDebug("{Op} inventory row {Uid} (id {Id})", isInsert ? "Inserted" : "Updated", item.Uid, item.Id);
        return written;
    }

    public async Task<int> DeleteAsync(InventoryItemEntity item)
    {
        var conn = await _db.GetConnectionAsync();
        var deleted = await conn.DeleteAsync(item);
        _log.LogDebug("Deleted inventory row {Uid} ({Rows} row(s))", item.Uid, deleted);
        return deleted;
    }

    /// <summary>Decrypts the private note after reading. A note that can't be decrypted becomes empty, not a crash.</summary>
    private async Task DecryptAsync(InventoryItemEntity row)
    {
        try
        {
            row.PrivateNote = await _crypto.DecryptAsync(row.PrivateNoteEncrypted);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Could not decrypt the private note of item {Uid}", row.Uid);
            row.PrivateNote = string.Empty;
        }
    }
}

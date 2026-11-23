namespace CaseOpener.Data;

public interface ISyncQueueRepository
{
    Task EnqueueAsync(SyncQueueItem item);

    /// <summary>All waiting changes, oldest first (the order they must reach the server in).</summary>
    Task<List<SyncQueueItem>> GetPendingAsync();

    Task UpdateAsync(SyncQueueItem item);
    Task DeleteAsync(SyncQueueItem item);
    Task<int> CountAsync();
}

public sealed class SyncQueueRepository : ISyncQueueRepository
{
    private readonly IAppDatabase _db;

    public SyncQueueRepository(IAppDatabase db) => _db = db;

    public async Task EnqueueAsync(SyncQueueItem item)
    {
        var conn = await _db.GetConnectionAsync();
        await conn.InsertAsync(item);
    }

    public async Task<List<SyncQueueItem>> GetPendingAsync()
    {
        var conn = await _db.GetConnectionAsync();
        return await conn.Table<SyncQueueItem>().OrderBy(i => i.Id).ToListAsync();
    }

    public async Task UpdateAsync(SyncQueueItem item)
    {
        var conn = await _db.GetConnectionAsync();
        await conn.UpdateAsync(item);
    }

    public async Task DeleteAsync(SyncQueueItem item)
    {
        var conn = await _db.GetConnectionAsync();
        await conn.DeleteAsync(item);
    }

    public async Task<int> CountAsync()
    {
        var conn = await _db.GetConnectionAsync();
        return await conn.Table<SyncQueueItem>().CountAsync();
    }
}

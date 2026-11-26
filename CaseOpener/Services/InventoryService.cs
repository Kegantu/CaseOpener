using System.Collections.ObjectModel;
using System.Text.Json;
using CaseOpener.Data;
using CaseOpener.Models;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>
/// The inventory as the rest of the app sees it: an observable list backed by SQLite.
/// Every change is written to the database AND appended to the sync queue, so it works without a network.
/// Layers: ViewModel -> InventoryService -> IInventoryRepository -> SQLite.
/// </summary>
public interface IInventoryService
{
    /// <summary>Newest first. Observable so the inventory page updates live.</summary>
    ObservableCollection<InventoryItem> Items { get; }

    /// <summary>Reads the inventory from the database. Does nothing after the first call unless <paramref name="force"/> is set.</summary>
    Task LoadAsync(bool force = false);

    /// <summary>Stores an item that just dropped from a case.</summary>
    Task<InventoryItem> AddAsync(DropResult drop, string caseName);

    /// <summary>Stores an item the player created by hand in the editor.</summary>
    Task<InventoryItem> AddCustomAsync(SkinItem skin, string wear, double floatValue, bool statTrak,
        string nickname, string privateNote, string caseName = "Added manually");

    /// <summary>Saves the editable fields (nickname, private note) of an existing item.</summary>
    Task UpdateAsync(InventoryItem item);

    /// <summary>Removes an item. Returns false if it was already gone (guards against double-selling).</summary>
    Task<bool> RemoveAsync(Guid id);
}

public sealed class InventoryService : IInventoryService
{
    private const string EntityType = "InventoryItem";

    private readonly IInventoryRepository _repository;
    private readonly ISyncQueueRepository _queue;
    private readonly ISyncService _sync;
    private readonly IPricingService _pricing;
    private readonly ILogger<InventoryService> _log;

    // All changes go through this lock, so two quick taps can't both pay out the same item.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _loaded;

    public InventoryService(IInventoryRepository repository, ISyncQueueRepository queue,
        ISyncService sync, IPricingService pricing, ILogger<InventoryService> log)
    {
        _log = log;
        _repository = repository;
        _queue = queue;
        _sync = sync;
        _pricing = pricing;
    }

    public ObservableCollection<InventoryItem> Items { get; } = new();

    public async Task LoadAsync(bool force = false)
    {
        await _gate.WaitAsync();
        try
        {
            await LoadCoreAsync(force);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<InventoryItem> AddAsync(DropResult drop, string caseName)
    {
        var value = _pricing.GetValue(drop.Item, drop.Wear, drop.StatTrak);
        return await InsertAsync(InventoryItem.From(drop, caseName, value));
    }

    public async Task<InventoryItem> AddCustomAsync(SkinItem skin, string wear, double floatValue, bool statTrak,
        string nickname, string privateNote, string caseName = "Added manually")
    {
        var value = _pricing.GetValue(skin, wear, statTrak);
        var item = new InventoryItem(Guid.NewGuid(), skin, floatValue, wear, statTrak, caseName,
            DateTime.Now, value, nickname, privateNote);
        return await InsertAsync(item);
    }

    public async Task UpdateAsync(InventoryItem item)
    {
        await _gate.WaitAsync();
        try
        {
            await LoadCoreAsync(force: false);

            var index = IndexOf(item.Id);
            if (index < 0)
            {
                _log.LogWarning("Update skipped: item {Id} is not in the inventory", item.Id);
                return;
            }

            var entity = await _repository.GetByUidAsync(item.Id.ToString());
            if (entity is null)
            {
                _log.LogWarning("Update skipped: item {Id} not found in the database", item.Id);
                return;
            }

            entity.Nickname = item.Nickname;
            entity.PrivateNote = item.PrivateNote;     // encrypted by the repository on save
            entity.UpdatedAt = DateTime.UtcNow;
            await _repository.SaveAsync(entity);

            await EnqueueAsync(SyncOperation.Update, entity);
            Items[index] = item;
            _log.LogInformation("Item updated: {Id}", item.Id);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> RemoveAsync(Guid id)
    {
        await _gate.WaitAsync();
        try
        {
            await LoadCoreAsync(force: false);

            var index = IndexOf(id);
            if (index < 0)
            {
                _log.LogDebug("Remove ignored: item {Id} already gone", id);
                return false;
            }

            var entity = await _repository.GetByUidAsync(id.ToString());
            if (entity is not null)
            {
                entity.UpdatedAt = DateTime.UtcNow;     // the time of the deletion, for last-write-wins
                await _repository.DeleteAsync(entity);
                await EnqueueAsync(SyncOperation.Delete, entity);
            }

            Items.RemoveAt(index);
            _log.LogInformation("Item removed: {Id}", id);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    // ---------------------------------------------------------------------------------------------

    private async Task<InventoryItem> InsertAsync(InventoryItem item)
    {
        await _gate.WaitAsync();
        try
        {
            // Make sure the list is loaded first, or a later load would replace what we add here.
            await LoadCoreAsync(force: false);

            var entity = ToEntity(item);
            entity.UpdatedAt = DateTime.UtcNow;
            await _repository.SaveAsync(entity);

            await EnqueueAsync(SyncOperation.Insert, entity);
            Items.Insert(0, item);
            _log.LogInformation("Item added: {Item} ({Wear}, StatTrak={StatTrak}, value {Value}) from {Case}",
                item.Item.FullName, item.Wear, item.StatTrak, item.Value, item.CaseName);
            return item;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Caller must hold <see cref="_gate"/>.</summary>
    private async Task LoadCoreAsync(bool force)
    {
        if (_loaded && !force) return;

        var rows = await _repository.GetAllAsync();
        _log.LogInformation("Inventory loaded from database: {Count} item(s)", rows.Count);

        Items.Clear();
        foreach (var row in rows) Items.Add(ToModel(row));
        _loaded = true;
    }

    /// <summary>Appends the change to the sync queue (a snapshot of the row) and lets the sync service know.</summary>
    private async Task EnqueueAsync(string operation, InventoryItemEntity entity)
    {
        await _queue.EnqueueAsync(new SyncQueueItem
        {
            EntityType = EntityType,
            EntityUid = entity.Uid,
            Operation = operation,
            PayloadJson = JsonSerializer.Serialize(InventorySyncDto.From(entity)),
            CreatedAt = DateTime.UtcNow
        });

        await _sync.NotifyChangedAsync();
    }

    private int IndexOf(Guid id)
    {
        for (var i = 0; i < Items.Count; i++)
            if (Items[i].Id == id) return i;
        return -1;
    }

    private static InventoryItemEntity ToEntity(InventoryItem item) => new()
    {
        Uid = item.Id.ToString(),
        Weapon = item.Item.Weapon,
        Finish = item.Item.Finish,
        Rarity = (int)item.Item.Rarity,
        ImageFile = item.Item.ImageFile,
        Float = item.Float,
        Wear = item.Wear,
        StatTrak = item.StatTrak,
        CaseName = item.CaseName,
        ObtainedAt = item.ObtainedAt,
        Value = item.Value,
        Nickname = item.Nickname,
        PrivateNote = item.PrivateNote
    };

    private static InventoryItem ToModel(InventoryItemEntity e) => new(
        Guid.Parse(e.Uid),
        new SkinItem(e.Weapon, e.Finish, (Rarity)e.Rarity, e.ImageFile),
        e.Float,
        e.Wear,
        e.StatTrak,
        e.CaseName,
        e.ObtainedAt,
        e.Value,
        e.Nickname,
        e.PrivateNote);
}

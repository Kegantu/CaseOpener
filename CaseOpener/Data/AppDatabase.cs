using Microsoft.Extensions.Logging;
using SQLite;

namespace CaseOpener.Data;

public interface IAppDatabase
{
    /// <summary>Opens the database on first use (creating / migrating it) and returns the shared connection.</summary>
    Task<SQLiteAsyncConnection> GetConnectionAsync();
}

/// <summary>
/// Owns the SQLite file and its schema version. The version lives in SQLite's built-in
/// "PRAGMA user_version"; on start-up every migration newer than the stored version is applied in order.
/// To change the schema later, append a new migration (never edit an old one).
/// </summary>
public sealed class AppDatabase : IAppDatabase
{
    private const string FileName = "caseopener.db3";

    private const SQLiteOpenFlags Flags =
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache;

    /// <summary>version -> what to run to reach it.</summary>
    private static readonly (int Version, Func<SQLiteAsyncConnection, Task> Apply)[] Migrations =
    {
        // v1: initial schema
        (1, async db =>
        {
            await db.CreateTableAsync<InventoryItemEntity>();
            await db.CreateTableAsync<SyncQueueItem>();
        }),

        // v2: index for the "newest first" ordering of the inventory list
        (2, db => db.ExecuteAsync(
            "CREATE INDEX IF NOT EXISTS IX_InventoryItems_ObtainedAt ON InventoryItems(ObtainedAt)")),
    };

    public static int LatestVersion => Migrations[^1].Version;

    private readonly ILogger<AppDatabase> _log;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private SQLiteAsyncConnection? _connection;

    public AppDatabase(ILogger<AppDatabase> log) => _log = log;

    public async Task<SQLiteAsyncConnection> GetConnectionAsync()
    {
        if (_connection is not null) return _connection;

        await _initLock.WaitAsync();
        try
        {
            if (_connection is not null) return _connection;

            var path = Path.Combine(FileSystem.AppDataDirectory, FileName);
            var connection = new SQLiteAsyncConnection(path, Flags);

            await MigrateAsync(connection);

            _connection = connection;
            _log.LogInformation("Database ready at {Path} (schema v{Version})", path, LatestVersion);
            return _connection;
        }
        finally
        {
            _initLock.Release();
        }
    }

    private async Task MigrateAsync(SQLiteAsyncConnection db)
    {
        var current = await db.ExecuteScalarAsync<int>("PRAGMA user_version");

        foreach (var (version, apply) in Migrations.OrderBy(m => m.Version))
        {
            if (version <= current) continue;

            _log.LogInformation("Migrating database v{From} -> v{To}", current, version);
            await apply(db);
            await db.ExecuteAsync($"PRAGMA user_version = {version}");
            current = version;
        }
    }
}

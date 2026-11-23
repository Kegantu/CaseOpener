using CaseOpener.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Services;

/// <summary>
/// Offline-first sync: every change is saved locally first and appended to the SyncQueue table.
/// This service sends the queue to the server when a connection is available.
/// </summary>
public interface ISyncService : System.ComponentModel.INotifyPropertyChanged
{
    bool IsOnline { get; }
    bool IsOffline { get; }
    int PendingCount { get; }
    bool IsSyncing { get; }

    /// <summary>"Offline · 3 changes waiting", "Online · all changes synced"...</summary>
    string StatusText { get; }

    /// <summary>Manual switch for demos and screenshots: pretends the device has no network.</summary>
    bool SimulateOffline { get; set; }

    /// <summary>Start listening for connectivity changes and send anything left over from the last session.</summary>
    Task InitializeAsync();

    /// <summary>Called after a change was queued: refreshes the counter and tries to send it right away.</summary>
    Task NotifyChangedAsync();

    Task SyncNowAsync();
}

public sealed partial class SyncService : ObservableObject, ISyncService
{
    /// <summary>After this many rejections by the server a change is dropped so it can't block the queue forever.</summary>
    private const int MaxAttempts = 5;

    private readonly ISyncQueueRepository _queue;
    private readonly IInventoryApi _api;
    private readonly ILogger<SyncService> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;

    public SyncService(ISyncQueueRepository queue, IInventoryApi api, ILogger<SyncService> log)
    {
        _queue = queue;
        _api = api;
        _log = log;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnline), nameof(IsOffline), nameof(StatusText))]
    private bool simulateOffline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private int pendingCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool isSyncing;

    // The stub "server" needs no real internet, so only "no network at all" counts as offline.
    // With a real REST API, a failed request (HttpRequestException) keeps the change queued as well.
    public bool IsOnline => !SimulateOffline && Connectivity.Current.NetworkAccess != NetworkAccess.None;
    public bool IsOffline => !IsOnline;

    public string StatusText
    {
        get
        {
            if (IsOffline)
                return PendingCount == 0
                    ? "Offline · no changes waiting"
                    : $"Offline · {PendingCount} change(s) waiting to sync";
            if (IsSyncing) return "Online · syncing…";
            return PendingCount == 0
                ? "Online · all changes synced"
                : $"Online · {PendingCount} change(s) waiting";
        }
    }

    partial void OnSimulateOfflineChanged(bool value)
    {
        _log.LogInformation("Simulated offline mode: {State}", value ? "ON" : "OFF");
        if (!value) _ = Task.Run(SyncNowAsync); // connection is "back": send what piled up
    }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;

        await RefreshPendingAsync();
        await SyncNowAsync(); // changes that were still queued when the app was closed last time
    }

    public async Task NotifyChangedAsync()
    {
        await RefreshPendingAsync();
        _ = Task.Run(SyncNowAsync); // don't make the UI wait for the network
    }

    public async Task SyncNowAsync()
    {
        if (IsOffline)
        {
            await RefreshPendingAsync();
            return;
        }

        if (!await _gate.WaitAsync(0)) return; // a sync is already running; it will pick up new changes itself

        try
        {
            OnUi(() => IsSyncing = true);

            var keepGoing = true;
            while (keepGoing && IsOnline)
            {
                var batch = await _queue.GetPendingAsync();
                if (batch.Count == 0) break;

                foreach (var change in batch)
                {
                    if (IsOffline) { keepGoing = false; break; }
                    if (!await TrySendAsync(change)) { keepGoing = false; break; }
                }
            }
        }
        finally
        {
            OnUi(() => IsSyncing = false);
            await RefreshPendingAsync();
            _gate.Release();
        }
    }

    /// <summary>Sends one change. Returns false when the queue must stop (network down or server error).</summary>
    private async Task<bool> TrySendAsync(SyncQueueItem change)
    {
        try
        {
            var outcome = await _api.SendAsync(change);

            _log.LogInformation("Synced #{Id} {Op} {Uid}: {Outcome}",
                change.Id, change.Operation, change.EntityUid, outcome);

            await _queue.DeleteAsync(change); // accepted (or superseded by the server): done with it
            return true;
        }
        catch (HttpRequestException ex)
        {
            // No connection: keep the change, try again when the network comes back. Not counted as a failure.
            _log.LogInformation(ex, "Server unreachable; change #{Id} stays queued", change.Id);
            return false;
        }
        catch (Exception ex)
        {
            change.Attempts++;
            change.LastError = ex.Message;

            if (change.Attempts >= MaxAttempts)
            {
                _log.LogError(ex, "Dropping change #{Id} after {Attempts} failed attempts", change.Id, change.Attempts);
                await _queue.DeleteAsync(change);
            }
            else
            {
                _log.LogWarning(ex, "Change #{Id} failed (attempt {Attempts})", change.Id, change.Attempts);
                await _queue.UpdateAsync(change);
            }
            return false;
        }
    }

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        _log.LogInformation("Connectivity changed: {Access}", e.NetworkAccess);
        OnUi(() =>
        {
            OnPropertyChanged(nameof(IsOnline));
            OnPropertyChanged(nameof(IsOffline));
            OnPropertyChanged(nameof(StatusText));
        });

        if (IsOnline) _ = Task.Run(SyncNowAsync);
    }

    private async Task RefreshPendingAsync()
    {
        var count = await _queue.CountAsync();
        OnUi(() => PendingCount = count);
    }

    // Properties are bound to the UI, so change them on the main thread.
    private static void OnUi(Action action)
    {
        if (MainThread.IsMainThread) action();
        else MainThread.BeginInvokeOnMainThread(action);
    }
}

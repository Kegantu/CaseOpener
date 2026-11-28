using System.Collections.ObjectModel;
using CaseOpener.Models;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CaseOpener.ViewModels;

public sealed partial class InventoryViewModel : ObservableObject
{
    private readonly IInventoryService _inventory;
    private readonly IWalletService _wallet;
    private readonly IDialogService _dialogs;
    private readonly IAppStateService _state;
    private readonly ISyncService _sync;
    private readonly ILogger<InventoryViewModel> _log;
    private readonly ISessionService _session;
    private readonly IAccessGuard _guard;

    public InventoryViewModel(IInventoryService inventory, IWalletService wallet, IDialogService dialogs,
        IAppStateService state, ISyncService sync, ISessionService session, IAccessGuard guard,
        ILogger<InventoryViewModel> log)
    {
        _log = log;
        _session = session;
        _guard = guard;
        _session.PropertyChanged += (_, _) =>
            MainThread.BeginInvokeOnMainThread(() => OnPropertyChanged(nameof(IsAdmin)));
        _inventory = inventory;
        _wallet = wallet;
        _dialogs = dialogs;
        _state = state;
        _sync = sync;

        Filters = new ObservableCollection<RarityFilterViewModel>
        {
            new("All", null) { IsSelected = true },
            new("Mil-Spec", Rarity.MilSpec),
            new("Restricted", Rarity.Restricted),
            new("Classified", Rarity.Classified),
            new("Covert", Rarity.Covert),
            new("★ Rare Special", Rarity.RareSpecial)
        };

        // Restore search / sort / rarity filter from the last session (fields set directly so no
        // refresh runs before the constructor finishes).
        searchText = _state.InventorySearch;
        sortByRarity = _state.InventorySortByRarity;
        var savedChip = Filters.FirstOrDefault(f => f.Rarity == _state.InventoryFilter);
        if (savedChip is not null)
            foreach (var f in Filters) f.IsSelected = ReferenceEquals(f, savedChip);

        // Drops made on the Store tab (and sales made here) refresh the list immediately.
        _inventory.Items.CollectionChanged += (_, _) => Refresh();
        _wallet.PropertyChanged += (_, _) => OnPropertyChanged(nameof(BalanceText));

        // "Offline · 3 change(s) waiting" etc. (the sync service can raise these from a background thread)
        _sync.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            OnPropertyChanged(nameof(SyncStatusText));
            OnPropertyChanged(nameof(IsOffline));
        });

        Refresh();
    }

    /// <summary>Bound to IsVisible of the admin-only controls (first line of defence).</summary>
    public bool IsAdmin => _session.IsInRole(UserRole.Administrator);

    public string SyncStatusText => _sync.StatusText;
    public bool IsOffline => _sync.IsOffline;

    /// <summary>The add / edit form; null while it is closed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorOpen))]
    private ItemEditorViewModel? editor;

    public bool IsEditorOpen => Editor is not null;

    public ObservableCollection<RarityFilterViewModel> Filters { get; }

    /// <summary>Replaced with a fresh collection on every refresh, so the grid always rebinds.</summary>
    [ObservableProperty]
    private ObservableCollection<InventoryItem> items = new();

    public bool IsEmpty => Items.Count == 0;
    public bool HasItems => Items.Count > 0;

    public string BalanceText => $"◆ {_wallet.Balance:N0}";

    public string CountText =>
        $"{Items.Count} shown · {_inventory.Items.Count} total · worth ◆ {_inventory.Items.Sum(i => i.Value):N0}";

    public string SellAllText => $"Sell all shown   ◆ {Items.Sum(i => i.Value):N0}";
    public string SortLabel => SortByRarity ? "Sort: Rarity" : "Sort: Newest";

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortLabel))]
    private bool sortByRarity;

    partial void OnSearchTextChanged(string value)
    {
        _state.InventorySearch = value;
        Refresh();
    }

    partial void OnSortByRarityChanged(bool value)
    {
        _state.InventorySortByRarity = value;
        Refresh();
    }

    [RelayCommand]
    private void SelectFilter(RarityFilterViewModel chip)
    {
        foreach (var f in Filters) f.IsSelected = ReferenceEquals(f, chip);
        _state.InventoryFilter = chip.Rarity;
        Refresh();
    }

    [RelayCommand]
    private void ToggleSort() => SortByRarity = !SortByRarity;

    /// <summary>
    /// Loads the inventory from the database (through the repository) into the observable collection
    /// and refreshes the list. The page runs it every time the tab is shown.
    /// </summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        OnPropertyChanged(nameof(BalanceText));

        try
        {
            await _inventory.LoadAsync();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not load the inventory");
        }

        Refresh();
    }

    // Spawning items from nothing is an administrator tool. The role is checked here too, because a hidden button is no protection.
    [RelayCommand]
    private async Task AddItemAsync()
    {
        if (!await _guard.RequireAsync(UserRole.Administrator, "Add item")) return;
        Editor = new ItemEditorViewModel(_inventory, _dialogs, _guard, _session, _log, existing: null, close: CloseEditor);
    }

    [RelayCommand]
    private void EditItem(InventoryItem item) =>
        Editor = new ItemEditorViewModel(_inventory, _dialogs, _guard, _session, _log, item, CloseEditor);

    private void CloseEditor() => Editor = null;

    /// <summary>Sells one item. Covert and Rare Special items ask for confirmation first.</summary>
    [RelayCommand]
    private async Task SellAsync(InventoryItem item)
    {
        if (item.Rarity >= Rarity.Covert)
        {
            var ok = await _dialogs.ConfirmAsync(
                "Sell this item?",
                $"{item.DisplayName}\n{item.Subtitle}\n\nSell for ◆ {item.Value:N0}?",
                "Sell", "Keep");
            if (!ok)
            {
                _log.LogDebug("Sale of {Item} cancelled by the user", item.DisplayName);
                return;
            }
        }

        // RemoveAsync is false if the item is already gone (e.g. a double tap), so coins are paid once.
        if (await _inventory.RemoveAsync(item.Id))
        {
            _wallet.Add(item.Value);
            _log.LogInformation("Sold {Item} for {Value} coins", item.DisplayName, item.Value);
        }
    }

    /// <summary>Sells everything the current filter/search shows, after confirming the total.</summary>
    [RelayCommand]
    private async Task SellAllShownAsync()
    {
        var targets = Items.ToList();
        if (targets.Count == 0) return;

        var total = targets.Sum(i => i.Value);
        var ok = await _dialogs.ConfirmAsync(
            "Sell all shown?",
            $"Sell {targets.Count} item(s) for ◆ {total:N0}?",
            "Sell all", "Cancel");
        if (!ok) return;

        var paid = 0;
        foreach (var t in targets)
            if (await _inventory.RemoveAsync(t.Id)) paid += t.Value;

        _wallet.Add(paid);
        _log.LogInformation("Sold {Count} item(s) in bulk for {Total} coins", targets.Count, paid);
    }

    private void Refresh()
    {
        var rarity = Filters.FirstOrDefault(f => f.IsSelected)?.Rarity;
        var query = SearchText?.Trim() ?? "";

        IEnumerable<InventoryItem> result = _inventory.Items
            .Where(i => rarity is null || i.Rarity == rarity)
            .Where(i => query.Length == 0 ||
                        i.Item.FullName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        i.CaseName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        i.Nickname.Contains(query, StringComparison.OrdinalIgnoreCase));

        result = SortByRarity
            ? result.OrderByDescending(i => i.Rarity).ThenByDescending(i => i.Value)
            : result.OrderByDescending(i => i.ObtainedAt);

        Items = new ObservableCollection<InventoryItem>(result.ToList());
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(SellAllText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasItems));
    }
}

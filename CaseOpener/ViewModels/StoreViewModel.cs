using System.Collections.ObjectModel;
using CaseOpener.Models;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CaseOpener.ViewModels;

public sealed partial class StoreViewModel : ObservableObject
{
    private readonly ICaseCatalog _catalog;
    private readonly IWalletService _wallet;
    private readonly IInventoryService _inventory;
    private readonly IDropService _drops;
    private readonly IAppStateService _state;
    private readonly ILogger<StoreViewModel> _log;
    private readonly ICountryService _country;
    private readonly IProfileService _profile;

    public StoreViewModel(ICaseCatalog catalog, IWalletService wallet, IInventoryService inventory,
        IDropService drops, IAppStateService state, ICountryService country, IProfileService profile,
        ILogger<StoreViewModel> log)
    {
        _log = log;
        _country = country;
        _profile = profile;

        // Another country = other prices: rebuild the tiles (and close an open preview that shows the old price).
        _country.CountryChanged += (_, _) => MainThread.BeginInvokeOnMainThread(OnCountryChanged);
        _profile.PropertyChanged += (_, _) => MainThread.BeginInvokeOnMainThread(() =>
        {
            OnPropertyChanged(nameof(AvatarPath));
            OnPropertyChanged(nameof(HasAvatar));
            OnPropertyChanged(nameof(HasNoAvatar));
            OnPropertyChanged(nameof(Initials));
        });
        _catalog = catalog;
        _wallet = wallet;
        _inventory = inventory;
        _drops = drops;
        _state = state;

        Filters = new ObservableCollection<FilterChipViewModel>
        {
            new("All", null) { IsSelected = true },
            new("Weapon Cases", CaseKind.Weapon),
            new("Collections", CaseKind.Collection),
            new("Souvenir", CaseKind.Souvenir)
        };

        // Restore the search text and filter from the last session (field set directly so it
        // doesn't trigger a filter pass before everything is initialised).
        searchText = _state.StoreSearch;
        var savedChip = Filters.FirstOrDefault(f => f.Kind == _state.StoreFilter);
        if (savedChip is not null)
            foreach (var f in Filters) f.IsSelected = ReferenceEquals(f, savedChip);

        _wallet.PropertyChanged += (_, _) => OnPropertyChanged(nameof(BalanceText));
        ApplyFilter();
    }

    public ObservableCollection<FilterChipViewModel> Filters { get; }
    public ObservableCollection<CaseCardViewModel> Cases { get; } = new();

    public string BalanceText => $"◆ {_wallet.Balance:N0}";

    /// <summary>"🇺🇦 Ukraine · prices −30%"</summary>
    public string PriceRegionText => $"{_country.Current.Display} · {_country.Current.PriceNote}";

    // The user's picture next to the wallet
    public string? AvatarPath => _profile.AvatarPath;
    public bool HasAvatar => _profile.HasAvatar;
    public bool HasNoAvatar => _profile.HasNoAvatar;
    public string Initials => _profile.Initials;
    public string CountText => $"{Cases.Count} cases available.";

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreviewOpen))]
    private CasePreviewViewModel? preview;

    public bool IsPreviewOpen => Preview is not null;

    partial void OnSearchTextChanged(string value)
    {
        _state.StoreSearch = value;
        ApplyFilter();
    }

    [RelayCommand]
    private void SelectFilter(FilterChipViewModel chip)
    {
        foreach (var f in Filters) f.IsSelected = ReferenceEquals(f, chip);
        _state.StoreFilter = chip.Kind;
        ApplyFilter();
    }

    /// <summary>Called by the page's OnAppearing: refreshes the balance and the case list.</summary>
    [RelayCommand]
    private void Reload()
    {
        OnPropertyChanged(nameof(BalanceText));
        ApplyFilter();
    }

    /// <summary>Opens the preview for a case by id (used by deep links). False if unknown or busy.</summary>
    public bool OpenCaseById(string id)
    {
        if (Preview is { IsOpening: true }) // don't pull the case out from under a spin
        {
            _log.LogWarning("Deep link to case {Id} ignored: a case is being opened", id);
            return false;
        }

        var model = _catalog.GetCases().FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (model is null) return false;

        OpenPreview(new CaseCardViewModel(model, _country.PriceFor(model.Price)));
        return true;
    }

    /// <summary>Fired when a case tile is pressed: builds and shows the case preview.</summary>
    [RelayCommand]
    private void OpenPreview(CaseCardViewModel card)
    {
        Preview?.Dispose();
        Preview = new CasePreviewViewModel(card.Model, card.Price, _wallet, _inventory, _drops, _log, ClosePreview);
        _log.LogDebug("Preview opened: {Case}", card.Model.Name);
    }

    [RelayCommand]
    private void ClosePreview()
    {
        Preview?.Dispose();
        Preview = null;
    }

    private void OnCountryChanged()
    {
        try
        {
            RefreshForCountry();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not refresh the store after the country changed");
        }
    }

    private void RefreshForCountry()
    {
        OnPropertyChanged(nameof(PriceRegionText));
        if (Preview is { IsOpening: false }) ClosePreview(); // its price is out of date
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var kind = Filters.FirstOrDefault(f => f.IsSelected)?.Kind;
        var query = SearchText?.Trim() ?? "";

        var result = _catalog.GetCases()
            .Where(c => kind is null || c.Kind == kind)
            .Where(c => query.Length == 0 || c.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

        Cases.Clear();
        foreach (var c in result) Cases.Add(new CaseCardViewModel(c, _country.PriceFor(c.Price)));
        OnPropertyChanged(nameof(CountText));
    }
}

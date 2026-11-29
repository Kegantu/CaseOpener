using System.Collections.ObjectModel;
using CaseOpener.Models;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CaseOpener.ViewModels;

/// <summary>Items of one rarity inside the preview, with the group's drop chance.</summary>
public sealed class RarityGroup : List<SkinItem>
{
    public RarityGroup(Rarity rarity, IEnumerable<SkinItem> items) : base(items) => Rarity = rarity;

    public Rarity Rarity { get; }
    public string Name => Rarity.DisplayName();
    public string ChanceText => $"{Rarity.DropChance():0.##}%";
}

public sealed partial class CasePreviewViewModel : ObservableObject, IDisposable
{
    private readonly IWalletService _wallet;
    private readonly IInventoryService _inventory;
    private readonly IDropService _drops;
    private readonly Action _close;
    private readonly ILogger _log;

    public CasePreviewViewModel(CaseModel model, int price, IWalletService wallet, IInventoryService inventory,
        IDropService drops, ILogger log, Action close)
    {
        _log = log;
        Price = price;
        Model = model;
        _wallet = wallet;
        _inventory = inventory;
        _drops = drops;
        _close = close;

        Groups = new ObservableCollection<RarityGroup>(
            model.Items
                .GroupBy(i => i.Rarity)
                .OrderBy(g => g.Key)
                .Select(g => new RarityGroup(g.Key, g)));

        _wallet.PropertyChanged += OnWalletChanged;
    }

    public CaseModel Model { get; }

    /// <summary>What this case costs in the user's country.</summary>
    public int Price { get; }
    public string Name => Model.Name;
    public string PriceText => $"◆ {Price:N0}";
    public string ItemCountText => $"{Model.Items.Count} possible items";
    public Rarity TopRarity => Model.TopRarity;
    public ObservableCollection<RarityGroup> Groups { get; }

    public int Balance => _wallet.Balance;
    public bool CanAfford => _wallet.Balance >= Price;
    public bool CanOpen => CanAfford && !IsOpening;
    public string OpenButtonText => IsOpening ? "OPENING…" : $"OPEN CASE   ◆ {Price:N0}";
    public string? Hint => CanAfford ? null : $"Not enough coins — you need ◆ {Price - _wallet.Balance:N0} more.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpen), nameof(OpenButtonText))]
    [NotifyCanExecuteChangedFor(nameof(OpenCaseCommand), nameof(CloseCommand))]
    private bool isOpening;

    /// <summary>True while the roulette is on screen.</summary>
    [ObservableProperty]
    private bool isSpinning;

    /// <summary>The strip shown in the roulette.</summary>
    [ObservableProperty]
    private IReadOnlyList<SkinItem> reelItems = Array.Empty<SkinItem>();

    /// <summary>
    /// Supplied by the view: plays the spin animation toward the given item index and completes
    /// when it has stopped. Keeps the ViewModel free of UI/animation types.
    /// </summary>
    public Func<int, Task>? ReelPlayer { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult), nameof(ResultTitle), nameof(ResultSubtitle), nameof(ResultRarity))]
    private DropResult? lastResult;

    public bool HasResult => LastResult is not null;
    public Rarity ResultRarity => LastResult?.Item.Rarity ?? Rarity.MilSpec;
    public string ResultTitle => LastResult is null
        ? ""
        : (LastResult.StatTrak ? "StatTrak™ " : "") + LastResult.Item.FullName;
    public string ResultSubtitle => LastResult is null
        ? ""
        : $"{LastResult.Item.Rarity.DisplayName()} · {LastResult.Wear} · {LastResult.Float:0.0000}";

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenCaseAsync()
    {
        if (!_wallet.TrySpend(Price))
        {
            _log.LogWarning("Case {Case} not opened: not enough coins ({Balance} < {Price})",
                Model.Name, _wallet.Balance, Price);
            return;
        }

        _log.LogInformation("Opening case {Case} for {Price} coins", Model.Name, Price);

        LastResult = null; // hides the previous result
        IsOpening = true;

        // The outcome is decided up-front; the reel is just the presentation of it.
        var result = _drops.Roll(Model);
        var (reel, winnerIndex) = _drops.BuildReel(Model, result.Item);
        ReelItems = reel;
        IsSpinning = true;

        try
        {
            if (ReelPlayer is not null) await ReelPlayer(winnerIndex);
            else await Task.Delay(1500);
        }
        finally
        {
            IsSpinning = false;
            try
            {
                // the coins are spent, so the item is always kept (saved to the database + sync queue)
                await _inventory.AddAsync(result, Model.Name);
            }
            catch (Exception ex)
            {
                // still show the result screen even if the database failed
                _log.LogError(ex, "Could not save the drop {Item} from {Case}", result.Item.FullName, Model.Name);
            }
            _log.LogInformation("Case {Case} dropped {Item} ({Rarity}, {Wear}, StatTrak={StatTrak})",
                Model.Name, result.Item.FullName, result.Item.Rarity, result.Wear, result.StatTrak);
            LastResult = result;
            IsOpening = false;
        }
    }

    [RelayCommand]
    private void DismissResult() => LastResult = null;

    // Can't leave mid-spin: the coins are already spent and the drop would be lost.
    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close() => _close();

    private bool CanClose() => !IsOpening;

    private void OnWalletChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Balance));
        OnPropertyChanged(nameof(CanAfford));
        OnPropertyChanged(nameof(CanOpen));
        OnPropertyChanged(nameof(Hint));
        OpenCaseCommand.NotifyCanExecuteChanged();
    }

    public void Dispose() => _wallet.PropertyChanged -= OnWalletChanged;
}

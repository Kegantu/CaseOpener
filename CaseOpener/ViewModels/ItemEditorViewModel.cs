using CaseOpener.Models;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CaseOpener.ViewModels;

/// <summary>
/// Form for adding a new inventory item or editing an existing one.
/// When editing, only the nickname and the private note can change (the skin itself is fixed).
/// </summary>
public sealed partial class ItemEditorViewModel : ObservableObject
{
    private static readonly Rarity[] RarityValues = Enum.GetValues<Rarity>();

    private readonly IInventoryService _inventory;
    private readonly IDialogService _dialogs;
    private readonly InventoryItem? _existing;
    private readonly Action _close;
    private readonly ILogger _log;
    private readonly IAccessGuard _guard;
    private readonly ISessionService _session;

    public ItemEditorViewModel(IInventoryService inventory, IDialogService dialogs, IAccessGuard guard,
        ISessionService session, ILogger log, InventoryItem? existing, Action close)
    {
        _log = log;
        _guard = guard;
        _session = session;
        _inventory = inventory;
        _dialogs = dialogs;
        _existing = existing;
        _close = close;

        if (existing is null)
        {
            selectedWearIndex = 2; // Field-Tested
        }
        else
        {
            weapon = existing.Item.Weapon;
            finish = existing.Item.Finish;
            selectedRarityIndex = Array.IndexOf(RarityValues, existing.Rarity);
            selectedWearIndex = Math.Max(0, WearInfo.Names.ToList().IndexOf(existing.Wear));
            statTrak = existing.StatTrak;
            nickname = existing.Nickname;
            privateNote = existing.PrivateNote;
        }
    }

    public bool IsNew => _existing is null;
    public bool IsEditing => _existing is not null;

    /// <summary>Deleting without payout is for administrators (players sell instead).</summary>
    public bool CanDelete => IsEditing && _session.IsInRole(UserRole.Administrator);
    public string Title => IsNew ? "Add item" : "Edit item";
    public string SaveText => IsNew ? "Add to inventory" : "Save changes";

    public IReadOnlyList<string> RarityNames { get; } = RarityValues.Select(r => r.DisplayName()).ToList();
    public IReadOnlyList<string> WearNames => WearInfo.Names;

    [ObservableProperty] private string weapon = string.Empty;
    [ObservableProperty] private string finish = string.Empty;
    [ObservableProperty] private int selectedRarityIndex;
    [ObservableProperty] private int selectedWearIndex;
    [ObservableProperty] private bool statTrak;
    [ObservableProperty] private string nickname = string.Empty;
    [ObservableProperty] private string privateNote = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string error = string.Empty;

    public bool HasError => !string.IsNullOrEmpty(Error);

    [RelayCommand]
    private async Task SaveAsync()
    {
        Error = string.Empty;

        try
        {
            if (_existing is null)
            {
                if (!await _guard.RequireAsync(UserRole.Administrator, "Add item")) return;

                if (string.IsNullOrWhiteSpace(Weapon) || string.IsNullOrWhiteSpace(Finish))
                {
                    Error = "Weapon and finish are required.";
                    _log.LogDebug("Editor validation failed: weapon/finish empty");
                    return;
                }

                var rarity = RarityValues[Math.Clamp(SelectedRarityIndex, 0, RarityValues.Length - 1)];
                var wear = WearInfo.Names[Math.Clamp(SelectedWearIndex, 0, WearInfo.Names.Count - 1)];

                await _inventory.AddCustomAsync(
                    new SkinItem(Weapon.Trim(), Finish.Trim(), rarity),
                    wear, WearInfo.TypicalFloat(wear), StatTrak,
                    Nickname.Trim(), PrivateNote);
            }
            else
            {
                await _inventory.UpdateAsync(_existing with
                {
                    Nickname = Nickname.Trim(),
                    PrivateNote = PrivateNote
                });
            }

            _close();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not save item in the editor (new: {IsNew})", IsNew);
            Error = $"Could not save: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_existing is null) return;
        if (!await _guard.RequireAsync(UserRole.Administrator, "Delete item")) return;

        var ok = await _dialogs.ConfirmAsync(
            "Delete this item?",
            $"{_existing.DisplayName} will be removed from your inventory. You get no coins for it.",
            "Delete", "Cancel");
        if (!ok) return;

        try
        {
            await _inventory.RemoveAsync(_existing.Id);
            _close();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not delete item {Id}", _existing.Id);
            Error = $"Could not delete: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Cancel() => _close();
}

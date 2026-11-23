using CommunityToolkit.Mvvm.ComponentModel;

namespace CaseOpener.Services;

public interface IWalletService : System.ComponentModel.INotifyPropertyChanged
{
    int Balance { get; }
    bool TrySpend(int amount);
    void Add(int amount);
}

/// <summary>
/// The coin balance. Saved in Preferences so it matches the inventory stored in the database
/// (otherwise selling items and restarting would reset the coins).
/// </summary>
public sealed partial class WalletService : ObservableObject, IWalletService
{
    private const string PreferenceKey = "wallet.balance";

    [ObservableProperty]
    private int balance = Preferences.Get(PreferenceKey, 5000);

    partial void OnBalanceChanged(int value) => Preferences.Set(PreferenceKey, value);

    public bool TrySpend(int amount)
    {
        if (amount < 0 || amount > Balance) return false;
        Balance -= amount;
        return true;
    }

    public void Add(int amount) => Balance += amount;
}

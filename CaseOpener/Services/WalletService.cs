using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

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

    private readonly ILogger<WalletService> _log;

    public WalletService(ILogger<WalletService> log) => _log = log;

    [ObservableProperty]
    private int balance = Preferences.Get(PreferenceKey, 5000);

    partial void OnBalanceChanged(int value) => Preferences.Set(PreferenceKey, value);

    public bool TrySpend(int amount)
    {
        if (amount < 0 || amount > Balance)
        {
            _log.LogWarning("Payment of {Amount} refused, balance is {Balance}", amount, Balance);
            return false;
        }
        Balance -= amount;
        _log.LogDebug("Spent {Amount}, balance {Balance}", amount, Balance);
        return true;
    }

    public void Add(int amount)
    {
        Balance += amount;
        _log.LogDebug("Received {Amount}, balance {Balance}", amount, Balance);
    }
}

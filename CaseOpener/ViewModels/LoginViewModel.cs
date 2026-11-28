using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CaseOpener.ViewModels;

public sealed partial class LoginViewModel : ObservableObject
{
    private readonly IAuthService _auth;

    public LoginViewModel(IAuthService auth) => _auth = auth;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BiometricText))]
    private bool canUseBiometrics;

    public string BiometricText => "Sign in with fingerprint / face";

    private bool _prompted;

    /// <summary>Run when the screen appears: offers biometrics and asks for them straight away the first time.</summary>
    [RelayCommand]
    private async Task InitializeAsync()
    {
        CanUseBiometrics = await _auth.CanSignInWithBiometricsAsync();
        if (CanUseBiometrics && !_prompted)
        {
            _prompted = true;
            await SignInWithBiometricsAsync();
        }
    }

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInWithBiometricsAsync()
    {
        Error = string.Empty;
        IsBusy = true;
        try
        {
            var result = await _auth.LoginWithBiometricsAsync();
            if (!result.Success) Error = result.Error ?? "Biometric sign-in failed.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [ObservableProperty]
    private string login = string.Empty;

    [ObservableProperty]
    private string password = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string error = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand), nameof(SignInWithBiometricsCommand))]
    private bool isBusy;

    public bool HasError => !string.IsNullOrEmpty(Error);
    public string ButtonText => IsBusy ? "Signing in…" : "Sign in";

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInAsync()
    {
        Error = string.Empty;
        IsBusy = true;
        try
        {
            var result = await _auth.LoginAsync(Login, Password);
            if (result.Success)
                Password = string.Empty;   // the navigator closes this screen when the session changes
            else
                Error = result.Error ?? "Sign-in failed.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanSignIn() => !IsBusy;

    /// <summary>Demo helper (the accounts are stubs): fills the form so the lab can be tried quickly.</summary>
    [RelayCommand]
    private void FillDemo(string role)
    {
        Login = role == "admin" ? "admin" : "player";
        Password = role == "admin" ? "admin123" : "player123";
        Error = string.Empty;
    }
}

using CaseOpener.Models;
using CaseOpener.Security;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CaseOpener.Services;

/// <summary>
/// Who is signed in right now and in which role. A singleton: every ViewModel asks it
/// (for binding to IsVisible, and for the check inside commands).
/// </summary>
public interface ISessionService : System.ComponentModel.INotifyPropertyChanged
{
    bool IsAuthenticated { get; }
    SessionUser? CurrentUser { get; }
    UserRole? CurrentRole { get; }

    /// <summary>"Player One · Player"</summary>
    string UserText { get; }

    bool IsInRole(UserRole role);

    void SignIn(SessionUser user);
    void SignOut();

    /// <summary>Raised after every sign-in and sign-out (can arrive on any thread).</summary>
    event EventHandler? SessionChanged;
}

public sealed partial class SessionService : ObservableObject, ISessionService
{
    public event EventHandler? SessionChanged;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAuthenticated), nameof(CurrentRole), nameof(UserText))]
    private SessionUser? currentUser;

    public bool IsAuthenticated => CurrentUser is { IsExpired: false };
    public UserRole? CurrentRole => IsAuthenticated ? CurrentUser!.Role : null;
    public string UserText => CurrentUser is null ? "Not signed in" : $"{CurrentUser.DisplayName} · {CurrentUser.Role.DisplayName()}";

    public bool IsInRole(UserRole role) => CurrentRole == role;

    public void SignIn(SessionUser user)
    {
        CurrentUser = user;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SignOut()
    {
        CurrentUser = null;
        SessionChanged?.Invoke(this, EventArgs.Empty);
    }
}

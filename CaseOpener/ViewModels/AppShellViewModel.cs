using CaseOpener.Models;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CaseOpener.ViewModels;

/// <summary>Drives which tabs the shell shows for the current role.</summary>
public sealed partial class AppShellViewModel : ObservableObject
{
    private readonly ISessionService _session;

    public AppShellViewModel(ISessionService session)
    {
        _session = session;
        _session.PropertyChanged += (_, _) =>
            MainThread.BeginInvokeOnMainThread(() => OnPropertyChanged(nameof(IsLogsTabVisible)));
    }

    /// <summary>The Logs tab exists for administrators only.</summary>
    public bool IsLogsTabVisible => _session.IsInRole(UserRole.Administrator);
}

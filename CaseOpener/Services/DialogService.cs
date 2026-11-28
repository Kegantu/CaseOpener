namespace CaseOpener.Services;

/// <summary>Lets ViewModels ask the user something without referencing any page.</summary>
public interface IDialogService
{
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);

    /// <summary>Shows a message with a single button.</summary>
    Task AlertAsync(string title, string message, string close = "OK");
}

public sealed class DialogService : IDialogService
{
    public async Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
    {
        var page = CurrentPage();
        if (page is null) return true; // no UI available: don't block the action

#pragma warning disable CS0618 // DisplayAlert is obsolete on .NET 10 in favour of DisplayAlertAsync; this builds on both
        return await page.DisplayAlert(title, message, accept, cancel);
#pragma warning restore CS0618
    }

    // The topmost modal page (the login screen) if there is one, otherwise the shell.
    private static Page? CurrentPage() =>
        Shell.Current?.Navigation.ModalStack.LastOrDefault() ?? (Page?)Shell.Current;

    public async Task AlertAsync(string title, string message, string close = "OK")
    {
        var page = CurrentPage();
        if (page is null) return;

#pragma warning disable CS0618
        await page.DisplayAlert(title, message, close);
#pragma warning restore CS0618
    }
}

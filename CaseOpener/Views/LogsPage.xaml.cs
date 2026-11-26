using CaseOpener.ViewModels;
using Microsoft.Extensions.Logging;

namespace CaseOpener.Views;

public partial class LogsPage : ContentPage
{
    private readonly ILogger<LogsPage> _log;

    public LogsPage(LogsViewModel viewModel, ILogger<LogsPage> log)
    {
        InitializeComponent();
        _log = log;
        BindingContext = viewModel;
    }

    // Shell keeps the tabs alive, so re-read the files every time this one is shown.
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _log.LogDebug("LogsPage appearing");
        if (BindingContext is LogsViewModel vm) vm.LoadCommand.Execute(null);
    }
}

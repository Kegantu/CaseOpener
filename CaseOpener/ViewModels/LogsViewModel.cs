using System.Collections.ObjectModel;
using CaseOpener.Logging;
using CaseOpener.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace CaseOpener.ViewModels;

/// <summary>A chip on the Logs screen: shows entries at this level or higher.</summary>
public sealed partial class LogFilterViewModel : ObservableObject
{
    public LogFilterViewModel(string label, LogLevel minimum)
    {
        Label = label;
        Minimum = minimum;
    }

    public string Label { get; }
    public LogLevel Minimum { get; }

    [ObservableProperty]
    private bool isSelected;
}

public sealed partial class LogsViewModel : ObservableObject
{
    private readonly ILogFileReader _reader;
    private readonly IDialogService _dialogs;
    private readonly ILogger<LogsViewModel> _log;
    private IReadOnlyList<LogEntry> _all = Array.Empty<LogEntry>();

    public LogsViewModel(ILogFileReader reader, IDialogService dialogs, ILogger<LogsViewModel> log)
    {
        _reader = reader;
        _dialogs = dialogs;
        _log = log;

        Filters = new ObservableCollection<LogFilterViewModel>
        {
            new("All", LogLevel.Trace) { IsSelected = true },
            new("Info+", LogLevel.Information),
            new("Warnings+", LogLevel.Warning),
            new("Errors", LogLevel.Error)
        };
    }

    public ObservableCollection<LogFilterViewModel> Filters { get; }

    [ObservableProperty]
    private ObservableCollection<LogEntry> entries = new();

    [ObservableProperty]
    private string summary = string.Empty;

    public string FolderText => $"Files: {_reader.Directory}";
    public bool IsEmpty => Entries.Count == 0;

    /// <summary>Reads the log files again (run when the tab is shown and by the Refresh button).</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            _all = await _reader.ReadAsync();
            Apply();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Could not read the log files");
            Summary = "Could not read the log files.";
        }
    }

    [RelayCommand]
    private void SelectFilter(LogFilterViewModel chip)
    {
        foreach (var f in Filters) f.IsSelected = ReferenceEquals(f, chip);
        Apply();
    }

    /// <summary>Full text of an entry (message + exception stack trace).</summary>
    [RelayCommand]
    private Task ShowDetailsAsync(LogEntry entry) =>
        _dialogs.AlertAsync(
            $"{entry.LevelText} · {entry.TimeText}",
            $"{entry.Source}\n\n{entry.Message}" + (entry.HasDetails ? $"\n\n{entry.Details}" : ""),
            "Close");

    private void Apply()
    {
        var minimum = Filters.FirstOrDefault(f => f.IsSelected)?.Minimum ?? LogLevel.Trace;
        Entries = new ObservableCollection<LogEntry>(_all.Where(e => e.Level >= minimum));

        var errors = _all.Count(e => e.Level >= LogLevel.Error);
        var warnings = _all.Count(e => e.Level == LogLevel.Warning);
        Summary = $"{Entries.Count} shown · {_all.Count} read · {warnings} warning(s) · {errors} error(s)";
        OnPropertyChanged(nameof(IsEmpty));
    }
}

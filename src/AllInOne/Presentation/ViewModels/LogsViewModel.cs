using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Infrastructure.Logging;
using Microsoft.Extensions.Logging;

namespace AllInOne.Presentation.ViewModels;

public partial class LogsViewModel : ObservableObject
{
    private readonly FileLogService _logService;
    private readonly ILogger<LogsViewModel> _logger;
    private List<LogEntry> _allEntries = [];

    [ObservableProperty]
    private string _selectedLevel = "All";

    [ObservableProperty]
    private int _entryCount;

    public ObservableCollection<LogEntry> Entries { get; } = [];
    public string[] Levels { get; } = ["All", "INFO", "WARNING", "ERROR", "SUCCESS", "DEBUG"];

    public LogsViewModel(FileLogService logService, ILogger<LogsViewModel> logger)
    {
        _logService = logService;
        _logger = logger;
    }

    [RelayCommand]
    private void LoadLogs()
    {
        _allEntries = _logService.GetRecentEntries(500);
        ApplyFilter();
    }

    [RelayCommand]
    private void Refresh()
    {
        LoadLogs();
    }

    [RelayCommand]
    private void ClearDisplay()
    {
        Entries.Clear();
        EntryCount = 0;
    }

    partial void OnSelectedLevelChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        Entries.Clear();
        var filtered = SelectedLevel == "All"
            ? _allEntries
            : _allEntries.Where(e => e.Level.Equals(SelectedLevel, StringComparison.OrdinalIgnoreCase));

        foreach (var entry in filtered)
            Entries.Add(entry);

        EntryCount = Entries.Count;
    }
}

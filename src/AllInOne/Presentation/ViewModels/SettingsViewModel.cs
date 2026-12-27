using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Application.Services;
using AllInOne.Presentation.Themes;
using Microsoft.Win32;

namespace AllInOne.Presentation.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;

    [ObservableProperty]
    private string _downloadDirectory = "";

    [ObservableProperty]
    private int _maxConcurrentDownloads = 3;

    [ObservableProperty]
    private int _retryCount = 2;

    [ObservableProperty]
    private int _timeoutSeconds = 300;

    [ObservableProperty]
    private string _catalogUrl = "";

    [ObservableProperty]
    private bool _darkMode;

    [ObservableProperty]
    private string _logLevel = "Information";

    [ObservableProperty]
    private string _proxyAddress = "";

    [ObservableProperty]
    private bool _proxyEnabled;

    [ObservableProperty]
    private int _updateCheckIntervalHours = 24;

    [ObservableProperty]
    private bool _silentAutoInstall = true;

    [ObservableProperty]
    private string _statusMessage = "";

    public string[] LogLevels { get; } = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];

    public SettingsViewModel(ISettingsService settings)
    {
        _settings = settings;
        LoadFromSettings();
    }

    private void LoadFromSettings()
    {
        var s = _settings.Current;
        DownloadDirectory = s.DownloadDirectory;
        MaxConcurrentDownloads = s.MaxConcurrentDownloads;
        RetryCount = s.RetryCount;
        TimeoutSeconds = s.TimeoutSeconds;
        CatalogUrl = s.CatalogUrl;
        DarkMode = s.DarkMode;
        LogLevel = s.LogLevel;
        ProxyAddress = s.ProxyAddress;
        ProxyEnabled = s.ProxyEnabled;
        UpdateCheckIntervalHours = s.UpdateCheckIntervalHours;
        SilentAutoInstall = s.SilentAutoInstall;
    }

    partial void OnDarkModeChanged(bool value)
    {
        ThemeManager.ApplyTheme(value);
        Save();
    }

    [RelayCommand]
    private void BrowseDownloadDirectory()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select download directory",
            FolderName = DownloadDirectory
        };

        if (dialog.ShowDialog() == true)
        {
            DownloadDirectory = dialog.FolderName;
            Save();
        }
    }

    [RelayCommand]
    private void Save()
    {
        _settings.Update(s =>
        {
            s.DownloadDirectory = DownloadDirectory;
            s.MaxConcurrentDownloads = MaxConcurrentDownloads;
            s.RetryCount = RetryCount;
            s.TimeoutSeconds = TimeoutSeconds;
            s.CatalogUrl = CatalogUrl;
            s.DarkMode = DarkMode;
            s.LogLevel = LogLevel;
            s.ProxyAddress = ProxyAddress;
            s.ProxyEnabled = ProxyEnabled;
            s.UpdateCheckIntervalHours = UpdateCheckIntervalHours;
            s.SilentAutoInstall = SilentAutoInstall;
        });

        ThemeManager.ApplyTheme(DarkMode);
        StatusMessage = "Settings saved";
        _ = ClearStatusAfterDelay();
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        var defaults = new Domain.Settings.AppSettings();
        DownloadDirectory = defaults.DownloadDirectory;
        MaxConcurrentDownloads = defaults.MaxConcurrentDownloads;
        RetryCount = defaults.RetryCount;
        TimeoutSeconds = defaults.TimeoutSeconds;
        CatalogUrl = defaults.CatalogUrl;
        DarkMode = defaults.DarkMode;
        LogLevel = defaults.LogLevel;
        ProxyAddress = defaults.ProxyAddress;
        ProxyEnabled = defaults.ProxyEnabled;
        UpdateCheckIntervalHours = defaults.UpdateCheckIntervalHours;
        SilentAutoInstall = defaults.SilentAutoInstall;

        Save();
        StatusMessage = "Defaults restored";
    }

    private async Task ClearStatusAfterDelay()
    {
        await Task.Delay(3000);
        StatusMessage = "";
    }
}

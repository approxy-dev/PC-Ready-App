using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Application.DTOs;
using AllInOne.Domain.Catalog;
using AllInOne.Infrastructure.Catalog;
using AllInOne.Infrastructure.Windows;
using AllInOne.Presentation.Navigation;
using Microsoft.Extensions.Logging;

namespace AllInOne.Presentation.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    private readonly SystemInfoService _systemInfo;
    private readonly CatalogLoader _catalogLoader;
    private readonly InstalledAppDetector _detector;
    private readonly WinGetService _winGet;
    private readonly INavigationService _navigation;
    private readonly ILogger<DashboardViewModel> _logger;

    [ObservableProperty]
    private string _windowsVersion = "Loading...";

    [ObservableProperty]
    private string _architecture = "";

    [ObservableProperty]
    private string _processorName = "";

    [ObservableProperty]
    private string _totalMemoryGB = "";

    [ObservableProperty]
    private string _freeDiskGB = "";

    [ObservableProperty]
    private string _computerName = "";

    [ObservableProperty]
    private string _userName = "";

    [ObservableProperty]
    private bool _isAdministrator;

    [ObservableProperty]
    private string _systemStatus = "Initializing...";

    [ObservableProperty]
    private int _installedApplicationCount;

    [ObservableProperty]
    private int _availableApplicationCount;

    [ObservableProperty]
    private int _pendingInstallations;

    [ObservableProperty]
    private int _availableUpdates;

    [ObservableProperty]
    private string _currentProfile = "None";

    [ObservableProperty]
    private bool _isWinGetAvailable;

    public DashboardViewModel(SystemInfoService systemInfo, CatalogLoader catalogLoader,
        InstalledAppDetector detector, WinGetService winGet, INavigationService navigation,
        ILogger<DashboardViewModel> logger)
    {
        _systemInfo = systemInfo;
        _catalogLoader = catalogLoader;
        _detector = detector;
        _winGet = winGet;
        _navigation = navigation;
        _logger = logger;
    }

    [RelayCommand]
    private async Task LoadSystemInfoAsync()
    {
        _logger.LogInformation("Loading system information");
        try
        {
            var info = _systemInfo.GetSystemInfo();

            WindowsVersion = info.WindowsVersion;
            Architecture = info.Architecture;
            ProcessorName = info.ProcessorName;
            TotalMemoryGB = $"{info.TotalMemoryGB} GB";
            FreeDiskGB = $"{info.FreeDiskGB} GB";
            ComputerName = info.ComputerName;
            UserName = info.UserName;
            IsAdministrator = info.IsAdministrator;

            SystemStatus = "System Ready";
            _logger.LogInformation("System info loaded: {Version} {Arch}", info.WindowsVersion, info.Architecture);

            // Check WinGet availability
            IsWinGetAvailable = _winGet.IsAvailable();

            // Load catalog info for dashboard stats
            try
            {
                var catalog = _catalogLoader.Load();
                var allApps = catalog.GetAllApps();
                AvailableApplicationCount = catalog.TotalAppCount;

                // Detect installed apps from catalog
                await _detector.DetectInstalledAppsAsync(allApps);
                InstalledApplicationCount = allApps.Count(a => a.Status == InstallStatus.Installed);
                AvailableUpdates = allApps.Count(a => a.Status == InstallStatus.UpdateAvailable);
                PendingInstallations = AvailableApplicationCount - InstalledApplicationCount;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load catalog for dashboard stats");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load system information");
            SystemStatus = "Error loading system info";
        }
    }

    [RelayCommand]
    private void NavigateToApplications()
    {
        _navigation.NavigateTo<ApplicationsViewModel>();
    }

    [RelayCommand]
    private void NavigateToProfiles()
    {
        _navigation.NavigateTo<ProfilesViewModel>();
    }

    [RelayCommand]
    private void NavigateToQueue()
    {
        _navigation.NavigateTo<InstallationQueueViewModel>();
    }

    [RelayCommand]
    private void ScanSystem()
    {
        SystemStatus = "Scanning installed applications...";
        _detector.ClearCache();
        _ = LoadSystemInfoAsync();
    }

    [RelayCommand]
    private void ClearDetectionCache()
    {
        _detector.ClearCache();
        SystemStatus = "Cache cleared — next scan will be fresh per-machine.";
        _logger.LogInformation("User cleared detection cache for fresh per-machine scan");
    }
}

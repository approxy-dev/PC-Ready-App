using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Domain.Catalog;
using AllInOne.Infrastructure.Catalog;
using AllInOne.Infrastructure.Installation;
using AllInOne.Infrastructure.Windows;
using AllInOne.Presentation.Navigation;
using Microsoft.Extensions.Logging;

namespace AllInOne.Presentation.ViewModels;

public sealed class CategoryItem
{
    public string Name { get; init; } = "";
    public int Count { get; init; }
    public override string ToString() => Name;
}

public sealed partial class ApplicationsViewModel : ObservableObject, IDisposable
{
    private readonly CatalogLoader _catalogLoader;
    private readonly InstalledAppDetector _detector;
    private readonly InstallationQueue _queue;
    private readonly INavigationService _navigation;
    private readonly ILogger<ApplicationsViewModel> _logger;
    private readonly WingetSearchService? _wingetSearch;
    private AppCatalogManifest _manifest = new();
    private List<AppCatalogEntry> _allApps = [];
    private List<AppCatalogEntry> _wingetSearchResults = [];

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private CategoryItem _selectedCategory = null!;

    [ObservableProperty]
    private string _statusFilter = "All";

    [ObservableProperty]
    private int _totalApps;

    [ObservableProperty]
    private int _selectedCount;

    [ObservableProperty]
    private int _loadedAppCount;

    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private bool _isDetecting;

    [ObservableProperty]
    private string _detectionStatus = "";

    [ObservableProperty]
    private bool _isWingetSearching;

    [ObservableProperty]
    private string _wingetSearchStatus = "";

    [ObservableProperty]
    private bool _hasWingetResults;

    public ObservableCollection<CategoryItem> Categories { get; } = [];
    public ObservableCollection<AppCatalogEntry> FilteredApps { get; } = [];
    public ObservableCollection<AppCatalogEntry> WingetSearchResults { get; } = [];

    public string[] StatusFilters { get; } = ["All", "Available", "Installed", "Updates"];

    public ApplicationsViewModel(CatalogLoader catalogLoader, InstalledAppDetector detector,
        InstallationQueue queue, INavigationService navigation, ILogger<ApplicationsViewModel> logger,
        WingetSearchService? wingetSearch = null)
    {
        _catalogLoader = catalogLoader;
        _detector = detector;
        _queue = queue;
        _navigation = navigation;
        _logger = logger;
        _wingetSearch = wingetSearch;

        _queue.QueueCompleted += OnQueueCompleted;
    }

    private void OnQueueCompleted()
    {
        _logger.LogInformation("Queue completed — clearing detection cache for next scan");
        _detector.ClearCache();
    }

    [RelayCommand]
    private async Task LoadCatalogAsync()
    {
        _logger.LogInformation("Loading application catalog");
        IsLoading = true;

        try
        {
            _manifest = _catalogLoader.Load();
            _allApps = _manifest.GetAllApps();

            Categories.Clear();
            Categories.Add(new CategoryItem { Name = "All", Count = _allApps.Count });
            foreach (var cat in _manifest.Categories.OrderBy(k => k.Key))
                Categories.Add(new CategoryItem { Name = cat.Key, Count = cat.Value.Count });

            TotalApps = _allApps.Count;
            SelectedCategory = Categories[0];
            ApplyFilters();

            _logger.LogInformation("Catalog loaded: {Count} applications in {Categories} categories",
                TotalApps, _manifest.Categories.Count);

            await DetectInstalledAppsAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load catalog");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task DetectInstalledAppsAsync(bool forceRefresh = false)
    {
        if (_detector.HasCache && !forceRefresh)
        {
            _logger.LogInformation("Using cached in-memory detection results (per-process, not persisted across PCs)");
            foreach (var app in _allApps)
                app.Status = _detector.GetCachedStatus(app.Id) ? InstallStatus.Installed : InstallStatus.NotInstalled;

            UpdateInstalledCategory();
            ApplyFilters();
            return;
        }
        if (forceRefresh)
        {
            _logger.LogInformation("Force refresh requested — clearing cache for fresh per-machine detection");
            _detector.ClearCache();
        }

        IsDetecting = true;
        DetectionStatus = "Detecting installed applications...";

        try
        {
            var progress = new Progress<int>(count =>
            {
                DetectionStatus = $"Checking {count}/{_allApps.Count}...";
            });

            await _detector.DetectInstalledAppsAsync(_allApps, progress);

            var installedCount = _allApps.Count(a => a.Status == InstallStatus.Installed);
            DetectionStatus = $"Detected {installedCount} installed applications";

            UpdateInstalledCategory();
            ApplyFilters();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to detect installed applications");
            DetectionStatus = "Detection failed";
        }
        finally
        {
            IsDetecting = false;
        }
    }

    private void UpdateInstalledCategory()
    {
        var installedCount = _allApps.Count(a => a.Status == InstallStatus.Installed);
        var existing = Categories.FirstOrDefault(c => c.Name == "Installed");
        if (existing is not null)
        {
            var idx = Categories.IndexOf(existing);
            Categories[idx] = new CategoryItem { Name = "Installed", Count = installedCount };
            if (SelectedCategory?.Name == "Installed")
                SelectedCategory = Categories[idx];
        }
        else
        {
            Categories.Insert(1, new CategoryItem { Name = "Installed", Count = installedCount });
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilters();
    partial void OnSelectedCategoryChanged(CategoryItem value) => ApplyFilters();
    partial void OnStatusFilterChanged(string value) => ApplyFilters();

    [RelayCommand]
    private async Task SearchWingetAsync()
    {
        if (_wingetSearch is null)
        {
            WingetSearchStatus = "Winget search not available";
            return;
        }
        var query = SearchText?.Trim();
        if (string.IsNullOrWhiteSpace(query) || query.Length < 2)
        {
            WingetSearchStatus = "Enter at least 2 characters to search winget";
            return;
        }

        IsWingetSearching = true;
        WingetSearchStatus = $"Searching winget for '{query}'...";
        WingetSearchResults.Clear();
        _wingetSearchResults.Clear();
        HasWingetResults = false;

        try
        {
            var results = await _wingetSearch.SearchAsync(query, 30);
            // Filter out ids already in static catalog
            var existingIds = new HashSet<string>(_allApps.Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            var newResults = results.Where(r => !existingIds.Contains(r.Id)).ToList();

            // Detect installed status for search results
            try
            {
                var installed = await _detector.GetInstalledPackagesAsync();
                foreach (var app in newResults)
                    app.Status = InstalledAppDetector.IsAppInstalled(app.Id, app.Name, installed) ? InstallStatus.Installed : InstallStatus.NotInstalled;
            }
            catch { }

            _wingetSearchResults = newResults;
            foreach (var r in newResults) WingetSearchResults.Add(r);

            HasWingetResults = newResults.Count > 0;
            WingetSearchStatus = newResults.Count > 0
                ? $"Found {newResults.Count} additional packages in winget repository"
                : $"No additional results in winget for '{query}' (static catalog covers it)";

            if (newResults.Count > 0)
            {
                // Add dynamic category if not exists
                if (!Categories.Any(c => c.Name == "Winget Search"))
                    Categories.Add(new CategoryItem { Name = "Winget Search", Count = newResults.Count });
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Winget search failed");
            WingetSearchStatus = $"Search failed: {ex.Message}";
        }
        finally
        {
            IsWingetSearching = false;
        }
    }

    [RelayCommand]
    private void ClearWingetSearch()
    {
        WingetSearchResults.Clear();
        _wingetSearchResults.Clear();
        HasWingetResults = false;
        WingetSearchStatus = "";
        var cat = Categories.FirstOrDefault(c => c.Name == "Winget Search");
        if (cat != null) Categories.Remove(cat);
        if (SelectedCategory?.Name == "Winget Search") SelectedCategory = Categories.FirstOrDefault(c => c.Name == "All") ?? Categories[0];
    }

    [RelayCommand]
    private void ToggleWingetSelection(AppCatalogEntry app)
    {
        if (app.Status == InstallStatus.Installed) return;
        app.IsSelected = !app.IsSelected;
        // SelectedCount includes winget search selections?
        UpdateSelectedCount();
        // Also update badge counts?
        OnPropertyChanged(nameof(SelectedCount));
    }

    [RelayCommand]
    private void InstallWingetSelected()
    {
        var selected = WingetSearchResults.Where(a => a.IsSelected && a.Status != InstallStatus.Installed).ToList();
        if (selected.Count == 0)
            selected = _wingetSearchResults.Where(a => a.IsSelected && a.Status != InstallStatus.Installed).ToList();
        if (selected.Count == 0) return;

        _logger.LogInformation("Adding {Count} winget search apps to queue", selected.Count);
        _queue.AddRange(selected.Select(app => (
            Id: app.Id,
            Name: app.Name,
            Category: app.Category,
            DownloadUrl: app.DownloadUrl,
            InstallerArgs: app.InstallerArgs,
            ExpectedHash: app.ExpectedHash,
            InstallerType: InstallerType.WinGet,
            RequiresElevation: app.RequiresElevation
        )));
        foreach (var a in selected) a.IsSelected = false;
        UpdateSelectedCount();
        _navigation.NavigateTo<InstallationQueueViewModel>();
    }

    private void ApplyFilters()
    {
        // Handle virtual Winget Search category
        if (SelectedCategory is not null && SelectedCategory.Name == "Winget Search")
        {
            FilteredApps.Clear();
            foreach (var app in WingetSearchResults)
            {
                if (!string.IsNullOrWhiteSpace(SearchText))
                {
                    var s = SearchText.Trim();
                    if (!app.Name.Contains(s, StringComparison.OrdinalIgnoreCase) && !app.Id.Contains(s, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                if (StatusFilter == "Installed" && app.Status != InstallStatus.Installed) continue;
                if (StatusFilter == "Available" && app.Status == InstallStatus.Installed) continue;
                if (StatusFilter == "Updates" && app.Status != InstallStatus.UpdateAvailable) continue;
                FilteredApps.Add(app);
            }
            LoadedAppCount = FilteredApps.Count;
            UpdateSelectedCount();
            return;
        }

        var query = _allApps.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.Trim();
            query = query.Where(a =>
                a.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                a.Id.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                a.Publisher.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        if (SelectedCategory is not null && SelectedCategory.Name != "All")
        {
            if (SelectedCategory.Name == "Installed")
                query = query.Where(a => a.Status == InstallStatus.Installed);
            else if (SelectedCategory.Name != "Winget Search")
                query = query.Where(a => a.Category == SelectedCategory.Name);
        }

        if (StatusFilter == "Installed")
            query = query.Where(a => a.Status == InstallStatus.Installed);
        else if (StatusFilter == "Available")
            query = query.Where(a => a.Status == InstallStatus.NotInstalled || a.Status == InstallStatus.Unknown);
        else if (StatusFilter == "Updates")
            query = query.Where(a => a.Status == InstallStatus.UpdateAvailable);

        FilteredApps.Clear();
        foreach (var app in query)
            FilteredApps.Add(app);

        LoadedAppCount = FilteredApps.Count;
        UpdateSelectedCount();
    }

    private void UpdateSelectedCount()
    {
        var staticSel = _allApps.Count(a => a.IsSelected);
        var wingetSel = WingetSearchResults.Count(a => a.IsSelected);
        SelectedCount = staticSel + wingetSel;
    }

    [RelayCommand]
    private async Task RefreshDetectionAsync()
    {
        _logger.LogInformation("User requested fresh detection — rescanning per-machine installed apps");
        await DetectInstalledAppsAsync(forceRefresh: true);
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var app in FilteredApps)
            if (app.Status != InstallStatus.Installed)
                app.IsSelected = true;
        UpdateSelectedCount();
    }

    [RelayCommand]
    private void DeselectAll()
    {
        foreach (var app in FilteredApps)
            app.IsSelected = false;
        UpdateSelectedCount();
    }

    [RelayCommand]
    private void ToggleSelection(AppCatalogEntry app)
    {
        if (app.Status == InstallStatus.Installed) return;
        app.IsSelected = !app.IsSelected;
        UpdateSelectedCount();
    }

    [RelayCommand]
    private void InstallSelected()
    {
        var selectedStatic = _allApps.Where(a => a.IsSelected && a.Status != InstallStatus.Installed).ToList();
        var selectedWinget = WingetSearchResults.Where(a => a.IsSelected && a.Status != InstallStatus.Installed).ToList();
        var totalSelected = selectedStatic.Count + selectedWinget.Count;
        if (totalSelected == 0) return;

        _logger.LogInformation("Adding {Static} curated + {Winget} winget search apps to queue", selectedStatic.Count, selectedWinget.Count);

        if (selectedStatic.Count > 0)
        {
            _queue.AddRange(selectedStatic.Select(app => (
                Id: app.Id,
                Name: app.Name,
                Category: app.Category,
                DownloadUrl: app.DownloadUrl,
                InstallerArgs: app.InstallerArgs,
                ExpectedHash: app.ExpectedHash,
                InstallerType: app.Installer,
                RequiresElevation: app.RequiresElevation
            )));
            foreach (var app in selectedStatic) app.IsSelected = false;
        }
        if (selectedWinget.Count > 0)
        {
            _queue.AddRange(selectedWinget.Select(app => (
                Id: app.Id,
                Name: app.Name,
                Category: app.Category,
                DownloadUrl: app.DownloadUrl,
                InstallerArgs: app.InstallerArgs,
                ExpectedHash: app.ExpectedHash,
                InstallerType: InstallerType.WinGet,
                RequiresElevation: app.RequiresElevation
            )));
            foreach (var app in selectedWinget) app.IsSelected = false;
        }

        UpdateSelectedCount();
        _navigation.NavigateTo<InstallationQueueViewModel>();
    }

    public List<AppCatalogEntry> GetSelectedApps()
    {
        return _allApps.Where(a => a.IsSelected).ToList();
    }

    public List<string> GetSelectedAppIds()
    {
        return _allApps.Where(a => a.IsSelected).Select(a => a.Id).ToList();
    }

    public void Dispose()
    {
        _queue.QueueCompleted -= OnQueueCompleted;
    }
}

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Domain.Catalog;
using AllInOne.Domain.Profiles;
using AllInOne.Infrastructure.Catalog;
using AllInOne.Infrastructure.Installation;
using AllInOne.Infrastructure.Profiles;
using AllInOne.Infrastructure.Windows;
using AllInOne.Presentation.Navigation;
using Microsoft.Extensions.Logging;

namespace AllInOne.Presentation.ViewModels;

public partial class ProfilesViewModel : ObservableObject, IDisposable
{
    private readonly ProfileManager _profileManager;
    private readonly InstalledAppDetector _detector;
    private readonly CatalogLoader _catalogLoader;
    private readonly InstallationQueue _queue;
    private readonly INavigationService _navigation;
    private readonly ILogger<ProfilesViewModel> _logger;
    private Dictionary<string, AppCatalogEntry> _appMetaLookup = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _appNameLookup = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _profileLoadCts;

    [ObservableProperty]
    private Profile? _selectedProfile;

    [ObservableProperty]
    private int _totalProfiles;

    [ObservableProperty]
    private int _missingCount;

    [ObservableProperty]
    private int _installedCount;

    [ObservableProperty]
    private int _selectedCount;

    [ObservableProperty]
    private string _profileStatus = "";

    [ObservableProperty]
    private bool _isLoadingApps;

    [ObservableProperty]
    private string _newProfileName = "";

    [ObservableProperty]
    private string _createStatus = "";

    [ObservableProperty]
    private bool _isCreateAppPickerOpen;

    [ObservableProperty]
    private int _createSelectedCount;

    public ObservableCollection<Profile> Profiles { get; } = [];
    public ObservableCollection<ProfileAppInfo> ProfileApps { get; } = [];
    public ObservableCollection<ProfileAppInfo> CreateAppOptions { get; } = [];

    public ProfilesViewModel(ProfileManager profileManager, InstalledAppDetector detector,
        CatalogLoader catalogLoader, InstallationQueue queue,
        INavigationService navigation, ILogger<ProfilesViewModel> logger)
    {
        _profileManager = profileManager;
        _detector = detector;
        _catalogLoader = catalogLoader;
        _queue = queue;
        _navigation = navigation;
        _logger = logger;
        BuildAppLookup();
        ProfileApps.CollectionChanged += OnProfileAppsCollectionChanged;
        BuildCreateAppOptions();
    }

    private void BuildCreateAppOptions()
    {
        foreach (var app in _appMetaLookup.Values.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
        {
            var option = new ProfileAppInfo
            {
                AppId = app.Id,
                DisplayName = app.Name,
                Category = app.Category,
                IsInstalled = false,
                IsSelected = false
            };
            option.PropertyChanged += OnCreateOptionPropertyChanged;
            CreateAppOptions.Add(option);
        }
    }

    private void OnCreateOptionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProfileAppInfo.IsSelected))
            CreateSelectedCount = CreateAppOptions.Count(o => o.IsSelected);
    }

    partial void OnNewProfileNameChanged(string value)
    {
        if (!string.IsNullOrEmpty(CreateStatus))
            CreateStatus = "";
    }

    [RelayCommand]
    private void SelectAllCreateApps()
    {
        foreach (var option in CreateAppOptions)
            option.IsSelected = true;
    }

    [RelayCommand]
    private void DeselectAllCreateApps()
    {
        foreach (var option in CreateAppOptions)
            option.IsSelected = false;
    }

    private void BuildAppLookup()
    {
        try
        {
            var manifest = _catalogLoader.Load();
            foreach (var cat in manifest.Categories)
                foreach (var app in cat.Value)
                {
                    app.Category = cat.Key;
                    _appNameLookup.TryAdd(app.Id, app.Name);
                    _appMetaLookup.TryAdd(app.Id, app);
                }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to build app lookup for profiles");
        }
    }

    private void OnProfileAppsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null)
        {
            foreach (ProfileAppInfo item in e.NewItems)
                item.PropertyChanged += OnProfileAppPropertyChanged;
        }
        if (e.OldItems != null)
        {
            foreach (ProfileAppInfo item in e.OldItems)
                item.PropertyChanged -= OnProfileAppPropertyChanged;
        }
        UpdateCounts();
    }

    private void OnProfileAppPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProfileAppInfo.IsSelected))
            UpdateSelectedCount();
    }

    private void UpdateCounts()
    {
        InstalledCount = ProfileApps.Count(a => a.IsInstalled);
        MissingCount = ProfileApps.Count(a => !a.IsInstalled);
        SelectedCount = ProfileApps.Count(a => a.IsSelected && !a.IsInstalled);
        ProfileStatus = $"{InstalledCount} installed, {MissingCount} missing" + (SelectedCount > 0 ? $", {SelectedCount} selected" : "");
    }

    private void UpdateSelectedCount()
    {
        SelectedCount = ProfileApps.Count(a => a.IsSelected && !a.IsInstalled);
        ProfileStatus = $"{InstalledCount} installed, {MissingCount} missing" + (SelectedCount > 0 ? $", {SelectedCount} selected" : "");
    }

    [RelayCommand]
    private void LoadProfiles()
    {
        // Preserve previously selected profile by name if possible
        var prevName = SelectedProfile?.Name;
        Profiles.Clear();
        foreach (var profile in _profileManager.GetAllProfiles().OrderBy(p => p.Name))
            Profiles.Add(profile);
        TotalProfiles = Profiles.Count;

        if (prevName != null)
        {
            var match = Profiles.FirstOrDefault(p => p.Name == prevName);
            if (match != null)
            {
                SelectProfile(match);
                return;
            }
        }
        // If current SelectedProfile instance not in new list, clear or keep selection that still exists
        if (SelectedProfile != null && !Profiles.Any(p => p.Name == SelectedProfile.Name))
            SelectedProfile = null;
        // Re-trigger status if still selected
        if (SelectedProfile != null)
            _ = LoadProfileAppsAsync(SelectedProfile, CancellationToken.None);
    }

    [RelayCommand]
    private void SelectProfile(Profile? profile)
    {
        foreach (var p in Profiles)
            p.IsSelected = ReferenceEquals(p, profile);
        SelectedProfile = profile;
    }

    partial void OnSelectedProfileChanged(Profile? value)
    {
        _profileLoadCts?.Cancel();
        _profileLoadCts = new CancellationTokenSource();
        _ = LoadProfileAppsAsync(value, _profileLoadCts.Token);
    }

    private async Task LoadProfileAppsAsync(Profile? profile, CancellationToken ct)
    {
        // Unhook previous
        foreach (var existing in ProfileApps)
            existing.PropertyChanged -= OnProfileAppPropertyChanged;
        ProfileApps.Clear();
        MissingCount = 0;
        InstalledCount = 0;
        SelectedCount = 0;
        ProfileStatus = "";

        if (profile is null) return;

        IsLoadingApps = true;

        try
        {
            InstalledPackages? installed = null;
            try { installed = await _detector.GetInstalledPackagesAsync(); }
            catch { /* fall back to cache only */ }

            foreach (var appId in profile.AppIds)
            {
                if (ct.IsCancellationRequested) break;
                var displayName = _appNameLookup.TryGetValue(appId, out var name) ? name : appId;
                var cat = _appMetaLookup.TryGetValue(appId, out var meta) ? meta.Category : "Profile";

                bool isInstalled;
                if (installed is not null)
                    isInstalled = InstalledAppDetector.IsAppInstalled(appId, displayName, installed);
                else
                    isInstalled = await _detector.GetCachedStatusAsync(appId);

                var info = new ProfileAppInfo
                {
                    AppId = appId,
                    DisplayName = displayName,
                    Category = cat,
                    IsInstalled = isInstalled,
                    IsSelected = !isInstalled // pre-select all missing
                };
                info.PropertyChanged += OnProfileAppPropertyChanged;
                ProfileApps.Add(info);
            }

            UpdateCounts();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to check installation status for profile apps");
            ProfileStatus = "Could not detect installed status";
        }
        finally
        {
            IsLoadingApps = false;
        }
    }

    [RelayCommand]
    private void SelectAllProfileApps()
    {
        foreach (var app in ProfileApps)
            if (!app.IsInstalled)
                app.IsSelected = true;
        UpdateSelectedCount();
    }

    [RelayCommand]
    private void DeselectAllProfileApps()
    {
        foreach (var app in ProfileApps)
            app.IsSelected = false;
        UpdateSelectedCount();
    }

    [RelayCommand]
    private void ToggleProfileAppSelection(ProfileAppInfo? app)
    {
        if (app is null || app.IsInstalled) return;
        app.IsSelected = !app.IsSelected;
    }

    [RelayCommand]
    private void CreateNewProfile()
    {
        if (string.IsNullOrWhiteSpace(NewProfileName)) return;

        var profile = new Profile
        {
            Name = NewProfileName.Trim(),
            Description = "Custom profile",
            Created = DateTime.Now,
            AppIds = CreateAppOptions.Where(o => o.IsSelected).Select(o => o.AppId).ToList()
        };

        _profileManager.SaveProfile(profile);
        NewProfileName = "";
        CreateStatus = $"Profile \"{profile.Name}\" created";
        foreach (var option in CreateAppOptions)
            option.IsSelected = false;
        IsCreateAppPickerOpen = false;
        LoadProfiles();
        _logger.LogInformation("Created profile: {Name} with {Count} apps", profile.Name, profile.AppIds.Count);
    }

    [RelayCommand]
    private void DeleteProfile(Profile? profile)
    {
        if (profile is null || profile.IsBuiltin) return;

        _profileManager.DeleteProfile(profile.Name);
        SelectedProfile = null;
        LoadProfiles();
        _logger.LogInformation("Deleted profile: {Name}", profile.Name);
    }

    [RelayCommand]
    private void InstallSelectedApps()
    {
        if (SelectedProfile is null) return;

        var selected = ProfileApps.Where(a => a.IsSelected && !a.IsInstalled).ToList();
        if (selected.Count == 0) return;

        _logger.LogInformation("Adding {Count} selected apps from profile {Profile}", selected.Count, SelectedProfile.Name);

        foreach (var app in selected)
        {
            if (_appMetaLookup.TryGetValue(app.AppId, out var meta))
            {
                _queue.AddItem(app.AppId, app.DisplayName, meta.Category, meta.DownloadUrl, meta.InstallerArgs, meta.ExpectedHash, meta.Installer, meta.RequiresElevation);
            }
            else
            {
                _queue.AddItem(app.AppId, app.DisplayName, app.Category);
            }
        }

        _navigation.NavigateTo<InstallationQueueViewModel>();
    }

    [RelayCommand]
    private void InstallMissingApps()
    {
        // Backward compat: install all missing (or selected if selection diverges)
        if (SelectedProfile is null) return;

        // If user has changed selection, respect selection; otherwise install all missing
        var selected = ProfileApps.Where(a => a.IsSelected && !a.IsInstalled).ToList();
        List<ProfileAppInfo> toInstall;
        if (selected.Count == 0 || selected.Count == ProfileApps.Count(a => !a.IsInstalled))
            toInstall = ProfileApps.Where(a => !a.IsInstalled).ToList();
        else
            toInstall = selected;

        if (toInstall.Count == 0) return;

        _logger.LogInformation("Adding {Count} missing apps from profile {Profile}", toInstall.Count, SelectedProfile.Name);

        foreach (var app in toInstall)
        {
            if (_appMetaLookup.TryGetValue(app.AppId, out var meta))
                _queue.AddItem(app.AppId, app.DisplayName, meta.Category, meta.DownloadUrl, meta.InstallerArgs, meta.ExpectedHash, meta.Installer, meta.RequiresElevation);
            else
                _queue.AddItem(app.AppId, app.DisplayName, app.Category);
        }

        _navigation.NavigateTo<InstallationQueueViewModel>();
    }

    public void Dispose()
    {
        ProfileApps.CollectionChanged -= OnProfileAppsCollectionChanged;
        foreach (var app in ProfileApps)
            app.PropertyChanged -= OnProfileAppPropertyChanged;
        foreach (var option in CreateAppOptions)
            option.PropertyChanged -= OnCreateOptionPropertyChanged;
        _profileLoadCts?.Cancel();
        _profileLoadCts?.Dispose();
    }
}

public sealed partial class ProfileAppInfo : ObservableObject
{
    [ObservableProperty]
    private string _appId = "";
    [ObservableProperty]
    private string _displayName = "";
    [ObservableProperty]
    private string _category = "";
    [ObservableProperty]
    private bool _isInstalled;
    [ObservableProperty]
    private bool _isSelected;
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Presentation.Navigation;

namespace AllInOne.Presentation.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly INavigationService _navigation;

    [ObservableProperty]
    private object? _currentView;

    [ObservableProperty]
    private string _currentViewTitle = "Dashboard";

    public MainViewModel(INavigationService navigation)
    {
        _navigation = navigation;
        _navigation.ViewChanged += OnViewChanged;
        _navigation.ViewNavigated += OnViewNavigated;
    }

    private void OnViewChanged(Type viewType)
    {
        var raw = viewType.Name.Replace("ViewModel", "").Replace("View", "");
        if (string.IsNullOrWhiteSpace(raw)) raw = "Dashboard";
        CurrentViewTitle = SplitPascalCase(raw);
    }

    private void OnViewNavigated(object? view)
    {
        CurrentView = view;
    }

    private static string SplitPascalCase(string s)
    {
        return System.Text.RegularExpressions.Regex.Replace(s, "([a-z])([A-Z])", "$1 $2");
    }

    [RelayCommand]
    private void NavigateToDashboard()
    {
        _navigation.NavigateTo<DashboardViewModel>();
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
    private void NavigateToWindowsOffice()
    {
        _navigation.NavigateTo<WindowsOfficeViewModel>();
    }

    [RelayCommand]
    private void NavigateToUpdate()
    {
        // Milestone 8
    }

    [RelayCommand]
    private void NavigateToBackup()
    {
        // Milestone 9
    }

    [RelayCommand]
    private void NavigateToSettings()
    {
        _navigation.NavigateTo<SettingsViewModel>();
    }

    [RelayCommand]
    private void NavigateToLogs()
    {
        _navigation.NavigateTo<LogsViewModel>();
    }

    public void Dispose()
    {
        _navigation.ViewChanged -= OnViewChanged;
        _navigation.ViewNavigated -= OnViewNavigated;
    }
}


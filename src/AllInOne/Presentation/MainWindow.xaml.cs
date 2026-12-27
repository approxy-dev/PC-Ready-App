using System.Windows;
using AllInOne.Application.Services;
using AllInOne.Presentation.Controls;
using AllInOne.Presentation.Navigation;
using AllInOne.Presentation.Themes;
using AllInOne.Presentation.ViewModels;

namespace AllInOne.Presentation;

public partial class MainWindow : Window
{
    private readonly INavigationService _navigation;
    private readonly ISettingsService _settingsService;

    public MainWindow(MainViewModel viewModel, INavigationService navigation, ISettingsService settingsService)
    {
        InitializeComponent();
        DataContext = viewModel;
        _navigation = navigation;
        _settingsService = settingsService;

        _navigation.ViewChanged += OnViewChanged;

        ThemeManager.ThemeChanged += OnThemeChanged;

        Loaded += OnLoaded;
    }

    private void OnThemeChanged(bool dark)
    {
        Dispatcher.Invoke(() => Sidebar.UpdateThemeLabel(dark));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var dark = _settingsService.Current.DarkMode;
        ThemeManager.Initialize(dark);
        Sidebar.UpdateThemeLabel(dark);
        Sidebar.SetActiveNav("Dashboard");
        _navigation.NavigateTo<DashboardViewModel>();
    }

    private void OnNavigationRequested(string tag)
    {
        var vm = (MainViewModel)DataContext;
        switch (tag)
        {
            case "Dashboard": vm.NavigateToDashboardCommand.Execute(null); break;
            case "Applications": vm.NavigateToApplicationsCommand.Execute(null); break;
            case "Profiles": vm.NavigateToProfilesCommand.Execute(null); break;
            case "InstallationQueue": vm.NavigateToQueueCommand.Execute(null); break;
            case "WindowsOffice": vm.NavigateToWindowsOfficeCommand.Execute(null); break;
            case "Settings": vm.NavigateToSettingsCommand.Execute(null); break;
            case "Logs": vm.NavigateToLogsCommand.Execute(null); break;
        }
    }

    private void OnViewChanged(Type viewType)
    {
        var tag = viewType.Name.Replace("ViewModel", "").Replace("View", "");
        Dispatcher.Invoke(() => Sidebar.SetActiveNav(tag));
    }

    protected override void OnClosed(EventArgs e)
    {
        _navigation.ViewChanged -= OnViewChanged;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        base.OnClosed(e);
    }
}


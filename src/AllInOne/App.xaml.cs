using System.IO;
using System.Windows;
using AllInOne.Application.Services;
using AllInOne.Domain.Settings;
using AllInOne.Infrastructure.Catalog;
using AllInOne.Infrastructure.Download;
using AllInOne.Infrastructure.Icons;
using AllInOne.Infrastructure.Installation;
using AllInOne.Infrastructure.Logging;
using AllInOne.Infrastructure.Profiles;
using AllInOne.Infrastructure.Storage;
using AllInOne.Infrastructure.Windows;
using AllInOne.Presentation;
using AllInOne.Presentation.Controls;
using AllInOne.Presentation.Navigation;
using AllInOne.Presentation.ViewModels;
using AllInOne.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AllInOne;

public partial class App : System.Windows.Application
{
    private IHost? _host;
    private ILogger<App>? _logger;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        MigrateLegacyStorage();

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging =>
            {
                logging.SetMinimumLevel(LogLevel.Trace);
                logging.AddConsole();
            })
            .ConfigureServices((context, services) =>
            {
                // Infrastructure
                services.AddSingleton<SettingsStorage>();
                services.AddSingleton<SystemInfoService>();
                services.AddSingleton<WinGetService>();
                services.AddSingleton<WingetSearchService>();
                services.AddSingleton<RegistryAppDetector>();
                services.AddSingleton<InstalledAppDetector>();
                services.AddSingleton<CatalogLoader>();
                services.AddSingleton<DownloadManager>();
                services.AddSingleton<IconService>();

                // Installers
                services.AddSingleton<WinGetInstaller>();
                services.AddSingleton<MsiInstaller>();
                services.AddSingleton<ExeInstaller>();
                services.AddSingleton<InstallerFactory>();
                services.AddSingleton<InstallationQueue>();

                services.AddSingleton<ProfileManager>();
                services.AddSingleton<FileLogService>();
                services.AddSingleton<Infrastructure.Office.OfficeC2rService>();
                services.AddSingleton<Infrastructure.WindowsMedia.WindowsMediaService>();
                services.AddSingleton<Infrastructure.WindowsMedia.WindowsDirectService>();
                services.AddSingleton<Infrastructure.Download.IDMIntegrationService>();

                // Application
                services.AddSingleton<ISettingsService, SettingsService>();

                // Navigation
                services.AddSingleton<INavigationService, NavigationService>();

                // ViewModels
                services.AddTransient<MainViewModel>();
                services.AddTransient<DashboardViewModel>();
                services.AddTransient<SettingsViewModel>();
                services.AddTransient<ApplicationsViewModel>();
                services.AddTransient<InstallationQueueViewModel>();
                services.AddTransient<ProfilesViewModel>();
                services.AddTransient<LogsViewModel>();
                services.AddTransient<Presentation.ViewModels.WindowsOfficeViewModel>();

                // Main Window
                services.AddSingleton<MainWindow>();
            })
            .Build();

        _host.Start();
        _logger = _host.Services.GetService<ILogger<App>>();

        // Initialize file logging
        var logService = _host.Services.GetRequiredService<FileLogService>();
        logService.Initialize();

        // Initialize icon service
        var iconService = _host.Services.GetRequiredService<IconService>();
        AppIdToImageConverter.SetIconService(iconService);
        HasIconConverter.SetIconService(iconService);
        try
        {
            var catalogLoader = _host.Services.GetRequiredService<CatalogLoader>();
            var manifest = catalogLoader.Load();
            var domainMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cat in manifest.Categories)
                foreach (var app in cat.Value)
                    if (!string.IsNullOrWhiteSpace(app.IconDomain))
                        domainMap[app.Id] = app.IconDomain;
            iconService.SetCatalogDomains(domainMap);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to load catalog icon-domain map; falling back to built-in domains");
        }

        // Register view mappings
        var nav = _host.Services.GetRequiredService<INavigationService>();
        nav.RegisterMapping<DashboardViewModel, DashboardView>();
        nav.RegisterMapping<SettingsViewModel, SettingsView>();
        nav.RegisterMapping<ApplicationsViewModel, ApplicationsView>();
        nav.RegisterMapping<InstallationQueueViewModel, InstallationQueueView>();
        nav.RegisterMapping<ProfilesViewModel, ProfilesView>();
        nav.RegisterMapping<LogsViewModel, LogsView>();
        nav.RegisterMapping<Presentation.ViewModels.WindowsOfficeViewModel, Presentation.Views.WindowsOfficeView>();

        var window = _host.Services.GetRequiredService<MainWindow>();
        window.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            try
            {
                var logService = _host.Services.GetService<FileLogService>();
                await _host.StopAsync();
                logService?.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error during shutdown: {ex.Message}");
            }
            finally
            {
                _host.Dispose();
            }
        }

        base.OnExit(e);
    }

    private static void MigrateLegacyStorage()
    {
        try
        {
            var oldBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllInOne");
            var newBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCReady");
            if (!Directory.Exists(oldBase)) return;

            // If newBase doesn't exist yet, copy legacy files (first run after upgrade)
            if (!Directory.Exists(newBase))
            {
                Directory.CreateDirectory(newBase);
                foreach (var file in Directory.GetFiles(oldBase, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var rel = Path.GetRelativePath(oldBase, file);
                        var dest = Path.Combine(newBase, rel);
                        var destDir = Path.GetDirectoryName(dest);
                        if (destDir != null) Directory.CreateDirectory(destDir);
                        if (!File.Exists(dest)) File.Copy(file, dest);
                    }
                    catch { }
                }
            }

            // Sanitize migrated settings.json: fix machine-specific DownloadDirectory that belongs to builder PC
            try
            {
                var settingsPath = Path.Combine(newBase, "settings.json");
                if (File.Exists(settingsPath))
                {
                    var json = File.ReadAllText(settingsPath);
                    // Quick check for legacy folder or different user
                    if (json.IndexOf("AllInOne", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        json.IndexOf("\\Users\\", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        // Let SettingsStorage.Load sanitize it properly — but we can rewrite now by deserializing
                        try
                        {
                            var opts = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
                            var tmp = System.Text.Json.JsonSerializer.Deserialize<Domain.Settings.AppSettings>(json, opts);
                            if (tmp != null)
                            {
                                var defaultDir = new Domain.Settings.AppSettings().DownloadDirectory;
                                var currentUser = Environment.UserName;
                                var dir = tmp.DownloadDirectory ?? "";
                                bool needsFix = false;
                                if (dir.IndexOf("AllInOne", StringComparison.OrdinalIgnoreCase) >= 0) needsFix = true;
                                else if (dir.IndexOf("\\Users\\", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    var marker = "\\Users\\";
                                    var idx = dir.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                                    if (idx >= 0)
                                    {
                                        var after = dir.Substring(idx + marker.Length);
                                        var sep = after.IndexOf('\\');
                                        var pathUser = sep >= 0 ? after.Substring(0, sep) : after;
                                        if (!string.IsNullOrWhiteSpace(pathUser) && !pathUser.Equals(currentUser, StringComparison.OrdinalIgnoreCase))
                                            needsFix = true;
                                    }
                                }
                                if (needsFix)
                                {
                                    tmp.DownloadDirectory = defaultDir;
                                    var sanitized = System.Text.Json.JsonSerializer.Serialize(tmp, opts);
                                    File.WriteAllText(settingsPath, sanitized);
                                }
                            }
                        }
                        catch { }
                    }
                }

                // Remove stale machine-specific catalog cache that may contain old Status values
                var catalogPath = Path.Combine(newBase, "catalog.json");
                if (File.Exists(catalogPath))
                {
                    try
                    {
                        var cjson = File.ReadAllText(catalogPath);
                        if (cjson.IndexOf("\"Status\"", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            (cjson.IndexOf("\"Installed\"", StringComparison.OrdinalIgnoreCase) >= 0 || cjson.Contains("\"IsSelected\":true")))
                        {
                            // Stale cache with runtime state — delete to force sanitized rewrite on next Load()
                            File.Delete(catalogPath);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }
        catch { }
    }
}


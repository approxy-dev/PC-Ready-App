using Microsoft.Win32;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Windows;

public sealed class RegistryAppDetector
{
    private readonly ILogger<RegistryAppDetector> _logger;

    private static readonly string[] RegistryKeyPaths =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    public RegistryAppDetector(ILogger<RegistryAppDetector> logger)
    {
        _logger = logger;
    }

    public Dictionary<string, (string DisplayName, string Version)> GetInstalledApps()
    {
        var apps = new Dictionary<string, (string DisplayName, string Version)>(StringComparer.OrdinalIgnoreCase);

        ScanHive(Registry.LocalMachine, apps);
        ScanHive(Registry.CurrentUser, apps);

        _logger.LogInformation("Registry scan found {Count} installed applications", apps.Count);
        return apps;
    }

    public bool IsAppInstalled(string appName, Dictionary<string, (string DisplayName, string Version)>? registryCache = null)
    {
        var registry = registryCache ?? GetInstalledApps();

        foreach (var (_, value) in registry)
        {
            if (AppNameMatcher.Matches(appName, value.DisplayName))
                return true;
        }

        return false;
    }

    private void ScanHive(RegistryKey hive, Dictionary<string, (string DisplayName, string Version)> results)
    {
        foreach (var keyPath in RegistryKeyPaths)
        {
            try
            {
                using var key = hive.OpenSubKey(keyPath);
                if (key is null) continue;

                foreach (var subKeyName in key.GetSubKeyNames())
                {
                    try
                    {
                        using var subKey = key.OpenSubKey(subKeyName);
                        if (subKey is null) continue;

                        var displayName = subKey.GetValue("DisplayName") as string;
                        var version = subKey.GetValue("DisplayVersion") as string ?? "";

                        if (string.IsNullOrWhiteSpace(displayName)) continue;

                        var normalized = Normalize(displayName);
                        if (results.ContainsKey(normalized)) continue;

                        results[normalized] = (displayName, version);
                    }
                    catch
                    {
                        // Skip keys we can't read (access denied, etc.)
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to read registry hive {Hive}\\{Key}", hive.Name, keyPath);
            }
        }
    }

    private static string Normalize(string name) =>
        name.Replace(" ", "").Replace("-", "").Replace("_", "").Replace(".", "").ToLowerInvariant();
}

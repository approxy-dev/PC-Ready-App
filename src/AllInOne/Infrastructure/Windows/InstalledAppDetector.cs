using System.Collections.Concurrent;
using AllInOne.Domain.Catalog;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Windows;

public sealed class InstalledAppDetector
{
    private readonly WinGetService _winGet;
    private readonly RegistryAppDetector _registry;
    private readonly ILogger<InstalledAppDetector> _logger;
    private readonly ConcurrentDictionary<string, bool> _cache = new();

    public InstalledAppDetector(WinGetService winGet, RegistryAppDetector registry,
        ILogger<InstalledAppDetector> logger)
    {
        _winGet = winGet;
        _registry = registry;
        _logger = logger;
    }

    public bool HasCache => _cache.Count > 0;

    public async Task DetectInstalledAppsAsync(List<AppCatalogEntry> apps, IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        _logger.LogInformation("Bulk detecting installed applications for {Count} apps (fresh scan per-machine)", apps.Count);

        InstalledPackages installed;
        try
        {
            installed = await GetInstalledPackagesAsync(ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to collect installed packages — marking all as NotInstalled, cache not updated");
            foreach (var app in apps)
            {
                if (ct.IsCancellationRequested) break;
                app.Status = InstallStatus.NotInstalled;
            }
            return;
        }

        // If both sources empty, likely winget timeout + registry inaccessible — don't pollute cache with false negatives
        if (installed.Ids.Count == 0 && installed.Names.Count == 0)
        {
            _logger.LogWarning("No installed packages returned (winget+registry empty) — marking NotInstalled without caching");
            var reported = 0;
            foreach (var app in apps)
            {
                if (ct.IsCancellationRequested) break;
                app.Status = InstallStatus.NotInstalled;
                progress?.Report(++reported);
            }
            return;
        }

        var totalChecked = 0;
        var cacheUpdated = 0;
        foreach (var app in apps)
        {
            if (ct.IsCancellationRequested) break;

            var isInstalled = IsAppInstalled(app.Id, app.Name, installed);

            app.Status = isInstalled ? InstallStatus.Installed : InstallStatus.NotInstalled;
            _cache[app.Id] = isInstalled;
            cacheUpdated++;

            totalChecked++;
            progress?.Report(totalChecked);
        }

        _logger.LogInformation("Detection complete: {Checked}/{Total} checked, {WinGet} winget Ids, {Names} total names (incl registry), {Cached} cached",
            totalChecked, apps.Count, installed.Ids.Count, installed.Names.Count, cacheUpdated);
    }

    public async Task<InstalledPackages> GetInstalledPackagesAsync(CancellationToken ct = default)
    {
        var installed = await _winGet.GetAllInstalledPackagesAsync(ct);
        var registryApps = _registry.GetInstalledApps();

        foreach (var (_, value) in registryApps)
        {
            if (!string.IsNullOrWhiteSpace(value.DisplayName))
                installed.Names.Add(value.DisplayName);
        }

        return installed;
    }

    public static bool IsAppInstalled(string appId, string appName, InstalledPackages installed)
    {
        if (installed.Ids.Contains(appId))
            return true;

        return installed.Names.Any(n => AppNameMatcher.Matches(appName, n));
    }

    public bool GetCachedStatus(string appId)
    {
        return _cache.TryGetValue(appId, out var installed) && installed;
    }

    public Task<bool> GetCachedStatusAsync(string appId)
    {
        return Task.FromResult(GetCachedStatus(appId));
    }

    public void ClearCache()
    {
        _logger.LogDebug("Clearing installed-app cache ({Count} entries)", _cache.Count);
        _cache.Clear();
    }

    /// <summary>
    /// Force a fresh per-machine scan flag: set when the app detects it runs on a different
    /// machine/user than the one that produced a persisted cache (defense in depth).
    /// </summary>
    public void InvalidateIfMachineChanged()
    {
        // Currently cache is in-memory only, but if future adds disk cache, clear here.
        // Keep for now as explicit hook: callers can ClearCache() before first scan.
    }
}

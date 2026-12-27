using System.Diagnostics;
using System.Text.RegularExpressions;
using AllInOne.Domain.Catalog;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Windows;

/// <summary>
/// Live search against the full winget repository (10k+ packages).
/// Provides an "expanded" catalog beyond the curated static list without bloating app_catalog.json.
/// Falls back gracefully if winget unavailable.
/// </summary>
public sealed class WingetSearchService
{
    private readonly ILogger<WingetSearchService> _logger;

    public WingetSearchService(ILogger<WingetSearchService> logger) => _logger = logger;

    public async Task<List<AppCatalogEntry>> SearchAsync(string query, int maxResults = 30, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length < 2) return [];
        var results = new List<AppCatalogEntry>();

        if (query.Length > 200 || query.Contains('\0')) return results;
        // sanitize query: allow letters numbers space . - _ but block shell chars
        if (query.IndexOfAny(new[] {'&','|',';','`','$','(',')','<','>','\n','\r'}) >=0) return results;
        try
        {
            var psi = new ProcessStartInfo("winget")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("search");
            psi.ArgumentList.Add(query);
            psi.ArgumentList.Add("--disable-interactivity");
            psi.ArgumentList.Add("--accept-source-agreements");

            using var process = Process.Start(psi);
            if (process is null) return results;

            var output = await process.StandardOutput.ReadToEndAsync(ct);
            var err = await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            if (process.ExitCode != 0)
            {
                _logger.LogDebug("winget search exit {Code}: {Err}", process.ExitCode, err);
                return results;
            }

            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var dataStarted = false;
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd();
                if (!dataStarted)
                {
                    if (line.StartsWith("---") || line.StartsWith("Name", StringComparison.OrdinalIgnoreCase))
                    {
                        if (line.StartsWith("---")) dataStarted = true;
                        continue;
                    }
                    continue;
                }
                if (string.IsNullOrWhiteSpace(line)) continue;
                // winget output columns: Name | Id | Version | Source
                // split by 2+ spaces
                var parts = Regex.Split(line.Trim(), @"\s{2,}");
                if (parts.Length < 2) continue;
                var name = parts[0].Trim();
                var id = parts[1].Trim();
                var version = parts.Length > 2 ? parts[2].Trim() : "";
                if (string.IsNullOrEmpty(id) || id.Contains(' ')) continue; // filter header/footer noise
                // Filter to plausible ids (contain dot)
                if (!id.Contains('.')) continue;

                results.Add(new AppCatalogEntry
                {
                    Name = name,
                    Id = id,
                    Version = version,
                    Publisher = "",
                    Category = "Winget Search",
                    Description = $"From winget repository (search: {query})",
                    IconDomain = GuessDomain(id),
                    Installer = InstallerType.WinGet
                });
                if (results.Count >= maxResults) break;
            }
            _logger.LogInformation("winget search '{Query}' returned {Count} results", query, results.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "winget search failed for {Query}", query);
        }
        return results;
    }

    public async Task<AppCatalogEntry?> GetPackageInfoAsync(string id, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length>100 || id.Contains('\0') || id.IndexOfAny(new[]{'&','|',';','`','$','(',')','<','>','"','\''})>=0) return null;
        try
        {
            var psi = new ProcessStartInfo("winget")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("show");
            psi.ArgumentList.Add("--id");
            psi.ArgumentList.Add(id);
            psi.ArgumentList.Add("--disable-interactivity");
            psi.ArgumentList.Add("--accept-source-agreements");
            using var process = Process.Start(psi);
            if (process is null) return null;
            var output = await process.StandardOutput.ReadToEndAsync(ct);
            await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) return null;
            // Not parsing full details; return minimal
            return new AppCatalogEntry { Id = id, Name = id, Installer = InstallerType.WinGet };
        }
        catch { return null; }
    }

    private static string GuessDomain(string id)
    {
        // Simple heuristic: publisher is first segment, try to map to domain
        // e.g., Google.Chrome -> google.com, Valve.Steam -> steampowered.com
        var lower = id.ToLowerInvariant();
        if (lower.StartsWith("google.")) return "google.com";
        if (lower.StartsWith("microsoft.")) return "microsoft.com";
        if (lower.StartsWith("mozilla.")) return "mozilla.org";
        if (lower.StartsWith("valve.")) return "steampowered.com";
        if (lower.StartsWith("jetbrains.")) return "jetbrains.com";
        if (lower.StartsWith("adobe.")) return "adobe.com";
        if (lower.StartsWith("notion.")) return "notion.so";
        if (lower.StartsWith("figma.")) return "figma.com";
        return "github.com";
    }
}

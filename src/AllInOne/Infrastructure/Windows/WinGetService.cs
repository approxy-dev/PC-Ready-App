using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Windows;

public sealed class WinGetService
{
    private readonly ILogger<WinGetService> _logger;
    private static readonly System.Text.RegularExpressions.Regex ValidIdRegex = new(@"^[A-Za-z0-9][A-Za-z0-9\._\-]*$", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static bool IsValidId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 100 && ValidIdRegex.IsMatch(id) && id.Contains('.');

    public WinGetService(ILogger<WinGetService> logger)
    {
        _logger = logger;
    }

    public bool IsAvailable()
    {
        try
        {
            var psi = new ProcessStartInfo("winget")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("--version");
            using var process = Process.Start(psi);
            if (process is null) return false;
            if (!process.WaitForExit(5000)) { try { process.Kill(true);} catch{} return false; }
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            var psi = new ProcessStartInfo("winget") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("--version");
            using var process = Process.Start(psi);
            if (process is null) return false;
            var outTask = process.StandardOutput.ReadToEndAsync(ct);
            var errTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromSeconds(5), ct);
            await Task.WhenAll(outTask, errTask);
            return process.ExitCode == 0;
        }
        catch { return false; }
    }

    public async Task<WinGetPackageInfo?> GetPackageInfoAsync(string packageId, CancellationToken ct = default)
    {
        if (!IsValidId(packageId)) return null;
        try
        {
            var psi = new ProcessStartInfo("winget")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("list");
            psi.ArgumentList.Add("--id");
            psi.ArgumentList.Add(packageId);
            psi.ArgumentList.Add("--exact");
            psi.ArgumentList.Add("--disable-interactivity");

            using var process = Process.Start(psi);
            if (process is null) return null;

            var output = await process.StandardOutput.ReadToEndAsync(ct);
            var stderr = await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var dataLine = lines.FirstOrDefault(l => l.Contains(packageId, StringComparison.OrdinalIgnoreCase));
            if (dataLine is null) return null;

            var parts = SplitColumns(dataLine);
            if (parts.Length < 2) return null;

            return new WinGetPackageInfo
            {
                PackageId = packageId,
                Name = parts[0],
                InstalledVersion = parts.Length > 2 ? parts[2] : "",
                IsInstalled = true
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get package info for {PackageId}", packageId);
            return null;
        }
    }

    public async Task<int> InstallPackageAsync(string packageId, IProgress<string>? output = null,
        CancellationToken ct = default)
    {
        if (!IsValidId(packageId)) return -1;
        var psi = new ProcessStartInfo("winget")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("install");
        psi.ArgumentList.Add("--id");
        psi.ArgumentList.Add(packageId);
        psi.ArgumentList.Add("--silent");
        psi.ArgumentList.Add("--accept-package-agreements");
        psi.ArgumentList.Add("--accept-source-agreements");
        psi.ArgumentList.Add("--disable-interactivity");

        using var process = Process.Start(psi);
        if (process is null) return -1;

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null) output?.Report(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) output?.Report(e.Data);
        };

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await process.WaitForExitAsync(ct);
        return process.ExitCode;
    }

    public async Task<bool> IsInstalledAsync(string packageId, CancellationToken ct = default)
    {
        var info = await GetPackageInfoAsync(packageId, ct);
        return info?.IsInstalled == true;
    }

    public async Task<InstalledPackages> GetAllInstalledPackagesAsync(CancellationToken ct = default)
    {
        var result = new InstalledPackages();
        try
        {
            var psi = new ProcessStartInfo("winget")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("list");
            psi.ArgumentList.Add("--disable-interactivity");
            psi.ArgumentList.Add("--accept-source-agreements");

            using var process = Process.Start(psi);
            if (process is null) return result;

            // Timeout guard — winget can hang on fresh machines
            var outputTask = process.StandardOutput.ReadToEndAsync(ct);
            var errorTask = process.StandardError.ReadToEndAsync(ct);
            var exitTask = process.WaitForExitAsync(ct);
            var timeout = Task.Delay(TimeSpan.FromSeconds(30), ct);
            var completed = await Task.WhenAny(exitTask, timeout);
            if (completed == timeout)
            {
                try { process.Kill(true); } catch { }
                _logger.LogWarning("winget list timed out after 30s — falling back to registry");
                return result;
            }
            await exitTask;
            var output = await outputTask;
            var stderr = await errorTask;

            if (process.ExitCode != 0)
            {
                _logger.LogWarning("winget list exit code {Code}: {Err}", process.ExitCode, stderr);
                // Empty means winget not ready — caller falls back to registry
                return result;
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                _logger.LogWarning("winget list returned empty output");
                return result;
            }

            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var dataStarted = false;
            foreach (var raw in lines)
            {
                var trimmed = raw.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                // Header handling — winget prints localized header then dashes. We always skip until dash line then take data.
                if (!dataStarted)
                {
                    if (trimmed.StartsWith("---") || trimmed.Contains("---"))
                    {
                        dataStarted = true;
                        continue;
                    }
                    // Also skip "Name  Id  Version" header (English) — but localized builds may differ, keep generic
                    if (trimmed.StartsWith("Name", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("Id", StringComparison.OrdinalIgnoreCase))
                        continue;
                    // If we haven't seen dashes yet, skip first non-data lines (winget prints up to 2 header lines)
                    // We'll treat lines without a plausible Id as header.
                    continue;
                }

                // After data started, skip empty/dash footer
                if (trimmed.StartsWith("---") || trimmed.Length < 3) continue;

                var parts = SplitColumns(trimmed);
                if (parts.Length < 2) continue;

                var id = parts[1].Trim();
                var name = parts[0].Trim();
                if (string.IsNullOrEmpty(id) && string.IsNullOrEmpty(name)) continue;

                // ---- Machine isolation: never trust ARP\ / MSIX\ pseudo-Ids ----
                // These are registry-backed entries, not winget repository IDs (e.g. ARP\Machine\X86\PHSP...)
                // Catalog IDs are always like Google.Chrome, so we whitelist only ValidId.
                if (!string.IsNullOrEmpty(id))
                {
                    if (id.StartsWith("ARP\\", StringComparison.OrdinalIgnoreCase) ||
                        id.StartsWith("MSIX\\", StringComparison.OrdinalIgnoreCase) ||
                        id.Contains('\\') ||
                        !IsValidId(id))
                    {
                        // Don't add to Ids, but keep name for fuzzy matching
                        _logger.LogTrace("Skipping non-winget Id '{Id}' for '{Name}'", id, name);
                    }
                    else
                    {
                        result.Ids.Add(id);
                    }
                }
                if (!string.IsNullOrEmpty(name)) result.Names.Add(name);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get all installed packages");
        }

        _logger.LogInformation("Found {Ids} winget Ids + {Names} names via bulk winget list (filtered)", result.Ids.Count, result.Names.Count);
        return result;
    }

    public async Task<HashSet<string>> GetAllInstalledPackageIdsAsync(CancellationToken ct = default)
    {
        var packages = await GetAllInstalledPackagesAsync(ct);
        return packages.Ids;
    }

    private static string[] SplitColumns(string line)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(line.Trim(), @"\s{2,}");
        return parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
    }
}

public sealed class WinGetPackageInfo
{
    public string PackageId { get; set; } = "";
    public string Name { get; set; } = "";
    public string InstalledVersion { get; set; } = "";
    public bool IsInstalled { get; set; }
}

public sealed class InstalledPackages
{
    public HashSet<string> Ids { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Names { get; } = new();
}

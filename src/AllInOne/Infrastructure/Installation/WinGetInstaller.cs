using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Installation;

public sealed class WinGetInstaller : IInstaller
{
    private readonly ILogger<WinGetInstaller> _logger;
    private volatile Process? _currentProcess;

    private static readonly HashSet<int> SuccessCodes = [0, -1978335189];
    private static readonly Regex DownloadPercentRegex = new(@"(\d+)%", RegexOptions.Compiled);
    private static readonly Regex ValidPackageIdRegex = new(@"^[A-Za-z0-9][A-Za-z0-9\._\-]*$", RegexOptions.Compiled);
    private static bool IsValidPackageId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 100 && ValidPackageIdRegex.IsMatch(id) && id.Contains('.');
    private static bool IsValidSearchQuery(string q) => !string.IsNullOrWhiteSpace(q) && q.Length <= 200 && !q.Contains('\0');

    public WinGetInstaller(ILogger<WinGetInstaller> logger)
    {
        _logger = logger;
    }

    public async Task<InstallResult> InstallAsync(string packageId, string appName,
        string? downloadedFilePath = null, string? installerArgs = null,
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default)
    {
        if (!IsValidPackageId(packageId))
        {
            _logger.LogWarning("Invalid packageId rejected: {PackageId}", packageId);
            return new InstallResult { Success = false, ExitCode = -1, ErrorMessage = "Invalid package ID format" };
        }
        _logger.LogInformation("Starting installation: {AppName} ({PackageId})", appName, packageId);

        progress?.Report(new InstallProgress { Status = "Installing", Message = $"Installing {appName}..." });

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

        Process? process = null;
        try
        {
            process = Process.Start(psi);
            _currentProcess = process;
            if (process is null)
            {
                return new InstallResult
                {
                    Success = false,
                    ExitCode = -1,
                    ErrorMessage = "Failed to start winget process"
                };
            }

            var outputLines = new ConcurrentBag<string>();

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    outputLines.Add(e.Data);

                    var percent = ParseDownloadPercent(e.Data);
                    if (percent.HasValue)
                    {
                        progress?.Report(new InstallProgress
                        {
                            Status = "Downloading",
                            Message = e.Data,
                            PercentComplete = percent.Value
                        });
                    }
                    else
                    {
                        progress?.Report(new InstallProgress
                        {
                            Status = "Installing",
                            Message = e.Data
                        });
                    }
                }
            };

            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    outputLines.Add($"[stderr] {e.Data}");
            };

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync(ct);

            var exitCode = process.ExitCode;
            var success = SuccessCodes.Contains(exitCode);

            if (exitCode == -1978335189)
            {
                _logger.LogInformation("Package {PackageId} already installed", packageId);
                return new InstallResult
                {
                    Success = true,
                    ExitCode = exitCode,
                    AlreadyInstalled = true,
                    Output = string.Join("\n", outputLines)
                };
            }

            if (success)
            {
                _logger.LogInformation("Successfully installed {AppName} ({PackageId})", appName, packageId);
                progress?.Report(new InstallProgress { Status = "Installed", Message = $"{appName} installed successfully" });
            }
            else
            {
                _logger.LogWarning("Installation failed for {AppName} ({PackageId}), exit code: {ExitCode}",
                    appName, packageId, exitCode);
                progress?.Report(new InstallProgress { Status = "Failed", Message = $"Failed with exit code {exitCode}" });
            }

            return new InstallResult
            {
                Success = success,
                ExitCode = exitCode,
                ErrorMessage = success ? null : $"Exit code: {exitCode}",
                Output = string.Join("\n", outputLines)
            };
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Installation cancelled for {AppName}", appName);
            return new InstallResult
            {
                Success = false,
                ExitCode = -1,
                ErrorMessage = "Cancelled",
                Cancelled = true
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Installation error for {AppName}", appName);
            return new InstallResult
            {
                Success = false,
                ExitCode = -1,
                ErrorMessage = ex.Message
            };
        }
        finally
        {
            _currentProcess = null;
            process?.Dispose();
        }
    }

    public void KillCurrentProcess()
    {
        try
        {
            _currentProcess?.Kill(true);
        }
        catch { }
    }

    private static int? ParseDownloadPercent(string line)
    {
        if (!line.Contains("ownload", StringComparison.OrdinalIgnoreCase))
            return null;

        var match = DownloadPercentRegex.Match(line);
        return match.Success ? int.Parse(match.Groups[1].Value) : null;
    }

    public async Task<bool> IsInstalledAsync(string packageId, CancellationToken ct = default)
    {
        if (!IsValidPackageId(packageId)) return false;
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
            if (process is null) return false;

            var output = await process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            _ = await stderrTask;

            return output.Contains(packageId, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public async Task<string?> GetInstalledVersionAsync(string packageId, CancellationToken ct = default)
    {
        if (!IsValidPackageId(packageId)) return null;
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
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            _ = await stderrTask;

            if (process.ExitCode != 0) return null;

            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var dataLine = lines.FirstOrDefault(l => l.Contains(packageId, StringComparison.OrdinalIgnoreCase));
            if (dataLine is null) return null;

            var parts = dataLine.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 2 ? parts[2] : null;
        }
        catch
        {
            return null;
        }
    }
}

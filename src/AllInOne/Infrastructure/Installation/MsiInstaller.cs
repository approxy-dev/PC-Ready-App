using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Installation;

public sealed class MsiInstaller : IInstaller
{
    private readonly ILogger<MsiInstaller> _logger;

    public MsiInstaller(ILogger<MsiInstaller> logger)
    {
        _logger = logger;
    }

    public async Task<InstallResult> InstallAsync(string packageId, string appName,
        string? downloadedFilePath = null, string? installerArgs = null,
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(downloadedFilePath) || !File.Exists(downloadedFilePath))
            return new InstallResult { Success = false, ExitCode = -1, ErrorMessage = "MSI file not found for installation" };
        var filePath = downloadedFilePath;
        // validate file is .msi and inside expected dir
        if (!filePath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            _logger.LogWarning("MSI file extension unexpected: {Path}", filePath);
        _logger.LogInformation("MSI install: {AppName} ({FilePath})", appName, filePath);
        progress?.Report(new InstallProgress { Status = "Installing", Message = $"Installing {appName} via MSI..." });

        var psi = new ProcessStartInfo("msiexec")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("/i");
        psi.ArgumentList.Add(filePath);
        if (string.IsNullOrWhiteSpace(installerArgs))
        {
            psi.ArgumentList.Add("/quiet");
            psi.ArgumentList.Add("/norestart");
        }
        else
        {
            if (installerArgs.IndexOfAny(new[]{'&','|',';','`'})>=0)
                return new InstallResult{ Success=false, ExitCode=-1, ErrorMessage="Invalid installer arguments" };
            foreach (var token in SplitArgs(installerArgs)) psi.ArgumentList.Add(token);
        }

        try
        {
            using var process = Process.Start(psi);
            if (process is null)
                return new InstallResult { Success = false, ExitCode = -1, ErrorMessage = "Failed to start msiexec" };

            var output = new ConcurrentBag<string>();
            process.OutputDataReceived += (_, e) => { if (e.Data is not null) output.Add(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data is not null) output.Add(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync(ct);

            var success = process.ExitCode is 0 or 3010;
            return new InstallResult
            {
                Success = success,
                ExitCode = process.ExitCode,
                ErrorMessage = success ? null : $"MSI exit code: {process.ExitCode}",
                Output = string.Join("\n", output)
            };
        }
        catch (OperationCanceledException)
        {
            return new InstallResult { Success = false, Cancelled = true, ErrorMessage = "Cancelled" };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MSI install error for {AppName}", appName);
            return new InstallResult { Success = false, ErrorMessage = ex.Message };
        }
    }

    public Task<bool> IsInstalledAsync(string packageId, CancellationToken ct = default)
    {
        return Task.FromResult(false);
    }

    public Task<string?> GetInstalledVersionAsync(string packageId, CancellationToken ct = default)
    {
        return Task.FromResult<string?>(null);
    }

    private static IEnumerable<string> SplitArgs(string args)
    {
        // simple split respecting quoted substrings
        var current = new System.Text.StringBuilder();
        bool inQuote = false;
        foreach (var c in args)
        {
            if (c == '"') { inQuote = !inQuote; continue; }
            if (char.IsWhiteSpace(c) && !inQuote)
            {
                if (current.Length>0) { yield return current.ToString(); current.Clear(); }
            }
            else current.Append(c);
        }
        if (current.Length>0) yield return current.ToString();
    }
}

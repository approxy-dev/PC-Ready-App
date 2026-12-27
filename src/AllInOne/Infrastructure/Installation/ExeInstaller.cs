using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using AllInOne.Application.Services;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Installation;

public sealed class ExeInstaller : IInstaller
{
    private readonly ILogger<ExeInstaller> _logger;
    private readonly ISettingsService _settings;

    private const string DefaultSilentArgs = "/S /silent /verysilent /quiet /norestart";

    public ExeInstaller(ILogger<ExeInstaller> logger, ISettingsService settings)
    {
        _logger = logger;
        _settings = settings;
    }

    public async Task<InstallResult> InstallAsync(string packageId, string appName,
        string? downloadedFilePath = null, string? installerArgs = null,
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(downloadedFilePath) || !File.Exists(downloadedFilePath))
            return new InstallResult { Success = false, ExitCode = -1, ErrorMessage = "Installer file not found" };
        var filePath = downloadedFilePath;
        if (!filePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !filePath.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            _logger.LogWarning("EXE installer extension unexpected: {Path}", filePath);
        _logger.LogInformation("EXE install: {AppName} ({FilePath})", appName, filePath);
        progress?.Report(new InstallProgress { Status = "Installing", Message = $"Installing {appName} via EXE..." });

        var rawArgs = installerArgs;
        if (string.IsNullOrWhiteSpace(rawArgs))
            rawArgs = _settings.Current.SilentAutoInstall ? DefaultSilentArgs : "";

        if (rawArgs.IndexOfAny(new[]{'&','|',';','`'})>=0)
            return new InstallResult{ Success=false, ExitCode=-1, ErrorMessage="Invalid installer arguments" };

        var psi = new ProcessStartInfo(filePath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var token in SplitArgs(rawArgs)) psi.ArgumentList.Add(token);

        try
        {
            using var process = Process.Start(psi);
            if (process is null)
                return new InstallResult { Success = false, ExitCode = -1, ErrorMessage = "Failed to start installer" };

            var output = new ConcurrentBag<string>();
            process.OutputDataReceived += (_, e) => { if (e.Data is not null) output.Add(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data is not null) output.Add(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync(ct);

            var success = process.ExitCode is 0 or -1978335189;
            return new InstallResult
            {
                Success = success,
                ExitCode = process.ExitCode,
                ErrorMessage = success ? null : $"EXE exit code: {process.ExitCode}",
                Output = string.Join("\n", output)
            };
        }
        catch (OperationCanceledException)
        {
            return new InstallResult { Success = false, Cancelled = true, ErrorMessage = "Cancelled" };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "EXE install error for {AppName}", appName);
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
        if (string.IsNullOrWhiteSpace(args)) yield break;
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

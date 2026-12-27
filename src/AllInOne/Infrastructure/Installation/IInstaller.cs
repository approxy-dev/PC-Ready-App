namespace AllInOne.Infrastructure.Installation;

public interface IInstaller
{
    Task<InstallResult> InstallAsync(string packageId, string appName,
        string? downloadedFilePath = null, string? installerArgs = null,
        IProgress<InstallProgress>? progress = null, CancellationToken ct = default);
    Task<bool> IsInstalledAsync(string packageId, CancellationToken ct = default);
    Task<string?> GetInstalledVersionAsync(string packageId, CancellationToken ct = default);
}

public sealed class InstallResult
{
    public bool Success { get; set; }
    public int ExitCode { get; set; }
    public string? ErrorMessage { get; set; }
    public bool AlreadyInstalled { get; set; }
    public bool Cancelled { get; set; }
    public string Output { get; set; } = "";
}

public sealed class InstallProgress
{
    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
    public int PercentComplete { get; set; }
}

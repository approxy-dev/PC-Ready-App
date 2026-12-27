using System.IO;

namespace AllInOne.Domain.Settings;

public sealed class AppSettings
{
    public string DownloadDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "PCReady");
    private int _maxConcurrentDownloads = 3;
    public int MaxConcurrentDownloads
    {
        get => _maxConcurrentDownloads;
        set => _maxConcurrentDownloads = Math.Clamp(value, 1, 10);
    }
    private int _retryCount = 2;
    public int RetryCount
    {
        get => _retryCount;
        set => _retryCount = Math.Clamp(value, 0, 5);
    }
    private int _timeoutSeconds = 300;
    public int TimeoutSeconds
    {
        get => _timeoutSeconds;
        set => _timeoutSeconds = Math.Clamp(value, 30, 3600);
    }
    public string CatalogUrl { get; set; } = "";
    public bool DarkMode { get; set; }
    public string LogLevel { get; set; } = "Information";
    public string ProxyAddress { get; set; } = "";
    public bool ProxyEnabled { get; set; }
    public int UpdateCheckIntervalHours { get; set; } = 24;
    public bool SilentAutoInstall { get; set; } = true;
}

using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using AllInOne.Application.Services;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Download;

public sealed class DownloadManager
{
    private readonly ILogger<DownloadManager> _logger;
    private readonly HttpClient _httpClient;
    private readonly ISettingsService _settings;
    private SemaphoreSlim _semaphore;
    private string _downloadDirectory;
    private const long MaxFileSizeBytes = 6L * 1024 * 1024 * 1024; // 6GiB guard for Windows ISOs
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);

    public DownloadManager(ILogger<DownloadManager> logger, ISettingsService settings)
    {
        _logger = logger;
        _settings = settings;
        var timeoutSec = Math.Clamp(settings.Current.TimeoutSeconds, 30, 3600);
        _httpClient = CreateHttpClient(timeoutSec, settings.Current);
        _semaphore = new SemaphoreSlim(Math.Clamp(settings.Current.MaxConcurrentDownloads, 1, 10));
        _downloadDirectory = NormalizeDownloadDirectory(settings.Current.DownloadDirectory);
    }

    private static HttpClient CreateHttpClient(int timeoutSeconds, Domain.Settings.AppSettings s)
    {
        var handler = new HttpClientHandler();
        if (s.ProxyEnabled && Uri.TryCreate(s.ProxyAddress, UriKind.Absolute, out var proxyUri))
        {
            handler.Proxy = new System.Net.WebProxy(proxyUri);
            handler.UseProxy = true;
        }
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
    }

    private static string NormalizeDownloadDirectory(string dir)
    {
        try
        {
            var full = Path.GetFullPath(dir);
            Directory.CreateDirectory(full);
            return full;
        }
        catch
        {
            var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCReady", "downloads");
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }

    public async Task<DownloadResult> DownloadAsync(string url, string fileName,
        IProgress<DownloadProgress>? progress = null, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return new DownloadResult { Success = false, ErrorMessage = "Only HTTPS URLs are allowed" };
        }
        var safeFileName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeFileName)) safeFileName = Guid.NewGuid().ToString("N") + ".bin";
        // strip any remaining invalid chars
        foreach (var c in Path.GetInvalidFileNameChars()) safeFileName = safeFileName.Replace(c, '_');
        if (safeFileName.Length > 120) safeFileName = safeFileName.Substring(0, 120);

        // refresh settings snapshot (for timeout/concurrent changes)
        var currentDir = NormalizeDownloadDirectory(_settings.Current.DownloadDirectory);
        // update semaphore if setting changed
        if (currentDir != _downloadDirectory) _downloadDirectory = currentDir;

        // per-download timeout from settings
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(_settings.Current.TimeoutSeconds, 30, 3600)));
        var downloadCt = timeoutCts.Token;

        await _semaphore.WaitAsync(downloadCt);
        try
        {
            Directory.CreateDirectory(_downloadDirectory);
            var filePath = Path.Combine(_downloadDirectory, safeFileName);
            // ensure filePath stays inside download dir (traversal guard)
            var fullPath = Path.GetFullPath(filePath);
            if (!fullPath.StartsWith(_downloadDirectory, StringComparison.OrdinalIgnoreCase))
                return new DownloadResult { Success = false, ErrorMessage = "Invalid file name — path traversal blocked" };

            _logger.LogInformation("Downloading {FileName} from {Url}", safeFileName, url);

            // disk space pre-check (uses ContentLength if available)
            // initial check with existing free space
            var availableMB = GetAvailableSpaceMB();
            if (availableMB > 0 && availableMB < 100)
                _logger.LogWarning("Low disk space before download: {MB} MB free", availableMB);

            int retryCount = Math.Clamp(_settings.Current.RetryCount, 0, 5);
            HttpResponseMessage? response = null;
            for (int attempt = 0; attempt <= retryCount; attempt++)
            {
                try
                {
                    response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, downloadCt);
                    response.EnsureSuccessStatusCode();
                    break;
                }
                catch (HttpRequestException ex) when (attempt < retryCount)
                {
                    _logger.LogWarning(ex, "Download attempt {Attempt}/{Max} failed for {File}, retrying", attempt + 1, retryCount + 1, safeFileName);
                    await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), downloadCt);
                    continue;
                }
                catch (TaskCanceledException) when (downloadCt.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    return new DownloadResult { Success = false, ErrorMessage = $"Download timed out after {_settings.Current.TimeoutSeconds}s" };
                }
            }
            if (response is null) return new DownloadResult { Success = false, ErrorMessage = "Failed to get response after retries" };
            using (response)
            {
            var totalBytes = response.Content.Headers.ContentLength ?? -1;
            if (totalBytes > 0)
            {
                if (totalBytes > MaxFileSizeBytes)
                    return new DownloadResult { Success = false, ErrorMessage = $"File too large ({totalBytes} bytes > 5 GiB limit)" };
                if (availableMB > 0 && totalBytes > availableMB * 1024 * 1024)
                    return new DownloadResult { Success = false, ErrorMessage = $"Insufficient disk space: need {totalBytes} bytes, free {availableMB} MB" };
            }
            await using var contentStream = await response.Content.ReadAsStreamAsync(downloadCt);
            await using var fileStream = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);

            var buffer = new byte[8192];
            long totalRead = 0;
            int bytesRead;

            while ((bytesRead = await contentStream.ReadAsync(buffer, downloadCt)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), downloadCt);
                totalRead += bytesRead;

                progress?.Report(new DownloadProgress
                {
                    FileName = safeFileName,
                    BytesReceived = totalRead,
                    TotalBytes = totalBytes,
                    PercentComplete = totalBytes > 0 ? (int)(totalRead * 100 / totalBytes) : 0,
                    Status = "Downloading"
                });
            }

            _logger.LogInformation("Download complete: {FileName} ({Size} bytes)", safeFileName, totalRead);

            return new DownloadResult
            {
                Success = true,
                FilePath = fullPath,
                FileSize = totalRead
            };
            } // end using response
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Download failed: {FileName}", safeFileName);
            return new DownloadResult
            {
                Success = false,
                ErrorMessage = ex.Message
            };
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public static async Task<bool> VerifySha256Async(string filePath, string expectedHash, CancellationToken ct = default)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream, ct);
        var hashString = Convert.ToHexString(hash);
        return string.Equals(hashString, expectedHash, StringComparison.OrdinalIgnoreCase);
    }

    public long GetAvailableSpaceMB()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(_downloadDirectory) ?? "C:");
            return drive.AvailableFreeSpace / (1024 * 1024);
        }
        catch
        {
            return 0;
        }
    }

    public void CleanupTempFiles()
    {
        try
        {
            if (Directory.Exists(_downloadDirectory))
            {
                foreach (var file in Directory.GetFiles(_downloadDirectory))
                {
                    try { File.Delete(file); }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to cleanup download directory");
        }
    }
}

public sealed class DownloadResult
{
    public bool Success { get; set; }
    public string FilePath { get; set; } = "";
    public long FileSize { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed class DownloadProgress
{
    public string FileName { get; set; } = "";
    public long BytesReceived { get; set; }
    public long TotalBytes { get; set; }
    public int PercentComplete { get; set; }
    public string Status { get; set; } = "";
}

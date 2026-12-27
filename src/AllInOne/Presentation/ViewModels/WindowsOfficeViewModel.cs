using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Domain.Office;
using AllInOne.Domain.Windows;
using AllInOne.Infrastructure.Download;
using AllInOne.Infrastructure.Installation;
using AllInOne.Infrastructure.Office;
using AllInOne.Infrastructure.WindowsMedia;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace AllInOne.Presentation.ViewModels;

public partial class WindowsOfficeViewModel : ObservableObject
{
    private readonly OfficeC2rService _officeService;
    private readonly WindowsMediaService _windowsService;
    private readonly WindowsDirectService _directService;
    private readonly DownloadManager _downloadManager;
    private readonly IDMIntegrationService _idmService;
    private readonly InstallationQueue _queue;
    private readonly ILogger<WindowsOfficeViewModel> _logger;

    public ObservableCollection<OfficeProPlusVariant> OfficeVariants { get; } = [];
    public ObservableCollection<WindowsMediaVariant> WindowsVariants { get; } = [];

    [ObservableProperty]
    private bool _isIDMInstalled;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private int _downloadProgress;

    [ObservableProperty]
    private string _statusMessage = "Select Office ProPlus version or Windows media to begin.";

    [ObservableProperty]
    private string _isStatusError = "";

    [ObservableProperty]
    private string _currentDownloadFile = "";

    public WindowsOfficeViewModel(OfficeC2rService office, WindowsMediaService windows, WindowsDirectService direct, DownloadManager dm, IDMIntegrationService idm, InstallationQueue queue, ILogger<WindowsOfficeViewModel> logger)
    {
        _officeService = office;
        _windowsService = windows;
        _directService = direct;
        _downloadManager = dm;
        _idmService = idm;
        _queue = queue;
        _logger = logger;
        Load();
    }

    private void Load()
    {
        OfficeVariants.Clear();
        foreach (var v in _officeService.GetProPlusVariants()) OfficeVariants.Add(v);
        WindowsVariants.Clear();
        foreach (var w in _windowsService.GetVariants()) WindowsVariants.Add(w);
        IsIDMInstalled = _idmService.IsIDMInstalled();
    }

    [RelayCommand]
    private void RefreshIDM() => IsIDMInstalled = _idmService.IsIDMInstalled();

    [RelayCommand]
    private void InstallIDM()
    {
        _queue.AddItem("Tonec.InternetDownloadManager", "Internet Download Manager", "Utilities");
        StatusMessage = "IDM added to Installation Queue - switch to Queue to install.";
    }

    [RelayCommand]
    private void CopyLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Clipboard.SetText(url);
            StatusMessage = "Link copied to clipboard.";
        }
        catch (Exception ex) { StatusMessage = $"Copy failed: {ex.Message}"; }
    }

    [RelayCommand]
    private void OpenLink(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            StatusMessage = "Opened in browser.";
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    [RelayCommand]
    private async Task DownloadOfficeAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            StatusMessage = "No download URL.";
            return;
        }
        if (!OfficeC2rService.IsValidDownloadUrl(url))
        {
            StatusMessage = "Blocked: URL not in Office whitelist (HTTPS only).";
            return;
        }
        if (IsIDMInstalled && _idmService.SendToIDM(url))
        {
            StatusMessage = "Sent to Internet Download Manager.";
            return;
        }
        await DownloadWithManagerAsync(url);
    }

    [RelayCommand]
    private async Task DownloadWindowsAsync(WindowsMediaVariant? variant)
    {
        if (variant == null) return;

        if (string.IsNullOrWhiteSpace(variant.DirectX64Url))
        {
            StatusMessage = $"Resolving direct link for {variant.Name}...";
            await _directService.FetchDirectLinkAsync(variant, CancellationToken.None);
        }

        var url = variant.DirectX64Url;
        if (string.IsNullOrWhiteSpace(url))
        {
            StatusMessage = $"Could not resolve a direct ISO link for {variant.Name}. Opening official page.";
            OpenLink(variant.FullUrl);
            return;
        }

        if (IsIDMInstalled && _idmService.SendToIDM(url))
        {
            StatusMessage = "Sent to Internet Download Manager.";
            return;
        }

        await DownloadWithManagerAsync(url);
    }

    private async Task DownloadWithManagerAsync(string url)
    {
        IsDownloading = true;
        DownloadProgress = 0;
        try
        {
            var fileName = GetFileNameFromUrl(url);
            CurrentDownloadFile = fileName;
            StatusMessage = $"Downloading {fileName}...";
            var downloadsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "PCReadyDownloads");
            Directory.CreateDirectory(downloadsDir);
            var dest = Path.Combine(downloadsDir, fileName);

            var progress = new Progress<DownloadProgress>(p =>
            {
                DownloadProgress = p.PercentComplete;
                StatusMessage = $"Downloading {fileName}... {DownloadProgress}%";
            });
            var result = await _downloadManager.DownloadAsync(url, fileName, progress, CancellationToken.None);
            if (result.Success)
            {
                StatusMessage = $"Downloaded to {result.FilePath}";
                DownloadProgress = 100;
            }
            else
            {
                StatusMessage = $"Download failed: {result.ErrorMessage}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
            _logger.LogError(ex, "Download failed");
        }
        finally
        {
            IsDownloading = false;
        }
    }

    private static string GetFileNameFromUrl(string url)
    {
        try
        {
            var uri = new Uri(url);
            var name = Path.GetFileName(uri.LocalPath);
            if (!string.IsNullOrWhiteSpace(name) && name.Contains('.')) return name;
            var qs = ParseQuery(uri.Query);
            if (qs.TryGetValue("file", out var f) && !string.IsNullOrWhiteSpace(f)) return f;
        }
        catch { }
        return "download_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".bin";
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return dict;
        if (query.StartsWith("?")) query = query.Substring(1);
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = part.IndexOf('=');
            if (idx >= 0) dict[Uri.UnescapeDataString(part.Substring(0, idx))] = Uri.UnescapeDataString(part.Substring(idx + 1));
        }
        return dict;
    }
}

using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using AllInOne.Domain.Catalog;
using AllInOne.Domain.Installation;
using AllInOne.Infrastructure.Download;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Installation;

public sealed class InstallationQueue
{
    private readonly InstallerFactory _installerFactory;
    private readonly DownloadManager _downloadManager;
    private readonly WinGetInstaller _winGetInstaller;
    private readonly ILogger<InstallationQueue> _logger;
    private readonly SynchronizationContext _syncContext;
    private CancellationTokenSource? _cts;
    private int _runningFlag;
    private volatile bool _isRunning;

    public ObservableCollection<InstallationQueueItem> Items { get; } = [];
    public bool IsRunning => _isRunning;
    public int TotalCount => Items.Count;
    public int CompletedCount => Items.Count(i =>
        i.Status == QueueItemStatus.Installed || i.Status == QueueItemStatus.Failed ||
        i.Status == QueueItemStatus.Skipped || i.Status == QueueItemStatus.Cancelled);

    public event Action<InstallationQueueItem>? ItemStatusChanged;
    public event Action? QueueCompleted;
    public event Action<int, int>? ProgressChanged;

    public InstallationQueue(InstallerFactory installerFactory, DownloadManager downloadManager,
        WinGetInstaller winGetInstaller, ILogger<InstallationQueue> logger)
    {
        _installerFactory = installerFactory;
        _downloadManager = downloadManager;
        _winGetInstaller = winGetInstaller;
        _logger = logger;
        _syncContext = SynchronizationContext.Current ?? new SynchronizationContext();
    }

    private void RaiseItemChanged(InstallationQueueItem item) => _syncContext.Post(_ => ItemStatusChanged?.Invoke(item), null);
    private void RaiseProgress(int cur, int total) => _syncContext.Post(_ => ProgressChanged?.Invoke(cur,total), null);
    private void RaiseCompleted() => _syncContext.Post(_ => QueueCompleted?.Invoke(), null);
    private static bool IsAdministrator()
    {
        try
        {
            var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public void AddItem(string appId, string appName, string category = "",
        string? downloadUrl = null, string? installerArgs = null, string? expectedHash = null,
        InstallerType installerType = InstallerType.WinGet, bool requiresElevation = false)
    {
        var existing = Items.FirstOrDefault(i => i.AppId == appId);
        if (existing is not null) return;

        Items.Add(new InstallationQueueItem
        {
            AppId = appId,
            AppName = appName,
            Category = category,
            Status = QueueItemStatus.Queued,
            DownloadUrl = downloadUrl,
            InstallerArgs = installerArgs,
            ExpectedHash = expectedHash,
            InstallerType = installerType,
            RequiresElevation = requiresElevation
        });
    }

    public void AddRange(IEnumerable<(string Id, string Name, string Category,
        string? DownloadUrl, string? InstallerArgs, string? ExpectedHash,
        InstallerType InstallerType, bool RequiresElevation)> apps)
    {
        foreach (var a in apps)
            AddItem(a.Id, a.Name, a.Category, a.DownloadUrl, a.InstallerArgs, a.ExpectedHash, a.InstallerType, a.RequiresElevation);
    }

    public void Clear()
    {
        if (_isRunning) return;
        Items.Clear();
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        if (System.Threading.Interlocked.CompareExchange(ref _runningFlag, 1, 0) != 0) return;
        _isRunning = true;
        try
        {
            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);

            var queued = Items.Where(i => i.Status == QueueItemStatus.Queued).ToList();
            _logger.LogInformation("Starting installation queue: {Count} items", queued.Count);

            // disk space pre-check
            var availMB = _downloadManager.GetAvailableSpaceMB();
            if (availMB > 0 && availMB < 500)
                _logger.LogWarning("Low disk space before queue start: {MB} MB", availMB);

            var index = 0;
            foreach (var item in queued)
            {
                if (_cts.Token.IsCancellationRequested)
                {
                    item.Status = QueueItemStatus.Cancelled;
                    RaiseItemChanged(item);
                    continue;
                }

                // elevation pre-check
                if (item.RequiresElevation && !IsAdministrator())
                {
                    item.Status = QueueItemStatus.Failed;
                    item.ErrorMessage = "Requires administrator privileges — please run PCReady as administrator";
                    item.EndTime = DateTime.Now;
                    _logger.LogWarning("Skipping {App} requires elevation", item.AppName);
                    RaiseItemChanged(item);
                    continue;
                }

                index++;
                item.Progress = 0;
                item.StartTime = DateTime.Now;
                RaiseItemChanged(item);
                RaiseProgress(index, queued.Count);

                try
                {
                    // Step 1: Download if direct URL available
                    if (!string.IsNullOrEmpty(item.DownloadUrl) &&
                        item.InstallerType is not InstallerType.WinGet)
                    {
                        item.Status = QueueItemStatus.Downloading;
                        RaiseItemChanged(item);

                        var ext = item.InstallerType == InstallerType.Msi ? ".msi" : ".exe";
                        var defaultName = $"{SanitizeFileName(item.AppId)}{ext}";
                        var downloadResult = await _downloadManager.DownloadAsync(
                            item.DownloadUrl,
                            item.InstallerFileName ?? defaultName,
                            progress: new Progress<DownloadProgress>(p =>
                            {
                                item.Progress = p.PercentComplete;
                                RaiseItemChanged(item);
                            }),
                            _cts.Token);

                        if (downloadResult.Success)
                        {
                            item.DownloadedFilePath = downloadResult.FilePath;
                            item.Status = QueueItemStatus.Downloaded;
                            RaiseItemChanged(item);

                            // Step 2: Verify hash
                            if (!string.IsNullOrEmpty(item.ExpectedHash))
                            {
                                item.Status = QueueItemStatus.Verifying;
                                RaiseItemChanged(item);

                                var hashOk = await DownloadManager.VerifySha256Async(
                                    downloadResult.FilePath, item.ExpectedHash, _cts.Token);

                                if (!hashOk)
                                {
                                    try { File.Delete(downloadResult.FilePath); } catch {}
                                    item.Status = QueueItemStatus.Failed;
                                    item.ErrorMessage = "Hash verification failed — file may be corrupted";
                                    item.EndTime = DateTime.Now;
                                    RaiseItemChanged(item);
                                    continue;
                                }
                            }
                        }
                        else
                        {
                            item.Status = QueueItemStatus.Failed;
                            item.ErrorMessage = $"Download failed: {downloadResult.ErrorMessage}";
                            item.EndTime = DateTime.Now;
                            RaiseItemChanged(item);
                            continue;
                        }
                    }

                    // Step 3: Install
                    item.Status = QueueItemStatus.Installing;
                    RaiseItemChanged(item);

                    var installer = _installerFactory.GetInstaller(item.InstallerType);
                    var result = await installer.InstallAsync(
                        item.AppId,
                        item.AppName,
                        downloadedFilePath: item.DownloadedFilePath,
                        installerArgs: item.InstallerArgs,
                        progress: new Progress<InstallProgress>(p =>
                        {
                            if (!string.IsNullOrWhiteSpace(p.Message)) item.Log.Add(p.Message);
                            if (p.Status == "Downloading")
                            {
                                item.Status = QueueItemStatus.Downloading;
                            }
                            if (!string.IsNullOrEmpty(p.Status))
                            {
                                item.StatusText = p.Status;
                            }
                            if (p.PercentComplete > 0)
                            {
                                item.Progress = p.PercentComplete;
                            }
                            RaiseItemChanged(item);
                        }),
                        _cts.Token);

                    item.EndTime = DateTime.Now;

                    if (result.Cancelled)
                    {
                        item.Status = QueueItemStatus.Cancelled;
                    }
                    else if (result.AlreadyInstalled)
                    {
                        item.Status = QueueItemStatus.Skipped;
                        item.Log.Add("Already installed");
                    }
                    else if (result.Success)
                    {
                        item.Status = QueueItemStatus.Installed;
                        item.Progress = 100;
                    }
                    else
                    {
                        item.Status = QueueItemStatus.Failed;
                        item.ErrorMessage = result.ErrorMessage;
                        item.RetryCount++;
                    }
                }
                catch (OperationCanceledException)
                {
                    item.Status = QueueItemStatus.Cancelled;
                    item.ErrorMessage = "Cancelled by user";
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error installing {AppName}", item.AppName);
                    item.Status = QueueItemStatus.Failed;
                    item.ErrorMessage = ex.Message;
                    item.RetryCount++;
                }

                RaiseItemChanged(item);
                RaiseProgress(index, queued.Count);
            }

            _logger.LogInformation("Installation queue completed");
            RaiseCompleted();
        }
        finally
        {
            _isRunning = false;
            System.Threading.Interlocked.Exchange(ref _runningFlag, 0);
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(name.Where(c => !invalid.Contains(c)).ToArray());
        if (string.IsNullOrWhiteSpace(safe)) safe = Guid.NewGuid().ToString("N");
        if (safe.Length > 100) safe = safe.Substring(0,100);
        return safe;
    }

    public void Cancel()
    {
        _cts?.Cancel();
        _winGetInstaller.KillCurrentProcess();
        _logger.LogInformation("Installation queue cancellation requested");
    }

    public async Task RetryFailedAsync(CancellationToken ct = default)
    {
        foreach (var item in Items.Where(i => i.Status == QueueItemStatus.Failed))
        {
            item.Status = QueueItemStatus.Queued;
            item.ErrorMessage = null;
            item.Progress = 0;
        }

        await StartAsync(ct);
    }
}

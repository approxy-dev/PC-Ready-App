using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AllInOne.Domain.Installation;
using AllInOne.Infrastructure.Installation;
using Microsoft.Extensions.Logging;

namespace AllInOne.Presentation.ViewModels;

public partial class InstallationQueueViewModel : ObservableObject, IDisposable
{
    private readonly InstallationQueue _queue;
    private readonly ILogger<InstallationQueueViewModel> _logger;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private int _completedCount;

    [ObservableProperty]
    private string _statusText = "No installations in queue";

    [ObservableProperty]
    private double _completionPercent;

    [ObservableProperty]
    private bool _showReport;

    [ObservableProperty]
    private int _reportInstalled;

    [ObservableProperty]
    private int _reportFailed;

    [ObservableProperty]
    private int _reportSkipped;

    [ObservableProperty]
    private int _reportCancelled;

    [ObservableProperty]
    private ObservableCollection<string> _reportSuccessfulApps = [];

    [ObservableProperty]
    private ObservableCollection<string> _reportFailedApps = [];

    public ObservableCollection<InstallationQueueItem> Items => _queue.Items;

    public InstallationQueueViewModel(InstallationQueue queue, ILogger<InstallationQueueViewModel> logger)
    {
        _queue = queue;
        _logger = logger;

        _queue.ItemStatusChanged += OnItemStatusChanged;
        _queue.QueueCompleted += OnQueueCompleted;
        _queue.ProgressChanged += OnProgressChanged;
    }

    public void Unsubscribe()
    {
        _queue.ItemStatusChanged -= OnItemStatusChanged;
        _queue.QueueCompleted -= OnQueueCompleted;
        _queue.ProgressChanged -= OnProgressChanged;
    }

    [RelayCommand]
    private void LoadQueue()
    {
        TotalCount = _queue.TotalCount;
        CompletedCount = _queue.CompletedCount;
        CompletionPercent = TotalCount > 0 ? (double)CompletedCount / TotalCount * 100 : 0;
        StatusText = TotalCount > 0 ? $"{TotalCount} items in queue" : "No installations in queue";
    }

    [RelayCommand]
    private async Task StartInstallation()
    {
        if (_queue.IsRunning) return;

        IsRunning = true;
        ShowReport = false;
        StatusText = "Installing...";

        try
        {
            await _queue.StartAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Installation queue error");
            StatusText = $"Error: {ex.Message}";
        }
        finally
        {
            IsRunning = false;
        }
    }

    [RelayCommand]
    private void CancelInstallation()
    {
        _queue.Cancel();
        StatusText = "Cancelling...";
    }

    [RelayCommand]
    private async Task RetryFailed()
    {
        if (_queue.IsRunning) return;

        IsRunning = true;
        ShowReport = false;
        StatusText = "Retrying failed installations...";

        try
        {
            await _queue.RetryFailedAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Retry failed");
            StatusText = $"Error: {ex.Message}";
        }
        finally
        {
            IsRunning = false;
        }
    }

    [RelayCommand]
    private void ClearQueue()
    {
        if (!_queue.IsRunning)
        {
            _queue.Clear();
            StatusText = "Queue cleared";
            TotalCount = 0;
            CompletedCount = 0;
            ShowReport = false;
        }
    }

    private void OnItemStatusChanged(InstallationQueueItem item)
    {
        TotalCount = _queue.TotalCount;
        CompletedCount = _queue.CompletedCount;
        CompletionPercent = TotalCount > 0 ? (double)CompletedCount / TotalCount * 100 : 0;
    }

    private void OnQueueCompleted()
    {
        IsRunning = false;
        ReportInstalled = Items.Count(i => i.Status == QueueItemStatus.Installed);
        ReportFailed = Items.Count(i => i.Status == QueueItemStatus.Failed);
        ReportSkipped = Items.Count(i => i.Status == QueueItemStatus.Skipped);
        ReportCancelled = Items.Count(i => i.Status == QueueItemStatus.Cancelled);

        ReportSuccessfulApps.Clear();
        ReportFailedApps.Clear();

        foreach (var item in Items.Where(i => i.Status == QueueItemStatus.Installed))
            ReportSuccessfulApps.Add(item.AppName);
        foreach (var item in Items.Where(i => i.Status == QueueItemStatus.Skipped))
            ReportSuccessfulApps.Add($"{item.AppName} (already installed)");
        foreach (var item in Items.Where(i => i.Status == QueueItemStatus.Failed))
            ReportFailedApps.Add($"{item.AppName}: {item.ErrorMessage}");

        ShowReport = true;
        StatusText = $"Complete: {ReportInstalled} installed, {ReportFailed} failed, {ReportSkipped} skipped";

        _logger.LogInformation("Installation report: {Installed} installed, {Failed} failed, {Skipped} skipped",
            ReportInstalled, ReportFailed, ReportSkipped);
    }

    private void OnProgressChanged(int current, int total)
    {
        StatusText = $"Installing {current}/{total}...";
    }

    public void Dispose()
    {
        Unsubscribe();
    }
}

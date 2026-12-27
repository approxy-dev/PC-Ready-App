using System.ComponentModel;
using System.Runtime.CompilerServices;
using AllInOne.Domain.Catalog;

namespace AllInOne.Domain.Installation;

public enum QueueItemStatus
{
    Queued,
    Downloading,
    Downloaded,
    Verifying,
    Installing,
    Installed,
    Failed,
    Cancelled,
    Skipped
}

public sealed class InstallationQueueItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public string AppId { get; set; } = "";
    public string AppName { get; set; } = "";
    public string Category { get; set; } = "";

    private QueueItemStatus _status = QueueItemStatus.Queued;
    public QueueItemStatus Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(IsIndeterminate)); }
    }

    private string? _statusText;
    public string? StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
    }

    private string? _errorMessage;
    public string? ErrorMessage
    {
        get => _errorMessage;
        set { _errorMessage = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
    }

    private int _progress;
    public int Progress
    {
        get => _progress;
        set { _progress = value; OnPropertyChanged(); OnPropertyChanged(nameof(ProgressPercent)); OnPropertyChanged(nameof(StatusDisplay)); OnPropertyChanged(nameof(IsIndeterminate)); }
    }

    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }
    public int RetryCount { get; set; }
    public List<string> Log { get; } = [];

    public string? DownloadUrl { get; set; }
    public string? InstallerArgs { get; set; }
    public string? ExpectedHash { get; set; }
    public string? InstallerFileName { get; set; }
    public string? DownloadedFilePath { get; set; }
    public InstallerType InstallerType { get; set; } = InstallerType.WinGet;
    public bool RequiresElevation { get; set; }

    public string StatusDisplay => Status switch
    {
        QueueItemStatus.Downloading => $"Downloading ({Progress}%)",
        QueueItemStatus.Installing => StatusText ?? "Installing...",
        QueueItemStatus.Installed => "Installed",
        QueueItemStatus.Failed => $"Failed: {ErrorMessage}",
        QueueItemStatus.Cancelled => "Cancelled",
        QueueItemStatus.Skipped => "Already Installed",
        QueueItemStatus.Verifying => "Verifying...",
        QueueItemStatus.Downloaded => "Downloaded",
        _ => "Queued"
    };

    public bool IsBusy => Status is QueueItemStatus.Downloading or QueueItemStatus.Installing or QueueItemStatus.Verifying;
    public bool IsIndeterminate => IsBusy && Progress == 0;

    public double ProgressPercent => Progress;
}

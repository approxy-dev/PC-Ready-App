using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AllInOne.Domain.Catalog;

public enum InstallStatus
{
    Unknown,
    NotInstalled,
    Installed,
    UpdateAvailable
}

public enum InstallerType
{
    WinGet,
    Msi,
    Exe,
    Msix,
    Url,
    Unknown
}

public sealed class AppCatalogEntry : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Description { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string Version { get; set; } = "";
    public string Homepage { get; set; } = "";
    public string IconDomain { get; set; } = "";
    public List<string> Tags { get; set; } = [];

    private InstallStatus _status = InstallStatus.Unknown;
    public InstallStatus Status
    {
        get => _status;
        set
        {
            _status = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(IsDetectedInstalled));
        }
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public bool IsDetectedInstalled => Status == InstallStatus.Installed;

    public InstallerType Installer { get; set; } = InstallerType.WinGet;
    public string? DownloadUrl { get; set; }
    public string? InstallerArgs { get; set; }
    public string? ExpectedHash { get; set; }
    public string? InstallerFileName { get; set; }
    public List<string> Dependencies { get; set; } = [];
    public bool RequiresElevation { get; set; }

    public string DisplayName => Name;
    public string StatusText => Status switch
    {
        InstallStatus.Installed => "Installed",
        InstallStatus.NotInstalled => "Available",
        InstallStatus.UpdateAvailable => "Update Available",
        _ => "Unknown"
    };
}

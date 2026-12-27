using AllInOne.Domain.Catalog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Installation;

public sealed class InstallerFactory
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<InstallerFactory> _logger;

    public InstallerFactory(IServiceProvider serviceProvider, ILogger<InstallerFactory> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public IInstaller GetInstaller(InstallerType type)
    {
        return type switch
        {
            InstallerType.WinGet => _serviceProvider.GetRequiredService<WinGetInstaller>(),
            InstallerType.Msi => _serviceProvider.GetRequiredService<MsiInstaller>(),
            InstallerType.Exe => _serviceProvider.GetRequiredService<ExeInstaller>(),
            _ => _serviceProvider.GetRequiredService<WinGetInstaller>()
        };
    }

    public InstallerType ResolveInstallerType(AppCatalogEntry entry)
    {
        if (entry.Installer != InstallerType.Unknown)
            return entry.Installer;

        if (!string.IsNullOrEmpty(entry.DownloadUrl))
        {
            var url = entry.DownloadUrl.ToLowerInvariant();
            if (url.EndsWith(".msi")) return InstallerType.Msi;
            if (url.EndsWith(".exe")) return InstallerType.Exe;
            if (url.EndsWith(".msix")) return InstallerType.Msix;
        }

        return InstallerType.WinGet;
    }
}

using System.Diagnostics;
using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace AllInOne.Infrastructure.Download;

public sealed class IDMIntegrationService
{
    private readonly ILogger<IDMIntegrationService> _logger;
    public IDMIntegrationService(ILogger<IDMIntegrationService> logger) => _logger = logger;

    public bool IsIDMInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Tonec\Internet Download Manager");
            if (key?.GetValue("ExePath") is string p && File.Exists(p)) return true;
            using var key2 = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\DownloadManager");
            if (key2?.GetValue("ExePath") is string p2 && File.Exists(p2)) return true;
            using var key3 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Tonec\Internet Download Manager");
            if (key3?.GetValue("ExePath") is string p3 && File.Exists(p3)) return true;
            // fallback check Program Files
            var progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if (File.Exists(Path.Combine(progFiles, "Internet Download Manager", "IDMan.exe"))) return true;
            var progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (File.Exists(Path.Combine(progFilesX86, "Internet Download Manager", "IDMan.exe"))) return true;
        } catch {}
        return false;
    }

    public string? GetIDMExePath()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Tonec\Internet Download Manager");
            if (key?.GetValue("ExePath") is string p && File.Exists(p)) return p;
            using var key3 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Tonec\Internet Download Manager");
            if (key3?.GetValue("ExePath") is string p3 && File.Exists(p3)) return p3;
            var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Internet Download Manager", "IDMan.exe");
            if (File.Exists(pf)) return pf;
            var pfx86 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Internet Download Manager", "IDMan.exe");
            if (File.Exists(pfx86)) return pfx86;
        } catch {}
        return null;
    }

    public bool SendToIDM(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        var exe = GetIDMExePath();
        if (exe == null) return false;
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = true };
            psi.ArgumentList.Add("/d");
            psi.ArgumentList.Add(url);
            Process.Start(psi);
            _logger.LogInformation("Sent to IDM: {Url}", url);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send to IDM");
            return false;
        }
    }
}

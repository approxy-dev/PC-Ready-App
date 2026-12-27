using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using AllInOne.Application.DTOs;

namespace AllInOne.Infrastructure.Windows;

public sealed class SystemInfoService
{
    public SystemInfoDto GetSystemInfo()
    {
        var os = GetOperatingSystem();
        var arch = Environment.Is64BitOperatingSystem ? "x64" : "x86";

        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            arch = "ARM64";

        return new SystemInfoDto
        {
            WindowsVersion = os,
            WindowsBuild = GetBuildNumber(),
            Architecture = arch,
            ComputerName = Environment.MachineName,
            UserName = Environment.UserName,
            ProcessorName = GetProcessorName(),
            TotalMemoryGB = GetTotalMemoryGB(),
            FreeDiskGB = GetFreeDiskGB(),
            IsAdministrator = GetIsAdministrator()
        };
    }

    private static string GetOperatingSystem()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Caption FROM Win32_OperatingSystem");
            foreach (var obj in searcher.Get())
            {
                return obj["Caption"]?.ToString() ?? "Windows (Unknown)";
            }
        }
        catch { }

        return Environment.OSVersion.VersionString;
    }

    private static string GetBuildNumber()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT BuildNumber FROM Win32_OperatingSystem");
            foreach (var obj in searcher.Get())
            {
                return obj["BuildNumber"]?.ToString() ?? "";
            }
        }
        catch { }

        return "";
    }

    private static string GetProcessorName()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor");
            foreach (var obj in searcher.Get())
            {
                return obj["Name"]?.ToString() ?? "Unknown Processor";
            }
        }
        catch { }

        return "Unknown Processor";
    }

    private static long GetTotalMemoryGB()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");
            foreach (var obj in searcher.Get())
            {
                if (obj["TotalPhysicalMemory"] is ulong bytes)
                    return (long)(bytes / (1024 * 1024 * 1024));
            }
        }
        catch { }

        return 0;
    }

    private static long GetFreeDiskGB()
    {
        try
        {
            var drive = new DriveInfo("C");
            return drive.AvailableFreeSpace / (1024 * 1024 * 1024);
        }
        catch { }

        return 0;
    }

    private static bool GetIsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }
}

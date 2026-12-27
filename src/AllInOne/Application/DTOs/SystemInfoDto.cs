namespace AllInOne.Application.DTOs;

public sealed class SystemInfoDto
{
    public string WindowsVersion { get; set; } = "";
    public string WindowsBuild { get; set; } = "";
    public string Architecture { get; set; } = "";
    public string ComputerName { get; set; } = "";
    public string UserName { get; set; } = "";
    public string ProcessorName { get; set; } = "";
    public long TotalMemoryGB { get; set; }
    public long FreeDiskGB { get; set; }
    public bool IsAdministrator { get; set; }
}

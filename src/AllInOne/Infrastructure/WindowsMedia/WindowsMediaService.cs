using AllInOne.Domain.Windows;

namespace AllInOne.Infrastructure.WindowsMedia;

public sealed class WindowsMediaService
{
    public IReadOnlyList<WindowsMediaVariant> GetVariants() => new List<WindowsMediaVariant>
    {
        new() { Name="Windows 11 Pro", MassgravePath="/windows_11_links", Description="Windows 11 Pro — direct ISO, Consumer (includes Pro), x64, en-US. N/KN excluded.", IconGlyph="\xE770;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows 10 Pro", MassgravePath="/windows_10_links", Description="Windows 10 Pro 22H2 — direct ISO, Consumer, x64, en-US. Business also contains Pro.", IconGlyph="\xE770;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows 8.1 Pro", MassgravePath="/windows_8.1_links", Description="Windows 8.1 Pro with Update 3 — direct ISO, x64, en-US. Pro only, no N/K.", IconGlyph="\xE770;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows 8 Pro", MassgravePath="/windows_8_links", Description="Windows 8 Pro — direct ISO, x64, en-US.", IconGlyph="\xE770;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows 7 Professional", MassgravePath="/windows_7_links", Description="Windows 7 Professional — direct ISO, x64, en-US. Also Home/Starter but Pro only here.", IconGlyph="\xE770;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows Vista Business", MassgravePath="/windows_vista__links", Description="Windows Vista Business (Pro equivalent) — direct ISO, x64, en-US.", IconGlyph="\xE770;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows XP Professional", MassgravePath="/windows_xp_links", Description="Windows XP Professional — direct ISO, x86, en-US. x64 rare.", IconGlyph="\xE770;", Edition="Pro", Arch="x86", Language="en-US" },
        new() { Name="Windows 10/11 LTSC", MassgravePath="/windows_ltsc_links", Description="Enterprise LTSC 2021/2024/IoT — Pro-family, x64, en-US.", IconGlyph="\xE9F3;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows Server", MassgravePath="/windows-server-links", Description="Windows Server 2025/2022 — Standard (Pro-ish), x64, en-US.", IconGlyph="\xE968;", Edition="Pro", Arch="x64", Language="en-US" },
        new() { Name="Windows ARM64", MassgravePath="/windows_arm_links", Description="Windows 11 ARM64 Pro — Snapdragon/X Elite, ARM64, en-US.", IconGlyph="\xE7F4;", Edition="Pro", Arch="ARM64", Language="en-US" },
    };

    // Legacy alias for older ViewModels
    public IReadOnlyList<WindowsMediaVariant> GetProVariants() => GetVariants();
}

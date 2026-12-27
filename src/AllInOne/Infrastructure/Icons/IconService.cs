using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Icons;

public sealed class IconService
{
    private readonly ILogger<IconService> _logger;
    private readonly HttpClient _httpClient;
    private static readonly Dictionary<string, BitmapImage> _memoryCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> _embeddedIcons = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _pendingFetches = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Assembly _assembly = Assembly.GetExecutingAssembly();
    private static readonly Dictionary<string, string> _catalogDomainMap = new(StringComparer.OrdinalIgnoreCase);

    private static string CacheDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCReady", "icons");
    private static string LegacyCacheDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllInOne", "icons");

    public void SetCatalogDomains(Dictionary<string, string> map)
    {
        lock (_catalogDomainMap)
        {
            _catalogDomainMap.Clear();
            foreach (var kv in map) _catalogDomainMap[kv.Key] = kv.Value;
        }
    }

    public IconService(ILogger<IconService> logger)
    {
        _logger = logger;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        Directory.CreateDirectory(CacheDirectory);
        CacheEmbeddedResourceNames();
    }

    private static void CacheEmbeddedResourceNames()
    {
        foreach (var name in _assembly.GetManifestResourceNames())
        {
            if (name.Contains("Assets.Icons.") && name.EndsWith(".png"))
                _embeddedIcons[name] = name;
        }
    }

    public async Task EnsureIconsCachedAsync(IEnumerable<string> appIds, CancellationToken ct = default)
    {
        var ids = appIds.ToList();
        var toDownload = new List<string>();

        foreach (var id in ids)
        {
            if (ct.IsCancellationRequested) break;
            var path = GetCachePath(id);
            if (!File.Exists(path))
                toDownload.Add(id);
        }

        if (toDownload.Count == 0) return;

        _logger.LogInformation("Downloading {Count} app icons", toDownload.Count);

        var sem = new SemaphoreSlim(4);
        var tasks = toDownload.Select(async id =>
        {
            await sem.WaitAsync(ct);
            try { await DownloadIconAsync(id, ct); }
            catch (Exception ex) { _logger.LogDebug(ex, "Failed to download icon for {Id}", id); }
            finally { sem.Release(); }
        });

        await Task.WhenAll(tasks);
        _logger.LogInformation("Icon download complete");
    }

    public BitmapImage? GetIcon(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return null;

        lock (_memoryCache)
        {
            if (_memoryCache.TryGetValue(appId, out var cached))
                return cached;
        }

        // Layer 1: embedded resource (bundled offline assets — fastest, always available)
        var embedded = GetEmbeddedIcon(appId);
        if (embedded is not null)
        {
            lock (_memoryCache) _memoryCache[appId] = embedded;
            return embedded;
        }

        // Layer 2: disk cache (previously downloaded)
        var path = GetCachePath(appId);
        if (File.Exists(path))
        {
            var image = LoadImageFromFile(path);
            if (image is not null)
            {
                lock (_memoryCache) _memoryCache[appId] = image;
                return image;
            }
            try { File.Delete(path); } catch { /* ignore */ }
        }

        // Layer 3: kick off a background favicon fetch so the icon self-heals for
        // apps that are not part of the bundled catalog (e.g. winget search results).
        EnsureIconCached(appId);

        return null;
    }

    public void EnsureIconCached(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return;

        lock (_pendingFetches)
        {
            if (!_pendingFetches.Add(appId))
                return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await EnsureIconsCachedAsync(new[] { appId });
                CacheDownloadedIcon(appId);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Background icon fetch failed for {Id}", appId);
            }
            finally
            {
                lock (_pendingFetches)
                {
                    _pendingFetches.Remove(appId);
                }
            }
        });
    }

    private void CacheDownloadedIcon(string appId)
    {
        var path = GetCachePath(appId);
        if (!File.Exists(path)) return;

        try
        {
            var image = LoadImageFromFile(path);
            if (image is null)
            {
                File.Delete(path);
                return;
            }
            lock (_memoryCache) _memoryCache[appId] = image;
        }
        catch
        {
            try { File.Delete(path); } catch { /* ignore */ }
        }
    }

    public string GetIconUrl(string appId, string? catalogDomain = null)
    {
        return $"https://www.google.com/s2/favicons?domain={GetIconDomain(appId, catalogDomain)}&sz=128";
    }

    private async Task DownloadIconAsync(string appId, CancellationToken ct)
    {
        string? catalogDomain = null;
        lock (_catalogDomainMap) _catalogDomainMap.TryGetValue(appId, out catalogDomain);
        var url = GetIconUrl(appId, catalogDomain);
        var path = GetCachePath(appId);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var bytes = await _httpClient.GetByteArrayAsync(url, ct);
                // Google s2 can return 1x1 stubs or HTML error pages — validate before caching.
                if (bytes.Length is > 32 && IsImageBytes(bytes))
                {
                    await File.WriteAllBytesAsync(path, bytes, ct);
                    _logger.LogDebug("Downloaded icon for {Id} ({Size} bytes)", appId, bytes.Length);
                    return;
                }
                _logger.LogDebug("Discarded invalid icon payload for {Id} ({Size} bytes)", appId, bytes.Length);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogDebug(ex, "HTTP error downloading icon for {Id} (attempt {Attempt})", appId, attempt + 1);
                if (attempt < 1)
                    await Task.Delay(2000, ct);
            }
            catch (TaskCanceledException)
            {
                throw;
            }
        }
    }

    private static bool IsImageBytes(byte[] bytes)
    {
        if (bytes.Length < 8) return false;
        // PNG, JPEG or ICO magic
        return (bytes[0] == 0x89 && bytes[1] == 0x50)
            || (bytes[0] == 0xFF && bytes[1] == 0xD8)
            || (bytes[0] == 0x00 && bytes[1] == 0x00);
    }

    private static BitmapImage? LoadImageFromFile(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.DecodePixelWidth = 64;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static BitmapImage? GetEmbeddedIcon(string appId)
    {
        var safe = string.Join("_", appId.Split(Path.GetInvalidFileNameChars()));
        var resourceName = $"AllInOne.Assets.Icons.{safe}.png";

        if (!_embeddedIcons.ContainsKey(resourceName))
            return null;

        var stream = _assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.DecodePixelWidth = 64;
            image.EndInit();
            image.Freeze();
            stream.Dispose();
            return image;
        }
        catch
        {
            stream.Dispose();
            return null;
        }
    }

    private static string GetCachePath(string appId)
    {
        var safe = string.Join("_", appId.Split(Path.GetInvalidFileNameChars()));
        return Path.Combine(CacheDirectory, $"{safe}.png");
    }

    private static string GetIconDomain(string appId, string? catalogDomain = null)
    {
        if (!string.IsNullOrWhiteSpace(catalogDomain))
            return catalogDomain;

        return appId switch
        {
            "Google.Chrome" => "google.com",
            "Mozilla.Firefox" => "mozilla.org",
            "Microsoft.Edge" => "microsoft.com",
            "Brave.Brave" => "brave.com",
            "Opera.Opera" => "opera.com",
            "TorProject.TorBrowser" => "torproject.org",
            "Discord.Discord" => "discord.com",
            "Telegram.TelegramDesktop" => "telegram.org",
            "OpenWhisperSystems.Signal" => "signal.org",
            "SlackTechnologies.Slack" => "slack.com",
            "Microsoft.Teams" => "teams.microsoft.com",
            "Zoom.Zoom" => "zoom.us",
            "VideoLAN.VLC" => "videolan.org",
            "Spotify.Spotify" => "spotify.com",
            "Apple.iTunes" => "apple.com",
            "PeterPawlowski.foobar2000" => "foobar2000.org",
            "clsid2.mpc-hc" => "mpc-hc.org",
            "OBSProject.OBSStudio" => "obsproject.com",
            "HandBrake.HandBrake" => "handbrake.fr",
            "Audacity.Audacity" => "audacityteam.org",
            "BlenderFoundation.Blender" => "blender.org",
            "GIMP.GIMP" => "gimp.org",
            "KDE.Krita" => "krita.org",
            "Inkscape.Inkscape" => "inkscape.org",
            "dotPDN.PaintDotNet" => "getpaint.net",
            "ShareX.ShareX" => "getsharex.com",
            "Greenshot.Greenshot" => "getgreenshot.org",
            "Microsoft.VisualStudioCode" => "code.visualstudio.com",
            "Microsoft.VisualStudio.2022.Community" => "visualstudio.microsoft.com",
            "Microsoft.VisualStudio.2022.BuildTools" => "visualstudio.microsoft.com",
            "JetBrains.IntelliJIDEA.Community" => "jetbrains.com",
            "JetBrains.PyCharm.Community" => "jetbrains.com",
            "JetBrains.WebStorm" => "jetbrains.com",
            "SublimeHQ.SublimeText.4" => "sublimetext.com",
            "Git.Git" => "git-scm.com",
            "GitHub.GitHubDesktop" => "desktop.github.com",
            "OpenJS.NodeJS.LTS" => "nodejs.org",
            "Python.Python.3.13" => "python.org",
            "Microsoft.PowerShell" => "microsoft.com",
            "Docker.DockerDesktop" => "docker.com",
            "Microsoft.WindowsTerminal" => "microsoft.com",
            "Postman.Postman" => "postman.com",
            "Insomnia.Insomnia" => "insomnia.rest",
            "PuTTY.PuTTY" => "putty.org",
            "WinSCP.WinSCP" => "winscp.net",
            "cURL.cURL" => "curl.se",
            "7zip.7zip" => "7-zip.org",
            "mcmilk.7zip-zstd" => "github.com",
            "Giorgiotani.Peazip" => "peazip.org",
            "Bandisoft.Bandizip" => "bandisoft.com",
            "RARLab.WinRAR" => "win-rar.com",
            "voidtools.Everything" => "voidtools.com",
            "Microsoft.PowerToys" => "microsoft.com",
            "Notepad++.Notepad++" => "notepad-plus-plus.org",
            "Flow-Launcher.Flow-Launcher" => "flow-launcher.com",
            "AutoHotkey.AutoHotkey" => "autohotkey.com",
            "File-New-Project.EarTrumpet" => "eartrumpet.app",
            "Ditto.Ditto" => "ditto-cp.com",
            "Rufus.Rufus" => "rufus.ie",
            "Microsoft.Sysinternals.ProcessExplorer" => "learn.microsoft.com",
            "Microsoft.Sysinternals.ProcessMonitor" => "learn.microsoft.com",
            "CPUID.CPU-Z" => "cpuid.com",
            "CPUID.HWMonitor" => "cpuid.com",
            "TechPowerUp.GPU-Z" => "techpowerup.com",
            "CrystalDewWorld.CrystalDiskInfo" => "crystalmark.info",
            "CrystalDewWorld.CrystalDiskMark" => "crystalmark.info",
            "Bitwarden.Bitwarden" => "bitwarden.com",
            "AgileBits.1Password" => "1password.com",
            "DominikReichl.KeePass" => "keepass.info",
            "Malwarebytes.Malwarebytes" => "malwarebytes.com",
            "Cisco.ClamAV" => "clamav.net",
            "Dashlane.Dashlane" => "dashlane.com",
            "WiresharkFoundation.Wireshark" => "wireshark.org",
            "OpenVPNTechnologies.OpenVPN" => "openvpn.net",
            "WireGuard.WireGuard" => "wireguard.com",
            "Cloudflare.Warp" => "cloudflare.com",
            "NordSecurity.NordVPN" => "nordvpn.com",
            "ExpressVPN.ExpressVPN" => "expressvpn.com",
            "TeamViewer.TeamViewer" => "teamviewer.com",
            "AnyDesk.AnyDesk" => "anydesk.com",
            "Parsec.Parsec" => "parsec.app",
            "Oracle.VirtualBox" => "virtualbox.org",
            "Sandboxie.Plus" => "sandboxie.com",
            "Valve.Steam" => "steampowered.com",
            "EpicGames.EpicGamesLauncher" => "epicgames.com",
            "GOG.Galaxy" => "gog.com",
            "Blizzard.BattleNet" => "battle.net",
            "TheDocumentFoundation.LibreOffice" => "libreoffice.org",
            "Adobe.Acrobat.Reader.64-bit" => "adobe.com",
            "Notion.Notion" => "notion.so",
            "Obsidian.Obsidian" => "obsidian.md",
            "Logitech.Options" => "logitech.com",
            "Piriform.CCleaner" => "ccleaner.com",
            "BleachBit.BleachBit" => "bleachbit.org",
            _ => "example.com"
        };
    }
}

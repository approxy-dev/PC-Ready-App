using System.IO;
using System.Text.Json;
using AllInOne.Domain.Settings;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Storage;

public sealed class SettingsStorage
{
    private readonly ILogger<SettingsStorage> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCReady");

    private static string SettingsFilePath =>
        Path.Combine(SettingsDirectory, "settings.json");

    private static string LegacySettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllInOne");

    public SettingsStorage(ILogger<SettingsStorage> logger)
    {
        _logger = logger;
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                _logger.LogInformation("No settings file found, using defaults");
                return new AppSettings();
            }

            var json = File.ReadAllText(SettingsFilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            _logger.LogDebug("Settings loaded from {Path}", SettingsFilePath);
            if (settings is null) return new AppSettings();

            // ----- Machine isolation -----
            var defaultDir = new AppSettings().DownloadDirectory;
            var currentUser = Environment.UserName;
            var originalDir = settings.DownloadDirectory ?? "";
            var dir = originalDir;
            bool sanitized = false;
            try
            {
                // Detect legacy folder
                if (dir.IndexOf("AllInOne", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _logger.LogInformation("Migrating legacy DownloadDirectory '{Old}' -> '{New}'", dir, defaultDir);
                    settings.DownloadDirectory = defaultDir;
                    sanitized = true;
                }
                // Detect absolute path belonging to different user:
                else if (!string.IsNullOrWhiteSpace(dir))
                {
                    var normalizedDir = dir.Replace('/', '\\');
                    var usersMarker = "\\Users\\";
                    var idx = normalizedDir.IndexOf(usersMarker, StringComparison.OrdinalIgnoreCase);
                    if (idx >= 0)
                    {
                        var after = normalizedDir.Substring(idx + usersMarker.Length);
                        var sep = after.IndexOf('\\');
                        var pathUser = sep >= 0 ? after.Substring(0, sep) : after;
                        if (!string.IsNullOrWhiteSpace(pathUser) && !pathUser.Equals(currentUser, StringComparison.OrdinalIgnoreCase))
                        {
                            _logger.LogWarning("DownloadDirectory belongs to different user '{Other}' (current '{Current}'), resetting to default '{Default}'", pathUser, currentUser, defaultDir);
                            settings.DownloadDirectory = defaultDir;
                            sanitized = true;
                        }
                        else if (!Directory.Exists(dir) && Path.IsPathRooted(dir) && dir.IndexOf(currentUser, StringComparison.OrdinalIgnoreCase) < 0 && !dir.StartsWith(defaultDir, StringComparison.OrdinalIgnoreCase))
                        {
                            if (dir.StartsWith("C:\\Users\\", StringComparison.OrdinalIgnoreCase))
                            {
                                settings.DownloadDirectory = defaultDir;
                                sanitized = true;
                            }
                        }
                    }
                }

                settings.MaxConcurrentDownloads = settings.MaxConcurrentDownloads;
                settings.RetryCount = settings.RetryCount;
                settings.TimeoutSeconds = settings.TimeoutSeconds;
            }
            catch (Exception ex2)
            {
                _logger.LogDebug(ex2, "DownloadDirectory isolation check failed, using deserialized value");
            }

            // Persist sanitized value so next launch on this machine doesn't re-trigger
            if (sanitized && !string.Equals(originalDir, settings.DownloadDirectory, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Directory.CreateDirectory(SettingsDirectory);
                    var sanitizedJson = JsonSerializer.Serialize(settings, JsonOptions);
                    var tmp = SettingsFilePath + ".tmp";
                    File.WriteAllText(tmp, sanitizedJson);
                    File.Move(tmp, SettingsFilePath, overwrite: true);
                    _logger.LogInformation("Sanitized DownloadDirectory persisted to {Path}", SettingsFilePath);
                }
                catch (Exception ex3)
                {
                    _logger.LogDebug(ex3, "Failed to persist sanitized settings");
                }
            }

            return settings;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load settings, using defaults");
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    var backup = SettingsFilePath + ".corrupt." + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Move(SettingsFilePath, backup, overwrite: true);
                    _logger.LogWarning("Corrupt settings backed up to {Backup}", backup);
                }
            } catch {}
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var tempPath = SettingsFilePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsFilePath, overwrite: true);
            _logger.LogDebug("Settings saved to {Path}", SettingsFilePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save settings");
        }
    }
}

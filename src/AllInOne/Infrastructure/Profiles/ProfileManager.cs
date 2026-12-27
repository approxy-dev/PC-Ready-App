using System.IO;
using System.Text.Json;
using AllInOne.Domain.Profiles;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Profiles;

public sealed class ProfileManager
{
    private readonly ILogger<ProfileManager> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string ProfilesDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCReady", "profiles");

    public ProfileManager(ILogger<ProfileManager> logger)
    {
        _logger = logger;
    }

    public List<Profile> GetAllProfiles()
    {
        var profiles = new List<Profile>(GetBuiltinProfiles());
        profiles.AddRange(GetCustomProfiles());
        return profiles;
    }

    public void SaveProfile(Profile profile)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(profile.Name))
            {
                _logger.LogWarning("Profile save rejected: empty name");
                return;
            }
            if (profile.Name.Length > 80) profile.Name = profile.Name.Trim().Substring(0,80);
            Directory.CreateDirectory(ProfilesDirectory);
            var fileName = SanitizeFileName(profile.Name) + ".json";
            var path = Path.Combine(ProfilesDirectory, fileName);
            var full = Path.GetFullPath(path);
            var baseDir = Path.GetFullPath(ProfilesDirectory);
            if (!full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Profile save blocked: traversal attempt {Name}", profile.Name);
                return;
            }
            var json = JsonSerializer.Serialize(profile, JsonOptions);
            var tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
            _logger.LogInformation("Profile saved: {Name}", profile.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save profile {Name}", profile.Name);
        }
    }

    public void DeleteProfile(string name)
    {
        try
        {
            var fileName = SanitizeFileName(name) + ".json";
            var path = Path.Combine(ProfilesDirectory, fileName);
            if (File.Exists(path))
            {
                File.Delete(path);
                _logger.LogInformation("Profile deleted: {Name}", name);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete profile {Name}", name);
        }
    }

    public Profile? LoadProfile(string name)
    {
        try
        {
            var fileName = SanitizeFileName(name) + ".json";
            var path = Path.Combine(ProfilesDirectory, fileName);
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<Profile>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load profile {Name}", name);
            return null;
        }
    }

    private List<Profile> GetCustomProfiles()
    {
        var profiles = new List<Profile>();
        try
        {
            if (!Directory.Exists(ProfilesDirectory)) return profiles;

            foreach (var file in Directory.GetFiles(ProfilesDirectory, "*.json"))
            {
                try
                {
                    var json = File.ReadAllText(file);
                    var profile = JsonSerializer.Deserialize<Profile>(json, JsonOptions);
                    if (profile is not null)
                        profiles.Add(profile);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to load profile from {File}", file);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate profiles directory");
        }

        return profiles;
    }

    private static List<Profile> GetBuiltinProfiles()
    {
        return
        [
            
            new Profile
            {
                Name = "Student",
                Description = "Productivity and study essentials",
                IsBuiltin = true,
                Icon = "\xE8A6",
                AppIds =
                [
                    "Google.Chrome",
                    "Microsoft.VisualStudioCode",
                    "TheDocumentFoundation.LibreOffice",
                    "VideoLAN.VLC",
                    "7zip.7zip",
                    "Zoom.Zoom",
                    "Notion.Notion",
                    "Ankitects.Anki",
                    "DigitalScholar.Zotero",
                    "Obsidian.Obsidian",
                    "SumatraPDF.SumatraPDF"
                ]
            },
            new Profile
            {
                Name = "Gamer",
                Description = "Gaming platforms and streaming tools",
                IsBuiltin = true,
                Icon = "\xE7FC",
                AppIds =
                [
                    "Valve.Steam",
                    "Discord.Discord",
                    "OBSProject.OBSStudio",
                    "7zip.7zip",
                    "Google.Chrome",
                    "EpicGames.EpicGamesLauncher",
                    "GOG.Galaxy",
                    "Ubisoft.Connect",
                    "Playnite.Playnite",
                    "Nvidia.GeForceExperience"
                ]
            },
          
            new Profile
            {
                Name = "Mobile Developer",
                Description = "Android & cross-platform mobile stack — Studio, JDK, Kotlin, Flutter, SDK tools",
                IsBuiltin = true,
                Icon = "\xE8F2",
                AppIds =
                [
                    "Google.AndroidStudio",
                    "Microsoft.OpenJDK.21",
                    "EclipseAdoptium.Temurin.17.JDK",
                    "Google.PlatformTools",
                    "Google.AndroidNDK",
                    "Gradle.Gradle",
                    "JetBrains.Kotlin",
                    "Google.Flutter",
                    "Dart.DartSDK",
                    "Git.Git",
                    "GitHub.cli",
                    "Microsoft.VisualStudioCode",
                    "Postman.Postman",
                    "Scrcpy.Scrcpy"
                ]
            },

            new Profile
            {
                Name = "Data / Python",
                Description = "Python, datasci & DB — Python 3.13/12, Jupyter, Anaconda-style, DBs",
                IsBuiltin = true,
                Icon = "\xE9D2",
                AppIds =
                [
                    "Python.Python.3.13",
                    "Python.Python.3.12",
                    "Microsoft.VisualStudioCode",
                    "JetBrains.DataSpell",
                    "DBeaver.DBeaver.Community",
                    "Oracle.MySQLWorkbench",
                    "dpage.pgAdmin",
                    "Docker.DockerDesktop",
                    "Git.Git",
                    "Microsoft.PowerShell",
                    "Anysphere.Cursor"
                ]
            },
      
            new Profile
            {
                Name = "Technician",
                Description = "Clean Windows — browsers, Office, drivers, utilities after formatting",
                IsBuiltin = true,
                Icon = "\xE90F",
                AppIds =
                [
                    "Google.Chrome",
                    "Mozilla.Firefox",
                    "7zip.7zip",
                    "VideoLAN.VLC",
                    "TheDocumentFoundation.LibreOffice",
                    "Adobe.Acrobat.Reader.64-bit",
                    "SumatraPDF.SumatraPDF",
                    "Bitwarden.Bitwarden",
                    "Notepad++.Notepad++",
                    "Rufus.Rufus",
                    "AnyDesk.AnyDesk",                   
                    "Zoom.Zoom",                
                    "Malwarebytes.Malwarebytes"
                ]
            }
        ];
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "profile_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        var trimmed = name.Trim();
        if (trimmed.Length > 80) trimmed = trimmed.Substring(0, 80);
        // whitelist: letters, numbers, space, _ - ( ), no dots or path separators
        var allowed = trimmed.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-' || c == '(' || c == ')').ToArray();
        var sanitized = new string(allowed).Trim();
        // collapse multiple spaces
        while (sanitized.Contains("  ")) sanitized = sanitized.Replace("  ", " ");
        if (string.IsNullOrWhiteSpace(sanitized)) sanitized = "profile_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        // block reserved names
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","LPT1","LPT2","." ,".." };
        if (reserved.Contains(sanitized)) sanitized = "profile_" + sanitized;
        // ensure no traversal
        sanitized = Path.GetFileName(sanitized);
        return sanitized;
    }
}

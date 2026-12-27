using System.IO;
using System.Reflection;
using System.Text.Json;
using AllInOne.Domain.Catalog;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.Catalog;

public sealed class CatalogLoader
{
    private readonly ILogger<CatalogLoader> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    private static string CacheDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCReady");

    private static string CacheFilePath =>
        Path.Combine(CacheDirectory, "catalog.json");

    private static string LegacyCacheDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllInOne");

    public CatalogLoader(ILogger<CatalogLoader> logger)
    {
        _logger = logger;
    }

    public AppCatalogManifest Load()
    {
        var manifest = LoadFromEmbeddedResource();

        // Persist a sanitized snapshot only — never machine-specific runtime state.
        // Status/IsSelected/Category are per-machine/per-session and must not leak
        // to another PC via a copied cache file or stale LocalAppData.
        TryCacheSanitizedToDisk(manifest);

        return manifest;
    }

    private AppCatalogManifest LoadFromEmbeddedResource()
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("app_catalog.json", StringComparison.OrdinalIgnoreCase));

            if (resourceName is null)
            {
                _logger.LogWarning("Embedded catalog resource not found, using empty catalog");
                return new AppCatalogManifest();
            }

            using var stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                _logger.LogWarning("Failed to open catalog resource stream");
                return new AppCatalogManifest();
            }

            using var reader = new StreamReader(stream);
            var json = reader.ReadToEnd();
            var manifest = JsonSerializer.Deserialize<AppCatalogManifest>(json, JsonOptions);

            if (manifest is null)
            {
                _logger.LogWarning("Failed to deserialize catalog");
                return new AppCatalogManifest();
            }

            var totalApps = manifest.Categories.Values.Sum(c => c.Count);
            _logger.LogInformation("Catalog loaded: {Version}, {Categories} categories, {Apps} applications",
                manifest.CatalogVersion, manifest.Categories.Count, totalApps);

            return manifest;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load catalog from embedded resource");
            return new AppCatalogManifest();
        }
    }

    private void TryCacheSanitizedToDisk(AppCatalogManifest manifest)
    {
        try
        {
            Directory.CreateDirectory(CacheDirectory);
            // Build a machine-agnostic copy: strip Status/IsSelected and per-runtime Category
            var sanitized = new AppCatalogManifest
            {
                SchemaVersion = manifest.SchemaVersion,
                CatalogVersion = manifest.CatalogVersion,
                LastUpdated = manifest.LastUpdated,
                Categories = new Dictionary<string, List<AppCatalogEntry>>(StringComparer.OrdinalIgnoreCase)
            };
            foreach (var kvp in manifest.Categories)
            {
                var clean = kvp.Value.Select(e => new AppCatalogEntry
                {
                    Id = e.Id,
                    Name = e.Name,
                    Category = "", // category is dict key, not per-entry persisted
                    Description = e.Description,
                    Publisher = e.Publisher,
                    Version = e.Version,
                    Homepage = e.Homepage,
                    IconDomain = e.IconDomain,
                    Tags = new List<string>(e.Tags),
                    Status = InstallStatus.Unknown,
                    IsSelected = false,
                    Installer = e.Installer,
                    DownloadUrl = e.DownloadUrl,
                    InstallerArgs = e.InstallerArgs,
                    ExpectedHash = e.ExpectedHash,
                    InstallerFileName = e.InstallerFileName,
                    Dependencies = new List<string>(e.Dependencies),
                    RequiresElevation = e.RequiresElevation
                }).ToList();
                sanitized.Categories[kvp.Key] = clean;
            }

            var json = JsonSerializer.Serialize(sanitized, new JsonSerializerOptions(JsonOptions) { WriteIndented = false });
            File.WriteAllText(CacheFilePath, json);
            _logger.LogDebug("Sanitized catalog cached to {Path} ({Count} categories)", CacheFilePath, sanitized.Categories.Count);

            // Clean up stale large legacy cache that might have contained Status
            try
            {
                var legacyPath = Path.Combine(LegacyCacheDirectory, "catalog.json");
                if (File.Exists(legacyPath))
                    File.Delete(legacyPath);
            }
            catch { }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to cache sanitized catalog to disk");
        }
    }

    // Backward compat: keep old name as wrapper that sanitizes
    private void TryCacheToDisk(AppCatalogManifest manifest) => TryCacheSanitizedToDisk(manifest);
}

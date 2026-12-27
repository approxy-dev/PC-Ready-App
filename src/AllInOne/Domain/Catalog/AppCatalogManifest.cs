using AllInOne.Domain.Catalog;

namespace AllInOne.Infrastructure.Catalog;

public sealed class AppCatalogManifest
{
    public int SchemaVersion { get; set; } = 1;
    public string CatalogVersion { get; set; } = "1.0.0";
    public Dictionary<string, List<AppCatalogEntry>> Categories { get; set; } = new();
    public DateTime? LastUpdated { get; set; }

    public List<AppCatalogEntry> GetAllApps()
    {
        return Categories
            .SelectMany(kvp => kvp.Value.Select(a => { a.Category = kvp.Key; return a; }))
            .OrderBy(a => a.Category)
            .ThenBy(a => a.Name)
            .ToList();
    }

    public int TotalAppCount => Categories.Values.Sum(c => c.Count);
}

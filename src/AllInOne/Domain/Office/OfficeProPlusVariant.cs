namespace AllInOne.Domain.Office;

public sealed class OfficeProPlusVariant
{
    public string ProductId { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Version { get; init; } = "O16GA";
    public string Guid { get; init; } = "492350f6-3a01-4f97-b9c0-c7c6ddf67d60";
    public string[] IncludedApps { get; init; } = [];
    public string Language { get; init; } = "en-us";
    public bool HasOffline { get; init; } = true;
    public string GetOnlineUrl(string platform) =>
        $"https://c2rsetup.officeapps.live.com/c2r/download.aspx?ProductreleaseID={ProductId}&platform={platform}&language={Language}&version={Version}";
    public string? GetOfflineUrl() =>
        HasOffline ? $"https://officecdn.microsoft.com/db/{Guid}/media/{Language}/{ProductId}.img" : null;
    public string OnlineX64Url => GetOnlineUrl("x64");
    public string OnlineX86Url => GetOnlineUrl("x86");
    public string? OfflineUrl => GetOfflineUrl();
    public string IncludedAppsDisplay => string.Join(", ", IncludedApps);
}

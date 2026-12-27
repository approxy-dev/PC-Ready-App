using AllInOne.Domain.Office;

namespace AllInOne.Infrastructure.Office;

public sealed class OfficeC2rService
{
    private static readonly HashSet<string> AllowedProductIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "O365ProPlusRetail","ProPlus2024Retail","ProPlus2021Retail","ProPlus2019Retail","ProPlusRetail"
    };
    private static readonly HashSet<string> AllowedGuids = new(StringComparer.OrdinalIgnoreCase)
    {
        "492350f6-3a01-4f97-b9c0-c7c6ddf67d60",
        "39168d7e-077b-48e7-872c-b232c3e72675"
    };

    public IReadOnlyList<OfficeProPlusVariant> GetProPlusVariants() => new List<OfficeProPlusVariant>
    {
        new() { ProductId="O365ProPlusRetail", DisplayName="Microsoft 365 ProPlus", Version="O16GA", Guid="492350f6-3a01-4f97-b9c0-c7c6ddf67d60", HasOffline=true, IncludedApps=["Access","Excel","Lync","OneNote","Outlook","PowerPoint","Publisher","Word","OneDrive"] },
        new() { ProductId="ProPlus2024Retail", DisplayName="Office 2024 ProPlus", Version="O16GA", Guid="492350f6-3a01-4f97-b9c0-c7c6ddf67d60", HasOffline=true, IncludedApps=["Access","Excel","OneNote","Outlook","PowerPoint","Word","OneDrive"] },
        new() { ProductId="ProPlus2021Retail", DisplayName="Office 2021 ProPlus", Version="O16GA", Guid="492350f6-3a01-4f97-b9c0-c7c6ddf67d60", HasOffline=true, IncludedApps=["Access","Excel","OneNote","Outlook","PowerPoint","Publisher","Word","OneDrive"] },
        new() { ProductId="ProPlus2019Retail", DisplayName="Office 2019 ProPlus", Version="O16GA", Guid="492350f6-3a01-4f97-b9c0-c7c6ddf67d60", HasOffline=true, IncludedApps=["Access","Excel","Lync","OneNote","Outlook","PowerPoint","Publisher","Word","OneDrive"] },
        new() { ProductId="ProPlusRetail", DisplayName="Office 2016 ProPlus", Version="O16GA", Guid="492350f6-3a01-4f97-b9c0-c7c6ddf67d60", HasOffline=true, IncludedApps=["Access","Excel","Lync","OneNote","Outlook","PowerPoint","Publisher","Word","OneDrive"] },
        new() { ProductId="ProPlusRetail", DisplayName="Office 2013 ProPlus", Version="O15GA", Guid="39168d7e-077b-48e7-872c-b232c3e72675", HasOffline=false, IncludedApps=["Access","Excel","Groove","InfoPath","Lync","OneNote","Outlook","PowerPoint","Publisher","Word"] },
    };

    public static bool IsValidDownloadUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        if (uri.Host != "c2rsetup.officeapps.live.com" && uri.Host != "officecdn.microsoft.com") return false;
        var query = ParseQuery(uri.Query);
        query.TryGetValue("ProductreleaseID", out var pid); pid ??= "";
        if (!AllowedProductIds.Contains(pid) && pid != "ProPlusRetail") return false;
        query.TryGetValue("language", out var lang); lang ??= "";
        if (!string.Equals(lang, "en-us", StringComparison.OrdinalIgnoreCase)) return false;
        if (uri.Host == "c2rsetup.officeapps.live.com")
        {
            query.TryGetValue("platform", out var platform); platform ??= "";
            if (platform != "x64" && platform != "x86") return false;
            query.TryGetValue("version", out var ver); ver ??= "";
            if (ver != "O16GA" && ver != "O15GA") return false;
        }
        return true;
    }
    private static Dictionary<string,string> ParseQuery(string query)
    {
        var dict = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return dict;
        if (query.StartsWith("?")) query = query.Substring(1);
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = part.IndexOf('=');
            if (idx>=0)
            {
                var k = Uri.UnescapeDataString(part.Substring(0,idx));
                var v = Uri.UnescapeDataString(part.Substring(idx+1));
                dict[k]=v;
            }
        }
        return dict;
    }
}

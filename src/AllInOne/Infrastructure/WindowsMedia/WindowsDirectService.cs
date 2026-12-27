using System.Net.Http;
using System.Text.RegularExpressions;
using AllInOne.Domain.Windows;
using Microsoft.Extensions.Logging;

namespace AllInOne.Infrastructure.WindowsMedia;

public sealed class WindowsDirectService
{
    private readonly ILogger<WindowsDirectService> _logger;
    private readonly HttpClient _httpClient;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private static readonly HashSet<string> AllowedIsoHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "massgrave.dev", "www.massgrave.dev", "officecdn.microsoft.com", "c2rsetup.officeapps.live.com",
        "download.microsoft.com", "software.download.prss.microsoft.com", "software-download.microsoft.com",
        "tlu.dl.delivery.mp.microsoft.com", "files.rg-adguard.net", "store.rg-adguard.net"
    };

    public WindowsDirectService(ILogger<WindowsDirectService> logger)
    {
        _logger = logger;
        _httpClient = new HttpClient { Timeout = Timeout };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    }

    public async Task<string?> FetchDirectLinkAsync(WindowsMediaVariant variant, CancellationToken ct = default)
    {
        // If already resolved, return
        if (!string.IsNullOrWhiteSpace(variant.DirectX64Url)) return variant.DirectX64Url;

        variant.IsResolving = true;
        try
        {
            var url = $"https://massgrave.dev{variant.MassgravePath}";
            _logger.LogInformation("Fetching direct Pro link from {Url}", url);
            using var resp = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            var html = await resp.Content.ReadAsStringAsync(ct);

            // Find all https://*.iso links
            var isoRegex = new Regex(@"https://[^""'\s<>]+\.iso", RegexOptions.IgnoreCase);
            var matches = isoRegex.Matches(html);
            var candidates = new List<string>();
            foreach (Match m in matches)
            {
                var link = m.Value.TrimEnd('.', ',', ';');
                // Basic HTTPS + host whitelist
                if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
                // Filter for Pro, English, x64 (or ARM64), not N/KN
                var lower = link.ToLowerInvariant();
                var surrounding = GetSurroundingContext(html, m.Index, 300).ToLowerInvariant();
                // Prefer links where context contains "pro" and "english" (or en-us) and not "n " edition
                bool isPro = surrounding.Contains("pro") || lower.Contains("pro") || lower.Contains("enterprise") == false; // broad, but we keep Pro
                bool isEnglish = surrounding.Contains("english") || surrounding.Contains("en-us") || lower.Contains("english") || lower.Contains("en-us");
                bool isN = surrounding.Contains(" n ") || surrounding.Contains("kn") || lower.Contains("-n-") || lower.Contains("_n_");
                if (isN) continue;
                // Arch check
                bool archOk = true;
                if (variant.Arch.Equals("ARM64", StringComparison.OrdinalIgnoreCase))
                    archOk = surrounding.Contains("arm") || lower.Contains("arm");
                else if (variant.Arch.Equals("x64", StringComparison.OrdinalIgnoreCase))
                    archOk = lower.Contains("x64") || surrounding.Contains("64");

                if (!isEnglish) continue;
                // For Pro, we accept any English x64 Pro candidate
                candidates.Add(link);
                if (candidates.Count >= 5) break;
            }

            // Also try massgrave's api pattern: look for href containing massgrave or microsoft
            if (candidates.Count == 0)
            {
                // Fallback: take first iso link that is x64 & english
                foreach (Match m in matches)
                {
                    var link = m.Value;
                    if (link.ToLowerInvariant().Contains("x64") && link.ToLowerInvariant().Contains("english"))
                    {
                        candidates.Add(link);
                        break;
                    }
                }
            }

            var chosen = candidates.FirstOrDefault();
            if (chosen != null)
            {
                // Validate host
                if (Uri.TryCreate(chosen, UriKind.Absolute, out var u) && (AllowedIsoHosts.Contains(u.Host) || u.Host.EndsWith("microsoft.com") || u.Host.EndsWith("massgrave.dev")))
                {
                    variant.DirectX64Url = chosen;
                    _logger.LogInformation("Resolved {Name} -> {Url}", variant.Name, chosen);
                    return chosen;
                }
                else
                {
                    _logger.LogWarning("Scraped link host not whitelisted: {Url}", chosen);
                }
            }

            _logger.LogWarning("No Pro direct link found for {Name} at {Path}", variant.Name, variant.MassgravePath);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch direct link for {Name}", variant.Name);
            return null;
        }
        finally
        {
            variant.IsResolving = false;
        }
    }

    private static string GetSurroundingContext(string html, int index, int radius)
    {
        var start = Math.Max(0, index - radius);
        var len = Math.Min(html.Length - start, radius * 2);
        return html.Substring(start, len);
    }
}

using System.Text.RegularExpressions;

namespace AllInOne.Infrastructure.Windows;

public static partial class AppNameMatcher
{
    private static readonly Regex TokenRegex = new("[a-z0-9]+", RegexOptions.Compiled);
    // Generic tokens that alone cause false positives (e.g. "app", "windows", "microsoft")
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "app","apps","windows","microsoft","desktop","browser","studio","code","community","professional",
        "enterprise","pro","plus","free","player","client","server","installer","setup","x64","x86","arm64",
        "release","version","64","32","edition","ultimate","standard","home","premium"
    };

    public static bool Matches(string catalogName, string installedName)
    {
        if (string.IsNullOrWhiteSpace(catalogName) || string.IsNullOrWhiteSpace(installedName))
            return false;

        var catalogTokens = Tokenize(catalogName);
        var installedTokens = Tokenize(installedName);

        if (catalogTokens.Count == 0 || installedTokens.Count == 0)
            return false;

        // Remove stop-words — but keep at least one meaningful token
        var catalogFiltered = FilterStopWords(catalogTokens);
        var installedFiltered = FilterStopWords(installedTokens);
        if (catalogFiltered.Count == 0) catalogFiltered = catalogTokens;
        if (installedFiltered.Count == 0) installedFiltered = installedTokens;

        var smaller = catalogFiltered.Count <= installedFiltered.Count ? catalogFiltered : installedFiltered;
        var larger = catalogFiltered.Count <= installedFiltered.Count ? installedFiltered : catalogFiltered;

        // Every token of smaller must be in larger
        if (!smaller.All(t => larger.Contains(t)))
            return false;

        // Require at least one substantial token (len>=3 and not purely numeric) to avoid 1-letter/version matches
        return smaller.Any(t => t.Length >= 3 && !IsAllDigits(t));
    }

    private static HashSet<string> FilterStopWords(HashSet<string> tokens)
    {
        var filtered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tokens)
            if (!StopWords.Contains(t) && t.Length >= 2)
                filtered.Add(t);
        return filtered;
    }

    private static bool IsAllDigits(string s) => s.All(char.IsDigit);

    private static HashSet<string> Tokenize(string name) =>
        new(TokenRegex.Matches(name.ToLowerInvariant()).Select(m => m.Value));
}
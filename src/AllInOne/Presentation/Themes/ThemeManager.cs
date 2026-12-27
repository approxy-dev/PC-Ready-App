using System.Windows;

namespace AllInOne.Presentation.Themes;

public static class ThemeManager
{
    private static readonly Uri SilverThemeUri = new("pack://application:,,,/Presentation/Themes/SilverTheme.xaml", UriKind.Absolute);
    private static readonly Uri DarkThemeUri = new("pack://application:,,,/Presentation/Themes/DarkTheme.xaml", UriKind.Absolute);

    public static bool IsDarkMode { get; private set; }

    public static event Action<bool>? ThemeChanged;

    public static void ApplyTheme(bool dark)
    {
        IsDarkMode = dark;
        var app = System.Windows.Application.Current;
        if (app is null) return;

        var newTheme = new ResourceDictionary
        {
            Source = dark ? DarkThemeUri : SilverThemeUri
        };

        if (app.Resources.MergedDictionaries.Count > 0)
        {
            app.Resources.MergedDictionaries[0] = newTheme;
        }
        else
        {
            app.Resources.MergedDictionaries.Insert(0, newTheme);
        }

        ThemeChanged?.Invoke(dark);
    }

    public static void Initialize(bool dark)
    {
        var app = System.Windows.Application.Current;
        if (app is null) return;

        app.Resources.MergedDictionaries.Insert(0, new ResourceDictionary
        {
            Source = dark ? DarkThemeUri : SilverThemeUri
        });

        IsDarkMode = dark;
    }
}

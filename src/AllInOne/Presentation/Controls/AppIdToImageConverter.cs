using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using AllInOne.Infrastructure.Icons;

namespace AllInOne.Presentation.Controls;

public sealed class AppIdToImageConverter : IValueConverter
{
    private static IconService? _iconService;

    public static void SetIconService(IconService service)
    {
        _iconService = service;
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string appId || string.IsNullOrEmpty(appId))
            return null!;

        return _iconService?.GetIcon(appId) ?? null!;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

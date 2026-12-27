using System.Globalization;
using System.Windows.Data;

namespace AllInOne.Presentation.Controls;

public sealed class ProfileIconConverter : IMultiValueConverter
{
    public static readonly ProfileIconConverter Instance = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length >= 2)
        {
            var icon = values[0] as string;
            var name = values[1] as string ?? "?";

            if (!string.IsNullOrEmpty(icon))
                return icon;

            return name.Length > 0 ? name[0].ToString() : "?";
        }
        return "?";
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

using System.Globalization;
using Avalonia.Data.Converters;

namespace SecRandom4Ci.Settings;

internal sealed class RosterPrefixConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var prefix = parameter as string ?? "";
        var text = value?.ToString() ?? "";
        return text.Length == 0 ? prefix : prefix + " " + text;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Avalonia.Data.BindingOperations.DoNothing;
}

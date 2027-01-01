using System.Globalization;
using Avalonia.Data.Converters;

namespace SecRandom4Ci.Settings;

internal sealed class RosterEmptyTagsConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not string tags || tags.Length == 0;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Avalonia.Data.BindingOperations.DoNothing;
}

using System.Globalization;
using Avalonia.Data.Converters;

namespace SecRandom4Ci.Settings;

internal sealed class RosterTagTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string tags && tags.Length > 0 ? tags : "添加标签";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Avalonia.Data.BindingOperations.DoNothing;
}

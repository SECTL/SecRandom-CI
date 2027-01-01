using System.Globalization;
using Avalonia;
using Avalonia.Data;
using Avalonia.Data.Converters;
using SecRandom4Ci.Enums;

namespace SecRandom4Ci.Automations;

internal sealed class SecRandomRecordModeToIndexConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is SecRandomRecordMode mode ? (int)mode : AvaloniaProperty.UnsetValue;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int index && (index == 0 || index == 1)) return (SecRandomRecordMode)index;
        return BindingOperations.DoNothing;
    }
}

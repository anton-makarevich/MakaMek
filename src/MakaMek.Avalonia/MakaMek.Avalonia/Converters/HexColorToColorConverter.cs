using System;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Sanet.MakaMek.Avalonia.Converters;

/// <summary>
/// Converts the tint stored in the view models (an opaque <c>#RRGGBB</c> string) to and from the
/// color picker's <see cref="Color"/> value. The presentation layer stays Avalonia-free and the view
/// owns the conversion.
/// </summary>
public class HexColorToColorConverter : IValueConverter
{
    public object Convert(
        object? value, Type targetType,
        object? parameter,
        System.Globalization.CultureInfo culture)
    {
        if (value is string hexColor && Color.TryParse(hexColor, out var color))
            return color;

        return Colors.White;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter,
        System.Globalization.CultureInfo culture)
    {
        if (value is not Color color) return "#FFFFFF";

        // The tint is stored without alpha: the color picker has alpha disabled.
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }
}

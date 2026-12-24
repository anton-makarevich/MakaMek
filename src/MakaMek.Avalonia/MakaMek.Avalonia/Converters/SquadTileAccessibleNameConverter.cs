using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Sanet.MakaMek.Avalonia.Converters;

/// <summary>
/// Builds a squad tile's accessible name from the pilot name followed by the first non-empty
/// unit label (model, then chassis).
/// </summary>
public sealed class SquadTileAccessibleNameConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var parts = new List<string>();
        if (values.Count > 0 && values[0] is string pilot && !string.IsNullOrWhiteSpace(pilot))
        {
            parts.Add(pilot);
        }

        for (var index = 1; index < values.Count; index++)
        {
            if (values[index] is string unitLabel && !string.IsNullOrWhiteSpace(unitLabel))
            {
                parts.Add(unitLabel);
                break;
            }
        }

        return string.Join(' ', parts);
    }

    public object ConvertBack(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

using System.Globalization;

namespace Sanet.MakaMek.Presentation.ViewModels.Setup;

/// <summary>
/// Generates and normalizes the per-player tint used to colour units, map tokens and UI accents.
/// Tints are stored as opaque <c>#RRGGBB</c> strings wherever they travel (player data, join
/// commands, the default-player cache).
/// </summary>
public static class PlayerTint
{
    /// <summary>
    /// The tint used when a color cannot be parsed.
    /// </summary>
    public const string Default = "#FFFFFF";

    /// <summary>
    /// Generates the vibrant random tint used for a fresh player.
    /// </summary>
    public static string Generate()
    {
        // Use HSV color space to ensure vibrant, colorful colors
        // Hue: 0-360 (full range for variety)
        // Saturation: 0.6-1.0 (avoid grayish colors)
        // Value/Brightness: 0.4-1.0 (avoid very dark colors but allow some darker ones for variety)
        var random = Random.Shared;

        var hue = random.NextDouble() * 360.0;
        var saturation = 0.6 + (random.NextDouble() * 0.4); // 0.6-1.0
        var value = 0.4 + (random.NextDouble() * 0.6); // 0.4-1.0

        var rgb = HsvToRgb(hue, saturation, value);
        return $"#{rgb.Red:X2}{rgb.Green:X2}{rgb.Blue:X2}";
    }

    /// <summary>
    /// Returns <paramref name="tint"/> as an opaque uppercase <c>#RRGGBB</c> string, dropping any
    /// alpha component and falling back to <see cref="Default"/> when it cannot be parsed.
    /// </summary>
    public static string Normalize(string? tint)
    {
        if (string.IsNullOrWhiteSpace(tint)) return Default;

        var value = tint.Trim();
        if (value.StartsWith('#')) value = value[1..];

        // Validate the complete payload (including any alpha digits) before dropping alpha.
        if (value.Length is not (6 or 8) ||
            !uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
            return Default;

        if (value.Length == 8) value = value[2..]; // drop the alpha component

        return $"#{value.ToUpperInvariant()}";
    }

    private static (int Red, int Green, int Blue) HsvToRgb(double hue, double saturation, double value)
    {
        var c = value * saturation;
        var x = c * (1 - Math.Abs((hue / 60) % 2 - 1));
        var m = value - c;

        var rgbValues = hue switch
        {
            >= 0 and < 60 => (c, x, 0.0),
            >= 60 and < 120 => (x, c, 0.0),
            >= 120 and < 180 => (0.0, c, x),
            >= 180 and < 240 => (0.0, x, c),
            >= 240 and < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return (
            (int)Math.Round((rgbValues.Item1 + m) * 255),
            (int)Math.Round((rgbValues.Item2 + m) * 255),
            (int)Math.Round((rgbValues.Item3 + m) * 255)
        );
    }
}

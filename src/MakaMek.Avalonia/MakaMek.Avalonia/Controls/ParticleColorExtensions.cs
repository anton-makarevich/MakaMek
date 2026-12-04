using Avalonia.Media;
using MonacoLabs.Presto.Values;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Maps an Avalonia color onto Presto's particle color. Presto keeps RGB as 0-255 bytes and takes
/// alpha normalized to 0-1, so every particle recipe converts through this one place.
/// </summary>
internal static class ParticleColorExtensions
{
    extension(Color color)
    {
        public PrestoColor ToPresto() => new(color.R, color.G, color.B, color.A / 255.0);
    }
}

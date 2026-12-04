using System;
using System.Linq;
using Avalonia.Media;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using MonacoLabs.Presto.Values;
using Sanet.MakaMek.Presentation.Models.Combat;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Turns one missile smoke point into Presto emitter parameters. Missile smoke belongs on the same
/// map particle layer as the flamer flame, so it shares the palette resources and the render-thread
/// simulation instead of being drawn as UI-thread ellipses.
/// </summary>
internal static class MissileSmokeRecipe
{
    private const double LifetimeFloorMilliseconds = 1;
    private const int TrailBurst = 2;
    private const int ImpactBurst = 4;

    public static EmitterParams CreateTrail(MissileSalvoProfile profile, ParticlePalette palette) =>
        Create(profile, palette, TrailBurst);

    public static EmitterParams CreateImpact(MissileSalvoProfile profile, ParticlePalette palette) =>
        Create(profile, palette, ImpactBurst);

    private static EmitterParams Create(
        MissileSalvoProfile profile,
        ParticlePalette palette,
        int burst)
    {
        var lifetime = Math.Max(LifetimeFloorMilliseconds, profile.SmokeDuration.TotalMilliseconds);
        var radius = Math.Max(1, profile.SmokeRadius);
        return new EmitterParams
        {
            Burst = burst,
            Angle = 0,
            Spread = 180,
            Speed = (0.01, 0.05),
            Lifetime = (lifetime * 0.65, lifetime),
            Drag = 2.0,
            Gravity = -0.00008,
            Size = new ParticleCurve(radius * 0.4, radius * 1.8, Eases.OutQuad),
            Opacity = new ParticleCurve(0.7, 0, Eases.OutQuad),
            Colors = palette.Colors.Select(ToPresto).ToArray(),
            ColorMix = new ParticleCurve(0, 1, Eases.None),
            EndColor = ToPresto(palette.EndColor),
            MaxParticles = burst,
            Area = (radius * 0.3, radius * 0.3),
            Shape = ParticleShape.Circle
        };
    }

    private static PrestoColor ToPresto(Color color) =>
        new(color.R / 255.0, color.G / 255.0, color.B / 255.0, color.A / 255.0);
}

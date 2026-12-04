using System;
using System.Linq;
using Avalonia.Media;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using MonacoLabs.Presto.Values;
using Sanet.MakaMek.Presentation.Models.Combat;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Turns a <see cref="FlamerJetProfile"/> into Presto emitter parameters. The profile owns the
/// direction, cone, timing and particle budget; this mapper only adds the palette and the drawing
/// shape, so the numbers stay testable in the presentation layer.
/// </summary>
internal static class FlamerParticleRecipe
{
    private const int ImpactParticles = 12;

    public static EmitterParams CreateFire(FlamerJetProfile profile, ParticlePalette palette) =>
        new()
        {
            Rate = profile.Fire.Rate,
            Duration = profile.EmissionDuration.TotalMilliseconds,
            Angle = profile.Angle,
            Spread = profile.Spread,
            Speed = (profile.Fire.SpeedMin, profile.Fire.SpeedMax),
            Lifetime = (profile.Fire.LifetimeMin, profile.Fire.LifetimeMax),
            Drag = profile.Fire.Drag,
            Gravity = profile.Fire.Gravity,
            Size = new ParticleCurve(profile.Fire.SizeFrom, profile.Fire.SizeTo, Eases.OutQuad),
            Opacity = new ParticleCurve(1, 0, Eases.OutQuad),
            Colors = palette.Colors.Select(ToPresto).ToArray(),
            ColorMix = new ParticleCurve(0, 1, Eases.None),
            EndColor = ToPresto(palette.EndColor),
            MaxParticles = profile.Fire.MaxParticles,
            Area = (profile.MuzzleRadius, profile.MuzzleRadius),
            Shape = ParticleShape.Circle
        };

    public static EmitterParams CreateImpact(FlamerJetProfile profile, ParticlePalette palette) =>
        new()
        {
            Burst = ImpactParticles,
            Angle = 0,
            Spread = 180,
            Speed = (0.02, 0.1),
            Lifetime = (150, 300),
            Drag = 4.0,
            Gravity = -0.0002,
            Size = new ParticleCurve(Math.Max(2, profile.ImpactRadius * 0.35),
                Math.Max(4, profile.ImpactRadius * 1.2), Eases.OutQuad),
            Opacity = new ParticleCurve(0.65, 0, Eases.OutQuad),
            Colors = palette.Colors.Select(ToPresto).ToArray(),
            ColorMix = new ParticleCurve(0, 1, Eases.None),
            EndColor = ToPresto(palette.EndColor),
            MaxParticles = ImpactParticles,
            Area = (profile.ImpactRadius * 0.5, profile.ImpactRadius * 0.5),
            Shape = ParticleShape.Circle
        };

    private static PrestoColor ToPresto(Color color) =>
        new(color.R / 255.0, color.G / 255.0, color.B / 255.0, color.A / 255.0);
}

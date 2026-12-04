using System;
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

    public static EmitterParams CreateFire(FlamerJetProfile profile, Color fireColor) =>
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
            Colors =
            [
                ToPresto(Blend(fireColor, Colors.White, 0.7)),
                ToPresto(fireColor),
                ToPresto(Blend(fireColor, Colors.Red, 0.45))
            ],
            ColorMix = new ParticleCurve(0, 1, Eases.None),
            EndColor = ToPresto(Color.FromRgb(0x8E, 0x1F, 0x00)),
            MaxParticles = profile.Fire.MaxParticles,
            Area = (profile.MuzzleRadius, profile.MuzzleRadius),
            Shape = ParticleShape.Circle
        };

    public static EmitterParams CreateSmoke(FlamerJetProfile profile, Color smokeColor) =>
        new()
        {
            Rate = profile.Smoke.Rate,
            Duration = profile.EmissionDuration.TotalMilliseconds,
            Angle = profile.Angle,
            Spread = profile.Spread,
            Speed = (profile.Smoke.SpeedMin, profile.Smoke.SpeedMax),
            Lifetime = (profile.Smoke.LifetimeMin, profile.Smoke.LifetimeMax),
            Drag = profile.Smoke.Drag,
            Gravity = profile.Smoke.Gravity,
            Size = new ParticleCurve(profile.Smoke.SizeFrom, profile.Smoke.SizeTo, Eases.OutQuad),
            Opacity = new ParticleCurve(0.55, 0, Eases.OutQuad),
            Colors =
            [
                ToPresto(Blend(smokeColor, Colors.White, 0.2)),
                ToPresto(smokeColor),
                ToPresto(Blend(smokeColor, Colors.Black, 0.3))
            ],
            ColorMix = new ParticleCurve(0, 1, Eases.None),
            EndColor = ToPresto(Blend(smokeColor, Colors.Black, 0.55)),
            MaxParticles = profile.Smoke.MaxParticles,
            Area = (profile.MuzzleRadius, profile.MuzzleRadius),
            Shape = ParticleShape.Circle
        };

    public static EmitterParams CreateImpact(
        FlamerJetProfile profile,
        Color fireColor,
        Color smokeColor) =>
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
            Colors =
            [
                ToPresto(Blend(fireColor, Colors.White, 0.45)),
                ToPresto(fireColor),
                ToPresto(smokeColor),
                ToPresto(Blend(smokeColor, Colors.Black, 0.35))
            ],
            ColorMix = new ParticleCurve(0, 1, Eases.None),
            EndColor = ToPresto(Blend(smokeColor, Colors.Black, 0.55)),
            MaxParticles = ImpactParticles,
            Area = (profile.ImpactRadius * 0.5, profile.ImpactRadius * 0.5),
            Shape = ParticleShape.Circle
        };

    private static PrestoColor ToPresto(Color color) =>
        new(color.R / 255.0, color.G / 255.0, color.B / 255.0, color.A / 255.0);

    private static Color Blend(Color source, Color target, double amount) =>
        Color.FromArgb(
            source.A,
            BlendChannel(source.R, target.R, amount),
            BlendChannel(source.G, target.G, amount),
            BlendChannel(source.B, target.B, amount));

    private static byte BlendChannel(byte source, byte target, double amount) =>
        (byte)Math.Clamp(source + (target - source) * amount, 0, 255);
}

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using Sanet.MakaMek.Presentation.Models.Combat;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Turns a <see cref="FlamerJetProfile"/> into Presto emitter parameters. The profile owns the
/// direction, cone, timing and particle budget; this mapper only adds the palette and the drawing
/// shape, so the numbers stay testable in the presentation layer.
/// </summary>
internal static class FlamerParticleExtensions
{
    private const int ImpactParticles = 12;
    private const double FireOpacityPeak = 0.7;
    private const double CoreOpacityPeak = 0.9;
    private const double FireColorMixEnd = 0.85;
    private const double CoreColorMixEnd = 0.5;

    extension(FlamerJetProfile profile)
    {
        public EmitterParams CreateFire(ParticlePalette palette) =>
            profile.CreatePlume(
                profile.Fire,
                [
                    At(palette.Colors, 1),
                    At(palette.Colors, 2)
                ],
                palette.EndColor,
                ParticleShape.Streak,
                FireOpacityPeak,
                FireColorMixEnd);

        public EmitterParams CreateCore(ParticlePalette palette) =>
            profile.CreatePlume(
                profile.Core,
                [
                    At(palette.Colors, 0),
                    At(palette.Colors, 1)
                ],
                palette.EndColor,
                ParticleShape.Circle,
                CoreOpacityPeak,
                CoreColorMixEnd);

        public EmitterParams CreateImpact(ParticlePalette palette) =>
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
                Opacity = new ParticleCurve(0.85, 0, Eases.InQuad),
                Colors = palette.Colors.Select(color => color.ToPresto()).ToArray(),
                ColorMix = new ParticleCurve(0, 0.45, Eases.InQuad),
                EndColor = palette.EndColor.ToPresto(),
                MaxParticles = ImpactParticles,
                Area = (profile.ImpactRadius * 0.5, profile.ImpactRadius * 0.5),
                Shape = ParticleShape.Circle
            };

        private EmitterParams CreatePlume(
            FlamerPlume plume,
            IReadOnlyList<Color> colors,
            Color endColor,
            ParticleShape shape,
            double opacityPeak,
            double colorMixEnd) =>
            new()
            {
                Rate = plume.Rate,
                Duration = plume.EmissionMilliseconds,
                Angle = profile.Angle,
                Spread = plume.Spread,
                Speed = (plume.SpeedMin, plume.SpeedMax),
                Lifetime = (plume.LifetimeMin, plume.LifetimeMax),
                Drag = plume.Drag,
                Gravity = plume.Gravity,
                Flutter = plume.Flutter,
                Size = new ParticleCurve(plume.SizeFrom, plume.SizeTo, Eases.OutQuad),
                Opacity = new ParticleCurve(opacityPeak, 0, Eases.InQuad),
                Colors = colors.Select(color => color.ToPresto()).ToArray(),
                ColorMix = new ParticleCurve(0, colorMixEnd, Eases.InQuad),
                EndColor = endColor.ToPresto(),
                MaxParticles = plume.MaxParticles,
                Area = (profile.MuzzleRadius, profile.MuzzleRadius),
                Shape = shape
            };
    }

    private static Color At(IReadOnlyList<Color> colors, int index) =>
        colors[Math.Clamp(index, 0, colors.Count - 1)];
}

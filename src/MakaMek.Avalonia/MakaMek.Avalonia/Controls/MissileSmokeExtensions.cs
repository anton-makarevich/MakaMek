using System;
using System.Linq;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using Sanet.MakaMek.Presentation.Models.Combat;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Turns one missile smoke point into Presto emitter parameters. Missile smoke belongs on the same
/// map particle layer as the flamer flame, so it shares the palette resources and the render-thread
/// simulation instead of being drawn as UI-thread ellipses.
/// </summary>
internal static class MissileSmokeExtensions
{
    private const double LifetimeFloorMilliseconds = 1;
    private const int TrailBurst = 2;
    private const int ImpactBurst = 4;

    extension(MissileSalvoProfile profile)
    {
        public EmitterParams CreateTrail(ParticlePalette palette) =>
            profile.CreateSmoke(palette, TrailBurst);

        public EmitterParams CreateImpact(ParticlePalette palette) =>
            profile.CreateSmoke(palette, ImpactBurst);

        private EmitterParams CreateSmoke(ParticlePalette palette, int burst)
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
                Colors = palette.Colors.Select(color => color.ToPresto()).ToArray(),
                ColorMix = new ParticleCurve(0, 1, Eases.None),
                EndColor = palette.EndColor.ToPresto(),
                MaxParticles = burst,
                Area = (radius * 0.3, radius * 0.3),
                Shape = ParticleShape.Circle
            };
        }
    }
}

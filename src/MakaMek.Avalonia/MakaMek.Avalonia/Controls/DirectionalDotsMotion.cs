using System;
using Avalonia.Controls.Shapes;
using MonacoLabs.Presto;

namespace Sanet.MakaMek.Avalonia.Controls;

internal static class DirectionalDotsMotion
{
    public const double DotLength = 0.01;
    public const double DotGap = 8;
    public const double DotRadius = 3;

    private const double DashPeriod = DotLength + DotGap;
    private const double SubduedOpacity = 0.35;
    private const double TravelDuration = 1000;
    private const double PulseDuration = 700;

    private static readonly AnimationBuilder Travel = Presto.Build()
        .Property(Shape.StrokeDashOffsetProperty, from: 0, to: -DashPeriod)
        .Duration(TravelDuration)
        .Ease(Eases.None)
        .Loop()
        .WhenReduced(r => r
            .Loop(false)
            .Delay(0)
            .Property(Shape.StrokeDashOffsetProperty, 0)
            .Duration(1)
            .Ease(Eases.None));

    public static AnimationBuilder CreateTravel(double? startDelay = null) =>
        Travel.With(b => b.Delay(startDelay ?? Random.Shared.NextDouble() * TravelDuration));

    public static AnimationBuilder Pulse(double opacityMultiplier) => Presto.Build()
        .Opacity(from: opacityMultiplier * SubduedOpacity, to: opacityMultiplier)
        .Duration(PulseDuration)
        .Ease(Eases.InOutSine)
        .Alternate()
        .Loop()
        .WhenReduced(r => r
            .Loop(false)
            .Opacity(opacityMultiplier)
            .Duration(1)
            .Ease(Eases.None));
}

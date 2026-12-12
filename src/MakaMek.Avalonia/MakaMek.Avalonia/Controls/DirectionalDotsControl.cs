using System;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using MonacoLabs.Presto;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Draws pulsing dots that travel along a geometry from its start toward its end.
/// </summary>
internal sealed class DirectionalDotsControl : Panel, IDisposable
{
    private readonly ControlScope _scope;
    private Animation? _travelAnimation;
    private Animation? _pulseAnimation;
    private bool _disposed;

    public DirectionalDotsControl(Geometry geometry, IBrush brush, double opacityMultiplier = 1)
    {
        IsHitTestVisible = false;
        DotsPath = new Path
        {
            Data = geometry,
            Stroke = brush,
            StrokeThickness = DirectionalDotsMotion.DotRadius * 2,
            StrokeDashArray = [DirectionalDotsMotion.DotLength, DirectionalDotsMotion.DotGap],
            StrokeLineCap = PenLineCap.Round,
            Opacity = opacityMultiplier,
            IsHitTestVisible = false,
            Stretch = Stretch.None
        };
        Children.Add(DotsPath);

        _scope = PrestoAvalonia.CreateScope(this);
        _scope.Execute(_ =>
        {
            _travelAnimation = DotsPath.Animate(DirectionalDotsMotion.CreateTravel());
            _pulseAnimation = DotsPath.Animate(DirectionalDotsMotion.Pulse(opacityMultiplier));
        });
    }

    internal Path DotsPath { get; }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _travelAnimation?.Revert();
        _pulseAnimation?.Revert();
        _travelAnimation = null;
        _pulseAnimation = null;
        _scope.Revert();
    }
}

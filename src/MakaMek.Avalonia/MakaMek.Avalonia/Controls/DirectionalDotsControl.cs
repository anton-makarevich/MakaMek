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
    private readonly double _opacityMultiplier;
    private ControlScope? _activationScope;
    private Animation? _travelAnimation;
    private Animation? _pulseAnimation;
    private bool _isAnimated;
    private bool _disposed;

    public DirectionalDotsControl(
        Geometry geometry,
        IBrush brush,
        bool isAnimated,
        double opacityMultiplier = 1)
    {
        _opacityMultiplier = opacityMultiplier;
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
            IsVisible = false,
            Stretch = Stretch.None
        };
        Children.Add(DotsPath);

        SetAnimated(isAnimated);
    }

    internal Path DotsPath { get; }

    public void SetAnimated(bool isAnimated)
    {
        if (_disposed || _isAnimated == isAnimated) return;

        _isAnimated = isAnimated;
        if (isAnimated)
        {
            StartAnimations();
            return;
        }

        StopAnimations();
        DotsPath.IsVisible = false;
    }

    private void StartAnimations()
    {
        DotsPath.IsVisible = true;
        _activationScope = PrestoAvalonia.CreateScope(this);
        _activationScope.Execute(_ =>
        {
            _travelAnimation = DotsPath.Animate(DirectionalDotsMotion.CreateTravel());
            _pulseAnimation = DotsPath.Animate(DirectionalDotsMotion.Pulse(_opacityMultiplier));
        });
    }

    private void StopAnimations()
    {
        _travelAnimation?.Revert();
        _pulseAnimation?.Revert();
        _travelAnimation = null;
        _pulseAnimation = null;
        _activationScope?.Revert();
        _activationScope = null;
        DotsPath.StrokeDashOffset = 0;
        DotsPath.Opacity = _opacityMultiplier;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        StopAnimations();
        DotsPath.IsVisible = false;
    }
}

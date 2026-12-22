using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// Shared bounded, local-coordinate host for directional indicators: a tinted line or path, its
/// traveling dots and an arrowhead. The control owns its dots animation and is placed on the
/// canvas in board coordinates, so animated frames invalidate only the indicator's own bounds.
/// </summary>
public abstract class DirectionalIndicatorControl : Panel, IDisposable
{
    protected const double StrokeThickness = 2;
    protected const double DotOverscan = DirectionalDotsMotion.DotRadius + 1;

    private DirectionalDotsControl? _directionalDots;
    private bool _disposed;

    protected DirectionalIndicatorControl()
    {
        IsHitTestVisible = false;
    }

    protected void PlaceIndicator(Rect bounds)
    {
        Width = bounds.Width;
        Height = bounds.Height;
        Canvas.SetLeft(this, bounds.X);
        Canvas.SetTop(this, bounds.Y);
    }

    protected Path AddPath(
        Geometry geometry,
        IBrush? fill = null,
        IBrush? stroke = null,
        double strokeThickness = StrokeThickness,
        double opacity = 1,
        IDashStyle? dashStyle = null)
    {
        var path = new Path
        {
            Data = geometry,
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = strokeThickness,
            Opacity = opacity,
            IsHitTestVisible = false,
            Stretch = Stretch.None
        };
        if (dashStyle?.Dashes is { } dashes)
        {
            path.StrokeDashArray = [.. dashes];
        }

        Children.Add(path);
        return path;
    }

    protected void AddDots(Geometry geometry, IBrush brush, double opacity = 1, bool isAnimated = true)
    {
        _directionalDots = new DirectionalDotsControl(geometry, brush, isAnimated, opacity);
        Children.Add(_directionalDots);
    }

    protected void SetDotsAnimated(bool isAnimated) => _directionalDots?.SetAnimated(isAnimated);

    protected static Rect BoundsCovering(double padding, params Point[] points)
    {
        var minX = points[0].X;
        var minY = points[0].Y;
        var maxX = minX;
        var maxY = minY;
        for (var i = 1; i < points.Length; i++)
        {
            var point = points[i];
            if (point.X < minX) minX = point.X;
            if (point.Y < minY) minY = point.Y;
            if (point.X > maxX) maxX = point.X;
            if (point.Y > maxY) maxY = point.Y;
        }

        return new Rect(
            minX - padding,
            minY - padding,
            maxX - minX + padding * 2,
            maxY - minY + padding * 2);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _directionalDots?.Dispose();
    }
}

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A thin bar split into one segment per unit of <see cref="Maximum"/>. Healthy segments from the
/// left are filled with <see cref="Background"/>; the last <see cref="Value"/> segments are hits,
/// drawn as transparent blocks outlined with <see cref="Foreground"/>.
/// </summary>
public sealed class SegmentedProgressBar : Control
{
    public static readonly StyledProperty<int> ValueProperty =
        AvaloniaProperty.Register<SegmentedProgressBar, int>(nameof(Value));

    public static readonly StyledProperty<int> MaximumProperty =
        AvaloniaProperty.Register<SegmentedProgressBar, int>(nameof(Maximum), 1);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<SegmentedProgressBar, IBrush?>(nameof(Foreground));

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<SegmentedProgressBar, IBrush?>(nameof(Background));

    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<SegmentedProgressBar, double>(nameof(Gap), 1);

    public static readonly StyledProperty<double> OutlineThicknessProperty =
        AvaloniaProperty.Register<SegmentedProgressBar, double>(nameof(OutlineThickness), 1);

    static SegmentedProgressBar()
    {
        AffectsRender<SegmentedProgressBar>(
            ValueProperty, MaximumProperty, ForegroundProperty, BackgroundProperty, GapProperty,
            OutlineThicknessProperty);
    }

    public int Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public int Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public double OutlineThickness
    {
        get => GetValue(OutlineThicknessProperty);
        set => SetValue(OutlineThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var segments = Math.Max(1, Maximum);
        var filled = Math.Clamp(Value, 0, segments);
        var gap = Math.Max(0, Gap);
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0) return;

        var segmentWidth = (width - gap * (segments - 1)) / segments;
        if (segmentWidth <= 0) return;

        var healthySegments = segments - filled;
        var outlineThickness = Math.Min(Math.Max(0, OutlineThickness), Math.Min(segmentWidth, height));
        for (var index = 0; index < segments; index++)
        {
            var x = index * (segmentWidth + gap);
            if (index < healthySegments)
            {
                if (Background is { } healthyBrush)
                {
                    context.DrawRectangle(healthyBrush, null, new Rect(x, 0, segmentWidth, height));
                }
                continue;
            }

            if (Foreground is not { } outlineBrush || outlineThickness <= 0) continue;

            var inset = outlineThickness / 2;
            var outlineRect = new Rect(
                x + inset,
                inset,
                Math.Max(0, segmentWidth - outlineThickness),
                Math.Max(0, height - outlineThickness));
            context.DrawRectangle(null, new Pen(outlineBrush, outlineThickness), outlineRect);
        }
    }
}

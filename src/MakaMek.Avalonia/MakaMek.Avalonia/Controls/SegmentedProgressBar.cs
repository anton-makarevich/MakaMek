using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A thin bar split into one segment per unit of <see cref="Maximum"/>. The first
/// <see cref="Value"/> segments are drawn with <see cref="Foreground"/> and the rest with
/// <see cref="Background"/>.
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

    static SegmentedProgressBar()
    {
        AffectsRender<SegmentedProgressBar>(
            ValueProperty, MaximumProperty, ForegroundProperty, BackgroundProperty, GapProperty);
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

        for (var index = 0; index < segments; index++)
        {
            var brush = index < filled ? Foreground : Background;
            if (brush is null) continue;

            var x = index * (segmentWidth + gap);
            context.DrawRectangle(brush, null, new Rect(x, 0, segmentWidth, height));
        }
    }
}

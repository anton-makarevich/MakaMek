using System;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls.Automation.Peers;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// A thin bar split into one segment per unit of <see cref="RangeBase.Maximum"/>. Healthy segments
/// from the left are filled with <see cref="TemplatedControl.Background"/>; the last
/// <see cref="RangeBase.Value"/> segments are hits, drawn as transparent blocks outlined with
/// <see cref="TemplatedControl.Foreground"/>. It measures to a natural height of 4 when no explicit
/// height is set.
/// </summary>
public sealed class SegmentedProgressBar : RangeBase
{
    private const double DefaultHeight = 4;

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

    public SegmentedProgressBar()
    {
        Maximum = 1;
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

    protected override AutomationPeer OnCreateAutomationPeer() => new ProgressBarAutomationPeer(this);

    protected override Size MeasureOverride(Size availableSize)
    {
        return new Size(0, Math.Max(DefaultHeight, OutlineThickness));
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var segments = Math.Max(1, (int)Math.Round(Maximum));
        var filled = Math.Clamp((int)Math.Round(Value), 0, segments);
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

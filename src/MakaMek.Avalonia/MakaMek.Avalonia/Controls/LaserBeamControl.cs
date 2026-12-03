using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using MonacoLabs.Presto;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// The laser renderer for one resolved attack: a bright core stacked inside a coloured glow and a
/// faint halo, with a muzzle flash, an impact flash and one short flicker. It draws in map/content
/// coordinates, so the map's pan/zoom transform applies without being mirrored inside the control.
/// </summary>
/// <remarks>
/// The beam is a group of <see cref="Line"/> children, so the flicker and fade animate the child
/// group's opacity instead of a <c>RenderTransform</c>. The effect disposes itself when the bounded
/// time is over and leaves no running animation behind.
/// </remarks>
internal sealed class LaserBeamControl : Canvas, IWeaponAttackEffect
{
    private const double FallbackSize = HexCoordinatesPixelExtensions.HexWidth;
    private const double HaloOpacity = 0.16;
    private const double GlowOpacity = 0.45;
    private const double CoreOpacity = 1.0;
    private const double ReducedPeakOpacity = 0.75;
    private const double ReducedImpactOpacity = 0.7;

    private readonly WeaponAttackVisual _visual;
    private readonly LaserBeamProfile _profile;
    private readonly Canvas _beam;
    private readonly Line _halo;
    private readonly Line _glow;
    private readonly Ellipse _muzzleFlash;
    private readonly Ellipse _impactFlash;
    private readonly ControlScope _scope;
    private readonly List<Animation> _animations = [];
    private Timer? _timer;
    private bool _started;
    private bool _disposed;

    public LaserBeamControl(
        WeaponAttackVisual visual,
        LaserBeamProfile profile,
        IAvaloniaResourcesLocator resourcesLocator,
        double width,
        double height)
    {
        _visual = visual;
        _profile = profile;
        Width = width > 0 ? width : FallbackSize;
        Height = height > 0 ? height : FallbackSize * 2;
        IsHitTestVisible = false;
        Canvas.SetLeft(this, 0);
        Canvas.SetTop(this, 0);

        var brush = resourcesLocator.TryFindResource(visual.ColorResourceKey) as IBrush
                    ?? Brushes.White;
        var coreBrush = CreateCoreBrush(brush);
        var origin = new Point(visual.Origin.X, visual.Origin.Y);
        var impact = new Point(visual.Impact.X, visual.Impact.Y);

        _beam = new Canvas
        {
            Width = Width,
            Height = Height,
            IsHitTestVisible = false,
            Opacity = 0
        };
        _halo = CreateBeamLine(brush, profile.HaloThickness, HaloOpacity, origin, impact);
        _glow = CreateBeamLine(brush, profile.GlowThickness, GlowOpacity, origin, impact);
        var core = CreateBeamLine(coreBrush, profile.CoreThickness, CoreOpacity, origin, impact);
        _beam.Children.Add(_halo);
        _beam.Children.Add(_glow);
        _beam.Children.Add(core);
        Children.Add(_beam);

        _muzzleFlash = CreateFlash(brush, profile.MuzzleRadius, origin);
        _impactFlash = CreateFlash(
            brush,
            visual.IsHit ? profile.ImpactRadius : profile.ImpactRadius * 0.7,
            impact);
        Children.Add(_muzzleFlash);
        Children.Add(_impactFlash);

        _scope = PrestoAvalonia.CreateScope(this);
    }

    public event EventHandler? Completed;

    Control IWeaponAttackEffect.Control => this;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Start();
    }

    private void Start()
    {
        if (_started) return;
        _started = true;

        var total = Math.Max(1, _visual.Duration.TotalMilliseconds);
        if (_visual.IsReducedMotion)
        {
            AnimateReduced(total);
        }
        else
        {
            AnimateFull(total);
        }

        _timer = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = total,
            Autoplay = true,
            OnComplete = _ => Complete()
        }));
    }

    /// <summary>
    /// Full motion: instant full-length beam, one flicker, then a short decay, with the flashes
    /// overlapping the start of the beam.
    /// </summary>
    private void AnimateFull(double total)
    {
        var fadeIn = Math.Min(28, total * 0.25);
        var flickerDuration = Math.Min(_profile.FlickerDuration.TotalMilliseconds, total * 0.3);
        var flickerDown = flickerDuration / 2;
        var flickerUp = flickerDuration - flickerDown;
        var fadeOut = Math.Min(90, total * 0.4);
        var hold = Math.Max(0, total - fadeIn - flickerDuration - fadeOut);
        var dip = Math.Max(0.1, 1 - _profile.FlickerDepth);

        AnimateBeam(fadeIn, dip, flickerDown, flickerUp, hold, fadeOut);
        AnimateFlash(_muzzleFlash, scaleTo: 1.4, delay: 0, total * 0.4);
        AnimateFlash(_impactFlash, scaleTo: 1.6, delay: total * 0.15, total * 0.5);
    }

    /// <summary>
    /// Reduced motion: a single low-opacity core line and a small static impact dot, no flicker and
    /// no stacked glow. The short fade still clears the layer cleanly.
    /// </summary>
    private void AnimateReduced(double total)
    {
        _halo.IsVisible = false;
        _glow.IsVisible = false;
        _muzzleFlash.IsVisible = false;

        var fadeIn = Math.Min(24, total * 0.3);
        var fadeOut = Math.Min(40, total * 0.4);
        var hold = Math.Max(0, total - fadeIn - fadeOut);

        _impactFlash.Opacity = ReducedImpactOpacity;
        Track(_impactFlash.Animate(b => b
            .Opacity(to: 0)
            .Delay(hold)
            .Duration(fadeOut)
            .Ease(Eases.None)));

        Track(_beam.Animate(b => b.Keyframes(k =>
        {
            k.Frame(f => f.Opacity(ReducedPeakOpacity).Duration(Math.Max(1, fadeIn)).Ease(Eases.None));
            k.Frame(f => f.Opacity(ReducedPeakOpacity).Duration(Math.Max(1, hold)).Ease(Eases.None));
            k.Frame(f => f.Opacity(0).Duration(Math.Max(1, fadeOut)).Ease(Eases.None));
        })));
    }

    private void AnimateBeam(
        double fadeIn,
        double dip,
        double flickerDown,
        double flickerUp,
        double hold,
        double fadeOut)
    {
        // One keyframed animation keeps the beam's total time exact, so the disposal timer never
        // cuts the final fade. Chained Then steps would each start on a later frame instead.
        Track(_beam.Animate(b => b.Keyframes(k =>
        {
            k.Frame(f => f.Opacity(1).Duration(Math.Max(1, fadeIn)).Ease(Eases.None));
            k.Frame(f => f.Opacity(dip).Duration(Math.Max(1, flickerDown)).Ease(Eases.OutQuad));
            k.Frame(f => f.Opacity(1).Duration(Math.Max(1, flickerUp)).Ease(Eases.InQuad));
            k.Frame(f => f.Opacity(1).Duration(Math.Max(1, hold)).Ease(Eases.None));
            k.Frame(f => f.Opacity(0).Duration(Math.Max(1, fadeOut)).Ease(Eases.OutQuad));
        })));
    }

    private void AnimateFlash(Ellipse flash, double scaleTo, double delay, double duration)
    {
        if (delay <= 0)
        {
            FadeFlash(flash, scaleTo, duration);
            return;
        }

        // Presto writes a tween's start value when the animation is created, so a tween-level delay
        // would show the flash through the whole wait. Hold it hidden and start the fade when due.
        _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = delay,
            Autoplay = true,
            OnComplete = _ =>
            {
                if (!_disposed) FadeFlash(flash, scaleTo, duration);
            }
        }));
    }

    private void FadeFlash(Ellipse flash, double scaleTo, double duration)
    {
        Track(flash.Animate(b => b
            .Opacity(from: 1, to: 0)
            .Scale(from: 0.35, to: scaleTo)
            .Duration(Math.Max(1, duration))
            .Ease(Eases.OutQuad)));
    }

    private void Track(Animation animation)
    {
        _animations.Add(animation);
    }

    private void Complete()
    {
        if (_disposed) return;
        _timer = null;
        Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _timer?.Cancel();
        _timer = null;
        foreach (var animation in _animations)
        {
            animation.Cancel();
        }

        _animations.Clear();
        _scope.Revert();

        if (Parent is Canvas canvas)
        {
            canvas.Children.Remove(this);
        }

        Completed?.Invoke(this, EventArgs.Empty);
    }

    private static Line CreateBeamLine(
        IBrush brush,
        double thickness,
        double opacity,
        Point origin,
        Point impact) =>
        new()
        {
            StartPoint = origin,
            EndPoint = impact,
            Stroke = brush,
            StrokeThickness = thickness,
            Opacity = opacity,
            IsHitTestVisible = false,
            StrokeLineCap = PenLineCap.Round
        };

    private static Ellipse CreateFlash(IBrush brush, double radius, Point center)
    {
        var flash = new Ellipse
        {
            Width = radius * 2,
            Height = radius * 2,
            Fill = brush,
            Opacity = 0,
            IsHitTestVisible = false,
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
        };
        Canvas.SetLeft(flash, center.X - radius);
        Canvas.SetTop(flash, center.Y - radius);
        return flash;
    }

    /// <summary>
    /// Blends the palette colour toward white for the hot centre, keeping the source alpha so a
    /// translucent palette brush still lets what is behind it show through. Non-solid brushes are
    /// used as-is, so a future gradient palette still renders.
    /// </summary>
    private static IBrush CreateCoreBrush(IBrush brush)
    {
        if (brush is not ISolidColorBrush solid) return brush;

        const double whiteMix = 0.45;
        var color = solid.Color;
        return new SolidColorBrush(Color.FromArgb(
            color.A,
            BlendToWhite(color.R, whiteMix),
            BlendToWhite(color.G, whiteMix),
            BlendToWhite(color.B, whiteMix)));
    }

    private static byte BlendToWhite(byte channel, double amount) =>
        (byte)Math.Clamp(channel + (255 - channel) * amount, 0, 255);
}

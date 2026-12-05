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
/// The PPC renderer for one resolved attack: a straight trail of blue lightning with a bright head
/// that travels from the muzzle to the target, lighting each piece on its way, plus short forks
/// that crackle and fade around the head. A charge flash opens the shot and a radial burst marks the
/// impact. It draws in map/content coordinates, so the map's pan/zoom transform applies without
/// being mirrored inside the control.
/// </summary>
/// <remarks>
/// Every bolt piece is a canvas holding a faint halo, a glow and a bright core. The piece canvas is
/// what the reveal animation fades, so the renderer never needs to rewrite a transform by hand. The
/// effect disposes itself when the tail is over and leaves no running animation behind.
/// </remarks>
internal sealed class PpcBoltControl : Canvas, IWeaponAttackEffect
{
    internal const string SegmentTag = "PpcBolt.Segment";
    internal const string ForkTag = "PpcBolt.Fork";
    internal const string HeadTag = "PpcBolt.Head";
    internal const string ImpactTag = "PpcBolt.Impact";
    internal const string ReducedTag = "PpcBolt.Reduced";

    private const double FallbackSize = HexCoordinatesPixelExtensions.HexWidth;
    private const double CoreOpacity = 1.0;
    private const double GlowOpacity = 0.5;
    private const double HaloOpacity = 0.22;
    private const double ReducedOpacity = 0.8;
    private const double ReducedImpactOpacity = 0.7;
    private const double SegmentLightMilliseconds = 70;
    private const double ForkFadeMilliseconds = 140;
    private const double HeadFadeMilliseconds = 60;
    private const double MuzzleFlashMilliseconds = 110;
    private const double MuzzleScale = 1.8;
    private const int BurstRayCount = 6;

    private readonly WeaponAttackVisual _visual;
    private readonly PpcBoltProfile _profile;
    private readonly IBrush _brush;
    private readonly IBrush _coreBrush;
    private readonly Point _origin;
    private readonly Point _impact;
    private readonly ControlScope _scope;
    private readonly List<Animation> _animations = [];
    private readonly List<Timer> _timers = [];
    private readonly List<Canvas> _segments = [];
    private readonly List<Canvas> _forks = [];
    private Ellipse? _muzzleFlash;
    private Canvas? _head;
    private readonly Canvas? _reducedGroup;
    private Timer? _lifetime;
    private bool _started;
    private bool _disposed;

    public PpcBoltControl(
        WeaponAttackVisual visual,
        PpcBoltProfile profile,
        IAvaloniaResourcesLocator resourcesLocator,
        double width,
        double height)
    {
        _visual = visual;
        _profile = profile;
        Width = width > 0 ? width : FallbackSize;
        Height = height > 0 ? height : FallbackSize * 2;
        IsHitTestVisible = false;
        SetLeft(this, 0);
        SetTop(this, 0);

        _scope = PrestoAvalonia.CreateScope(this);
        _brush = resourcesLocator.TryFindResource(visual.ColorResourceKey) as IBrush
                 ?? Brushes.White;
        _coreBrush = CreateCoreBrush(_brush);
        _origin = new Point(visual.Origin.X, visual.Origin.Y);
        _impact = new Point(visual.Impact.X, visual.Impact.Y);

        if (visual.IsReducedMotion)
        {
            _reducedGroup = CreateReducedGroup();
        }
        else
        {
            CreateBolt();
        }
    }

    public event EventHandler? Completed;

    internal PpcBoltProfile Profile => _profile;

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

        var total = Math.Max(1, _profile.TotalDuration.TotalMilliseconds);
        if (_visual.IsReducedMotion)
        {
            AnimateReduced(total);
        }
        else
        {
            AnimateFull();
        }

        _lifetime = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = total,
            Autoplay = true,
            OnComplete = _ => Complete()
        }));
    }

    private void AnimateFull()
    {
        for (var index = 0; index < _segments.Count; index++)
        {
            AnimateSegment(_segments[index], _profile.Segments[index]);
        }

        for (var index = 0; index < _forks.Count; index++)
        {
            AnimateSegment(_forks[index], _profile.Forks[index], transient: true);
        }

        AnimateHead();
        ScheduleImpact();

        if (_muzzleFlash is { } flash)
        {
            FadeFlash(flash, MuzzleScale, MuzzleFlashMilliseconds);
        }
    }

    /// <summary>
    /// Holds a piece invisible until the bright head reaches its start ratio, lights it, then fades
    /// it. A fork is transient and fades on its own short clock, so the crackle never becomes part
    /// of the straight trail left behind the head.
    /// </summary>
    private void AnimateSegment(Canvas group, PpcBoltSegment segment, bool transient = false)
    {
        var total = Math.Max(1, _profile.TotalDuration.TotalMilliseconds);
        var flight = Math.Max(0, _profile.FlightDuration.TotalMilliseconds);
        var start = Math.Min(
            Math.Clamp(segment.StartRatio, 0, 1) * flight,
            Math.Max(0, total - 1));
        var remaining = Math.Max(1, total - start);
        var light = Math.Max(1, Math.Min(SegmentLightMilliseconds, remaining * 0.6));
        var fade = transient
            ? Math.Max(1, Math.Min(ForkFadeMilliseconds, Math.Max(1, remaining - light)))
            : Math.Max(1, remaining - light);

        Track(group.Animate(b => b.Keyframes(k =>
        {
            k.Frame(f => f.Opacity(0).Duration(Math.Max(1, start)).Ease(Eases.None));
            k.Frame(f => f.Opacity(1).Duration(light).Ease(Eases.None));
            k.Frame(f => f.Opacity(0).Duration(fade).Ease(Eases.OutQuad));
        })));
    }

    private void AnimateHead()
    {
        if (_head is not { } head) return;

        head.Opacity = 1;
        var flight = Math.Max(1, _profile.FlightDuration.TotalMilliseconds);
        var travel = head.Animate(b => b
            .X(to: _impact.X - _origin.X)
            .Y(to: _impact.Y - _origin.Y)
            .Duration(flight)
            .Ease(Eases.None));
        Track(travel);

        travel.Then(_ =>
        {
            if (_disposed || _head is not { } arrived) return;
            Track(arrived.Animate(b => b
                .Opacity(to: 0)
                .Duration(HeadFadeMilliseconds)
                .Ease(Eases.None)));
        });
    }

    private void ScheduleImpact()
    {
        var delay = Math.Max(0, _profile.FlightDuration.TotalMilliseconds);
        if (delay <= 1)
        {
            EmitImpact();
            return;
        }

        var timer = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = delay,
            Autoplay = true,
            OnComplete = _ => EmitImpact()
        }));
        _timers.Add(timer);
    }

    /// <summary>
    /// A short radial burst of blue sparks with a hot centre, fading and expanding from the impact
    /// point. A miss still leaves a smaller puff, because the bolt lands on the hex edge.
    /// </summary>
    private void EmitImpact()
    {
        if (_disposed) return;

        var duration = Math.Max(1, _profile.ImpactDuration.TotalMilliseconds);
        var radius = Math.Max(4, _profile.ImpactRadius * 2.2);
        var group = new Canvas
        {
            Width = radius * 2,
            Height = radius * 2,
            Opacity = 0,
            IsHitTestVisible = false,
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            Tag = ImpactTag
        };
        SetLeft(group, _impact.X - radius);
        SetTop(group, _impact.Y - radius);

        var center = new Point(radius, radius);
        var coreThickness = Math.Max(1, _profile.CoreThickness);
        for (var index = 0; index < BurstRayCount; index++)
        {
            var angle = index * Math.PI * 2 / BurstRayCount + 0.35;
            var length = radius * (index % 2 == 0 ? 0.85 : 0.6);
            var end = new Point(
                center.X + Math.Cos(angle) * length,
                center.Y + Math.Sin(angle) * length);
            group.Children.Add(CreateLine(_brush, coreThickness, 0.7, center, end));
            group.Children.Add(CreateLine(_coreBrush, coreThickness * 0.6, 0.9, center, end));
        }

        var dotRadius = Math.Max(2, _profile.ImpactRadius * 0.6);
        var dot = new Ellipse
        {
            Width = dotRadius * 2,
            Height = dotRadius * 2,
            Fill = _coreBrush,
            IsHitTestVisible = false
        };
        SetLeft(dot, radius - dotRadius);
        SetTop(dot, radius - dotRadius);
        group.Children.Add(dot);

        Children.Add(group);
        Track(group.Animate(b => b
            .Opacity(from: 1, to: 0)
            .Scale(from: 0.35, to: 1.5)
            .Duration(duration)
            .Ease(Eases.OutQuad)));
    }

    private void CreateBolt()
    {
        foreach (var segment in _profile.Segments)
        {
            var group = CreateSegment(segment, SegmentTag);
            _segments.Add(group);
            Children.Add(group);
        }

        foreach (var fork in _profile.Forks)
        {
            var group = CreateSegment(fork, ForkTag);
            _forks.Add(group);
            Children.Add(group);
        }

        _head = CreateHead();
        Children.Add(_head);

        _muzzleFlash = CreateFlash(_coreBrush, _profile.MuzzleRadius, _origin);
        _muzzleFlash.Opacity = 0;
        Children.Add(_muzzleFlash);
    }

    private Canvas CreateSegment(PpcBoltSegment segment, string tag)
    {
        var start = new Point(segment.Start.X, segment.Start.Y);
        var end = new Point(segment.End.X, segment.End.Y);
        var group = new Canvas
        {
            Width = Width,
            Height = Height,
            Opacity = 0,
            IsHitTestVisible = false,
            Tag = tag
        };
        group.Children.Add(CreateLine(_brush, _profile.HaloThickness, HaloOpacity, start, end));
        group.Children.Add(CreateLine(_brush, _profile.GlowThickness, GlowOpacity, start, end));
        group.Children.Add(CreateLine(_coreBrush, _profile.CoreThickness, CoreOpacity, start, end));
        return group;
    }

    private Canvas CreateHead()
    {
        var head = new Canvas
        {
            Width = Width,
            Height = Height,
            Opacity = 0,
            IsHitTestVisible = false,
            Tag = HeadTag
        };
        head.Children.Add(CreateFlash(_brush, _profile.HeadRadius * 2.4, _origin));
        head.Children.Add(CreateFlash(_coreBrush, _profile.HeadRadius, _origin));
        return head;
    }

    /// <summary>
    /// Reduced motion: the whole jagged bolt is drawn at once as a static glow and core, with a
    /// small impact dot, then fades in, holds and fades out. Nothing travels, so no head, charge
    /// flash or burst is created.
    /// </summary>
    private Canvas CreateReducedGroup()
    {
        var group = new Canvas
        {
            Width = Width,
            Height = Height,
            Opacity = 0,
            IsHitTestVisible = false,
            Tag = ReducedTag
        };

        foreach (var segment in _profile.Segments)
        {
            AddStaticSegment(group, segment);
        }

        foreach (var fork in _profile.Forks)
        {
            AddStaticSegment(group, fork);
        }

        if (_profile.IsHit)
        {
            var dot = CreateFlash(
                _brush, Math.Max(2, _profile.ImpactRadius * 0.7), _impact);
            dot.Opacity = ReducedImpactOpacity;
            group.Children.Add(dot);
        }

        Children.Add(group);
        return group;
    }

    private void AddStaticSegment(Canvas group, PpcBoltSegment segment)
    {
        var start = new Point(segment.Start.X, segment.Start.Y);
        var end = new Point(segment.End.X, segment.End.Y);
        group.Children.Add(CreateLine(_brush, _profile.GlowThickness, 0.4, start, end));
        group.Children.Add(CreateLine(_coreBrush, _profile.CoreThickness, CoreOpacity, start, end));
    }

    private void AnimateReduced(double total)
    {
        if (_reducedGroup is not { } group) return;

        var fadeIn = Math.Min(40, total * 0.3);
        var fadeOut = Math.Min(60, total * 0.4);
        var hold = Math.Max(0, total - fadeIn - fadeOut);

        Track(group.Animate(b => b.Keyframes(k =>
        {
            k.Frame(f => f.Opacity(ReducedOpacity).Duration(Math.Max(1, fadeIn)).Ease(Eases.None));
            k.Frame(f => f.Opacity(ReducedOpacity).Duration(Math.Max(1, hold)).Ease(Eases.None));
            k.Frame(f => f.Opacity(0).Duration(Math.Max(1, fadeOut)).Ease(Eases.None));
        })));
    }

    private void FadeFlash(Ellipse flash, double scaleTo, double duration)
    {
        Track(flash.Animate(b => b
            .Opacity(from: 1, to: 0)
            .Scale(from: 0.35, to: scaleTo)
            .Duration(Math.Max(1, duration))
            .Ease(Eases.OutQuad)));
    }

    private void Track(Animation animation) => _animations.Add(animation);

    private void Complete()
    {
        if (_disposed) return;
        _lifetime = null;
        Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _lifetime?.Cancel();
        _lifetime = null;
        foreach (var timer in _timers)
        {
            timer.Cancel();
        }

        _timers.Clear();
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

    private static Line CreateLine(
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
            StrokeThickness = Math.Max(1, thickness),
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
            Opacity = 1,
            IsHitTestVisible = false,
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
        };
        SetLeft(flash, center.X - radius);
        SetTop(flash, center.Y - radius);
        return flash;
    }

    /// <summary>
    /// Blends the palette colour toward white for the hot centre, keeping the source alpha so a
    /// translucent palette brush still lets what is behind it show through.
    /// </summary>
    private static IBrush CreateCoreBrush(IBrush brush)
    {
        if (brush is not ISolidColorBrush solid) return brush;

        const double whiteMix = 0.55;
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

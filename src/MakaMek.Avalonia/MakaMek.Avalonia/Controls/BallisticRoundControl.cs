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
/// The ballistic renderer for one resolved attack: a muzzle flash, then one fast round for an
/// autocannon or a sustained stream of small rounds for a machine gun, each trailing a tapered
/// tracer and ending in a puff of impact dust. It draws in map/content coordinates, so the map's
/// pan/zoom transform applies without being mirrored inside the control.
/// </summary>
/// <remarks>
/// Rounds are small canvases translated by the <c>X</c>/<c>Y</c> shorthands, which compose into a
/// bridge-owned <see cref="RenderTransform"/>; the trail is baked into local coordinates once, so
/// nothing writes a transform by hand. The effect disposes itself when the burst is over and leaves
/// no running timer or animation behind.
/// </remarks>
internal sealed class BallisticRoundControl : Canvas, IWeaponAttackEffect
{
    private const double FallbackSize = HexCoordinatesPixelExtensions.HexWidth;
    private const double CoreMix = 0.5;
    private const double TrailOpacity = 0.45;
    private const double CoreOpacity = 0.95;
    private const double ReducedOpacity = 0.65;
    private const double ReducedImpactOpacity = 0.7;
    private const double MuzzleFlashMilliseconds = 70;
    private const double MuzzleScale = 1.5;
    private const int DustParticles = 3;
    private const double Epsilon = 1e-6;

    private readonly WeaponAttackVisual _visual;
    private readonly BallisticRoundProfile _profile;
    private readonly IBrush _brush;
    private readonly Color _color;
    private readonly Point _origin;
    private readonly Point _impact;
    private readonly double _directionX;
    private readonly double _directionY;
    private readonly ControlScope _scope;
    private readonly List<Animation> _animations = [];
    private readonly List<Timer> _timers = [];
    private readonly List<Canvas> _rounds = [];
    private readonly List<Point> _endpoints = [];
    private Ellipse? _muzzleFlash;
    private readonly Canvas? _reducedGroup;
    private Timer? _lifetime;
    private bool _started;
    private bool _disposed;

    public BallisticRoundControl(
        WeaponAttackVisual visual,
        BallisticRoundProfile profile,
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
        _color = (_brush as ISolidColorBrush)?.Color ?? Colors.White;
        _origin = new Point(visual.Origin.X, visual.Origin.Y);
        _impact = new Point(visual.Impact.X, visual.Impact.Y);

        var direction = ResolveDirection(_origin, _impact);
        _directionX = direction.X;
        _directionY = direction.Y;

        if (visual.IsReducedMotion)
        {
            _reducedGroup = CreateReducedGroup();
        }
        else
        {
            CreateRounds();
        }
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

        if (_visual.IsReducedMotion)
        {
            var total = Math.Max(1, _profile.TotalDuration.TotalMilliseconds);
            AnimateReduced(total);
            _lifetime = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
            {
                Duration = total,
                Autoplay = true,
                OnComplete = _ => Complete()
            }));
            return;
        }

        AnimateFull();
    }

    /// <summary>
    /// Full motion: a muzzle flash, then each round launched on its stagger, with the impact dust
    /// starting when the round arrives.
    /// </summary>
    private void AnimateFull()
    {
        if (_muzzleFlash is { } flash)
        {
            FadeFlash(flash, MuzzleScale, MuzzleFlashMilliseconds);
        }

        var interval = _profile.RoundInterval.TotalMilliseconds;
        for (var index = 0; index < _rounds.Count; index++)
        {
            var round = _rounds[index];
            var endpoint = _endpoints[index];
            var endsBurst = index == _rounds.Count - 1;
            Schedule(interval * index, () => LaunchRound(round, endpoint, endsBurst));
        }
    }

    private void LaunchRound(Canvas round, Point endpoint, bool endsBurst)
    {
        if (_disposed) return;

        round.Opacity = 1;
        var flight = round.Animate(b => b
            .X(to: endpoint.X - _origin.X)
            .Y(to: endpoint.Y - _origin.Y)
            .Duration(Math.Max(1, _profile.FlightDuration.TotalMilliseconds))
            .Ease(Eases.None));
        Track(flight);

        flight.Then(_ =>
        {
            if (_disposed) return;
            EmitImpact(round, endpoint);
            if (endsBurst) StartLifetime();
        });
    }

    /// <summary>
    /// Ends the effect once the last round's dust has faded. Starting the clock after the last
    /// impact, rather than at a fixed total, keeps a late-launching burst from being cut off.
    /// </summary>
    private void StartLifetime()
    {
        _lifetime = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = Math.Max(1, _profile.ImpactDuration.TotalMilliseconds),
            Autoplay = true,
            OnComplete = _ => Complete()
        }));
    }

    private void EmitImpact(Canvas round, Point point)
    {
        if (_disposed) return;

        round.Opacity = 0;

        var radius = Math.Max(1, _profile.ImpactRadius * 0.5);
        var duration = Math.Max(1, _profile.ImpactDuration.TotalMilliseconds);
        var rotation = Random.Shared.NextDouble() * Math.PI * 2;

        for (var index = 0; index < DustParticles; index++)
        {
            var angle = rotation + index * Math.PI * 2 / DustParticles;
            var spread = _profile.ImpactRadius * 0.45;
            var center = new Point(
                point.X + Math.Cos(angle) * spread,
                point.Y + Math.Sin(angle) * spread);
            var dust = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Fill = _brush,
                Opacity = 0,
                IsHitTestVisible = false,
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
            };
            SetLeft(dust, center.X - radius);
            SetTop(dust, center.Y - radius);
            Children.Add(dust);

            Track(dust.Animate(b => b
                .Opacity(from: 1, to: 0)
                .Scale(from: 0.4, to: 1.5)
                .Duration(duration)
                .Ease(Eases.OutQuad)));
        }
    }

    /// <summary>
    /// Reduced motion: one static low-opacity line and a small impact dot, no burst and no muzzle
    /// flash. It still fades out so the ambient layer is left clean.
    /// </summary>
    private void AnimateReduced(double total)
    {
        if (_reducedGroup is not { } group) return;

        var fadeIn = Math.Min(24, total * 0.3);
        var fadeOut = Math.Min(40, total * 0.4);
        var hold = Math.Max(0, total - fadeIn - fadeOut);

        Track(group.Animate(b => b.Keyframes(k =>
        {
            k.Frame(f => f.Opacity(ReducedOpacity).Duration(Math.Max(1, fadeIn)).Ease(Eases.None));
            k.Frame(f => f.Opacity(ReducedOpacity).Duration(Math.Max(1, hold)).Ease(Eases.None));
            k.Frame(f => f.Opacity(0).Duration(Math.Max(1, fadeOut)).Ease(Eases.None));
        })));
    }

    private void CreateRounds()
    {
        _muzzleFlash = CreateFlash(_brush, _profile.MuzzleRadius, _origin);
        _muzzleFlash.Opacity = 0;
        Children.Add(_muzzleFlash);

        // Burst rounds spread a little, perpendicular to the line of fire, so a machine-gun burst
        // reads as several rounds while the single autocannon round always lands exactly on target.
        var perpendicularX = -_directionY;
        var perpendicularY = _directionX;
        var spread = _profile.SpreadRadius;

        for (var index = 0; index < _profile.RoundCount; index++)
        {
            var offset = spread > 0 && index > 0
                ? (Random.Shared.NextDouble() * 2 - 1) * spread
                : 0;
            var endpoint = new Point(
                _impact.X + perpendicularX * offset,
                _impact.Y + perpendicularY * offset);

            var round = CreateRound(endpoint);
            _rounds.Add(round);
            _endpoints.Add(endpoint);
            Children.Add(round);
        }
    }

    /// <summary>
    /// One round is a small canvas whose children are drawn once in local coordinates: a faint tail,
    /// a bright core and the round head at the centre. Only its position is animated. The tail points
    /// back along the line from the origin to this round's own endpoint, so a spread round still
    /// trails along its travel direction.
    /// </summary>
    private Canvas CreateRound(Point endpoint)
    {
        var (directionX, directionY) = ResolveDirection(_origin, endpoint);
        var half = _profile.TracerLength + _profile.HeadRadius + 2;
        var size = half * 2;
        var tailX = half - directionX * _profile.TracerLength;
        var tailY = half - directionY * _profile.TracerLength;
        var coreStartX = half - directionX * _profile.TracerLength * 0.45;
        var coreStartY = half - directionY * _profile.TracerLength * 0.45;

        var round = new Canvas
        {
            Width = size,
            Height = size,
            Opacity = 0,
            IsHitTestVisible = false
        };
        SetLeft(round, _origin.X - half);
        SetTop(round, _origin.Y - half);

        round.Children.Add(new Line
        {
            StartPoint = new Point(tailX, tailY),
            EndPoint = new Point(half, half),
            Stroke = _brush,
            StrokeThickness = Math.Max(1, _profile.TracerWidth * 0.7),
            StrokeLineCap = PenLineCap.Round,
            Opacity = TrailOpacity,
            IsHitTestVisible = false
        });
        round.Children.Add(new Line
        {
            StartPoint = new Point(coreStartX, coreStartY),
            EndPoint = new Point(half, half),
            Stroke = _brush,
            StrokeThickness = Math.Max(1, _profile.TracerWidth),
            StrokeLineCap = PenLineCap.Round,
            Opacity = CoreOpacity,
            IsHitTestVisible = false
        });

        var headRadius = Math.Max(1, _profile.HeadRadius);
        var head = new Ellipse
        {
            Width = headRadius * 2,
            Height = headRadius * 2,
            Fill = CreateCoreBrush(),
            IsHitTestVisible = false
        };
        SetLeft(head, half - headRadius);
        SetTop(head, half - headRadius);
        round.Children.Add(head);

        return round;
    }

    private Canvas CreateReducedGroup()
    {
        var group = new Canvas
        {
            Width = Width,
            Height = Height,
            Opacity = 0,
            IsHitTestVisible = false
        };

        group.Children.Add(new Line
        {
            StartPoint = _origin,
            EndPoint = _impact,
            Stroke = _brush,
            StrokeThickness = Math.Max(1, _profile.TracerWidth),
            StrokeLineCap = PenLineCap.Round,
            IsHitTestVisible = false
        });

        var impactRadius = Math.Max(2, _profile.ImpactRadius * 0.7);
        var dot = CreateFlash(_brush, impactRadius, _impact);
        dot.Opacity = ReducedImpactOpacity;
        group.Children.Add(dot);

        Children.Add(group);
        return group;
    }

    private void Schedule(double delay, Action action)
    {
        if (delay <= 0)
        {
            action();
            return;
        }

        var timer = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = delay,
            Autoplay = true,
            OnComplete = _ =>
            {
                if (!_disposed) action();
            }
        }));
        _timers.Add(timer);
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

    private static (double X, double Y) ResolveDirection(Point from, Point to)
    {
        var offsetX = to.X - from.X;
        var offsetY = to.Y - from.Y;
        var distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY);
        return distance > Epsilon ? (offsetX / distance, offsetY / distance) : (1, 0);
    }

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
        SetLeft(flash, center.X - radius);
        SetTop(flash, center.Y - radius);
        return flash;
    }

    /// <summary>
    /// Blends the palette colour toward white for the hot round head, keeping the source alpha so a
    /// translucent palette brush still lets what is behind it show through.
    /// </summary>
    private IBrush CreateCoreBrush() =>
        new SolidColorBrush(Color.FromArgb(
            _color.A,
            BlendToWhite(_color.R, CoreMix),
            BlendToWhite(_color.G, CoreMix),
            BlendToWhite(_color.B, CoreMix)));

    private static byte BlendToWhite(byte channel, double amount) =>
        (byte)Math.Clamp(channel + (255 - channel) * amount, 0, 255);
}

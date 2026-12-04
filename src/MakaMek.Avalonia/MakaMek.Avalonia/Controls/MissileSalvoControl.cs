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
/// The missile renderer for one resolved attack: staggered dots with a short exhaust trail fly along
/// an arc (LRMs) or a flatter path (SRMs), each leaving a trail of smoke puffs and ending in impact
/// dust. It draws in map/content coordinates, so the map's pan/zoom transform applies without being
/// mirrored inside the control.
/// </summary>
/// <remarks>
/// Each missile is a small canvas translated by a Presto motion path along its own sampled arc; the
/// smoke puffs are ordinary ellipses pre-placed on that same arc and faded in when the missile
/// reaches them. Nothing touches the particle budget, and disposing the effect cancels every timer,
/// animation and the scope, leaving the ambient layer clean.
/// </remarks>
internal sealed class MissileSalvoControl : Canvas, IWeaponAttackEffect
{
    private const string SmokeResourceKey = "WeaponAttackSmokeBrush";
    private const double FallbackSize = HexCoordinatesPixelExtensions.HexWidth;
    private const double CoreMix = 0.5;
    private const double HeadOpacity = 0.95;
    private const double GlowOpacity = 0.35;
    private const double SmokePeakOpacity = 0.7;
    private const double SmokeDrift = 8;
    private const double ReducedOpacity = 0.65;
    private const double ReducedImpactOpacity = 0.7;
    private const double TailLengthRatio = 5;
    private const double TailWidthRatio = 0.45;
    private const int ImpactParticles = 3;
    private const int PathSamples = 9;
    private const double Epsilon = 1e-6;

    private readonly WeaponAttackVisual _visual;
    private readonly MissileSalvoProfile _profile;
    private readonly IBrush _brush;
    private readonly IBrush _smokeBrush;
    private readonly Color _color;
    private readonly Point _origin;
    private readonly Point _impact;
    private readonly ControlScope _scope;
    private readonly List<Animation> _animations = [];
    private readonly List<Timer> _timers = [];
    private readonly List<Missile> _missiles = [];
    private readonly Canvas? _reducedGroup;
    private Timer? _lifetime;
    private bool _started;
    private bool _disposed;

    public MissileSalvoControl(
        WeaponAttackVisual visual,
        MissileSalvoProfile profile,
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
        _smokeBrush = resourcesLocator.TryFindResource(SmokeResourceKey) as IBrush
                      ?? new SolidColorBrush(Color.FromRgb(158, 151, 140));
        _color = (_brush as ISolidColorBrush)?.Color ?? Colors.White;
        _origin = new Point(visual.Origin.X, visual.Origin.Y);
        _impact = new Point(visual.Impact.X, visual.Impact.Y);

        if (visual.IsReducedMotion)
        {
            _reducedGroup = CreateReducedGroup();
        }
        else
        {
            CreateMissiles();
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

    private void AnimateFull()
    {
        var interval = _profile.LaunchInterval.TotalMilliseconds;
        for (var index = 0; index < _missiles.Count; index++)
        {
            var missile = _missiles[index];
            var endsSalvo = index == _missiles.Count - 1;
            Schedule(interval * index, () => LaunchMissile(missile, endsSalvo));
        }
    }

    /// <summary>
    /// Sends one missile along its arc, schedules its smoke puffs on the same path and emits the
    /// impact dust when it lands. The last missile starts the effect's lifetime, so a late launch
    /// or a collapsed frame can never cut the final trail off.
    /// </summary>
    private void LaunchMissile(Missile missile, bool endsSalvo)
    {
        if (_disposed) return;

        missile.Head.Opacity = 1;
        var flight = Math.Max(1, _profile.FlightDuration.TotalMilliseconds);
        var motion = PrestoAvalonia.CreateMotionPath(missile.Path);
        var animation = missile.Head.Animate(b => b
            .X(motion.X)
            .Y(motion.Y)
            .Rotate(motion.Rotate)
            .Duration(flight)
            .Ease(Eases.None));
        Track(animation);

        for (var index = 0; index < missile.Puffs.Count; index++)
        {
            var puff = missile.Puffs[index];
            var delay = flight * (index + 1) / (missile.Puffs.Count + 1);
            Schedule(delay, () => EmitSmoke(puff));
        }

        animation.Then(_ =>
        {
            if (_disposed) return;
            EmitImpact(missile, endsSalvo);
        });
    }

    private void EmitSmoke(Ellipse puff)
    {
        if (_disposed) return;

        Track(puff.Animate(b => b
            .Opacity(from: SmokePeakOpacity, to: 0)
            .Scale(from: 0.45, to: 2.0)
            .Y(to: -SmokeDrift)
            .Duration(Math.Max(1, _profile.SmokeDuration.TotalMilliseconds))
            .Ease(Eases.OutQuad)));
    }

    private void EmitImpact(Missile missile, bool endsSalvo)
    {
        if (_disposed) return;

        missile.Head.Opacity = 0;

        var radius = Math.Max(1, _profile.SmokeRadius);
        var duration = Math.Max(1, _profile.SmokeDuration.TotalMilliseconds);
        var rotation = Random.Shared.NextDouble() * Math.PI * 2;

        for (var index = 0; index < ImpactParticles; index++)
        {
            var angle = rotation + index * Math.PI * 2 / ImpactParticles;
            var spread = _profile.SmokeRadius * 0.45;
            var center = new Point(
                missile.End.X + Math.Cos(angle) * spread,
                missile.End.Y + Math.Sin(angle) * spread);
            var dust = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Fill = _smokeBrush,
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

        if (endsSalvo) StartLifetime();
    }

    private void StartLifetime()
    {
        _lifetime = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = Math.Max(1, _profile.SmokeDuration.TotalMilliseconds),
            Autoplay = true,
            OnComplete = _ => Complete()
        }));
    }

    /// <summary>
    /// Reduced motion: a single low-opacity line to the impact point and a static dot, no missiles
    /// and no smoke. It still fades out so the ambient layer is left clean.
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

    private void CreateMissiles()
    {
        foreach (var track in _profile.Tracks)
        {
            var start = new Point(_origin.X + track.StartOffset.X, _origin.Y + track.StartOffset.Y);
            var end = new Point(_impact.X + track.ImpactOffset.X, _impact.Y + track.ImpactOffset.Y);
            var path = BuildPath(start, end, track.ArcHeight);
            var group = new Canvas { IsHitTestVisible = false };
            var puffs = CreateSmoke(path);
            foreach (var puff in puffs)
            {
                group.Children.Add(puff);
            }

            var head = CreateHead();
            group.Children.Add(head);
            Children.Add(group);
            _missiles.Add(new Missile(head, path, end, puffs));
        }
    }

    /// <summary>
    /// Samples the quadratic arc the missile rides. The control point is pushed to the side of the
    /// straight line by the track's arc height, so an LRM lobs over the board while an SRM stays
    /// flat. The same samples drive both the motion path and the smoke positions.
    /// </summary>
    private static List<Point> BuildPath(Point start, Point end, double arcHeight)
    {
        var offsetX = end.X - start.X;
        var offsetY = end.Y - start.Y;
        var length = Math.Sqrt(offsetX * offsetX + offsetY * offsetY);
        var normalX = length > Epsilon ? offsetY / length : 0;
        var normalY = length > Epsilon ? -offsetX / length : -1;
        var control = new Point(
            (start.X + end.X) / 2 + normalX * arcHeight,
            (start.Y + end.Y) / 2 + normalY * arcHeight);

        var points = new List<Point>(PathSamples);
        for (var index = 0; index < PathSamples; index++)
        {
            var t = index / (double)(PathSamples - 1);
            var inverse = 1 - t;
            points.Add(new Point(
                inverse * inverse * start.X + 2 * inverse * t * control.X + t * t * end.X,
                inverse * inverse * start.Y + 2 * inverse * t * control.Y + t * t * end.Y));
        }

        return points;
    }

    private List<Ellipse> CreateSmoke(IReadOnlyList<Point> path)
    {
        var puffs = new List<Ellipse>(_profile.SmokePuffsPerMissile);
        var radius = Math.Max(1, _profile.SmokeRadius);
        for (var index = 1; index <= _profile.SmokePuffsPerMissile; index++)
        {
            var fraction = index / (double)(_profile.SmokePuffsPerMissile + 1);
            var point = SamplePath(path, fraction);
            var puff = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Fill = _smokeBrush,
                Opacity = 0,
                IsHitTestVisible = false,
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
            };
            SetLeft(puff, point.X - radius);
            SetTop(puff, point.Y - radius);
            puffs.Add(puff);
        }

        return puffs;
    }

    /// <summary>
    /// One missile is a small canvas whose centre sits on the path point and whose children are a
    /// faint glow, a short exhaust tail pointing backwards and the bright head. Only its X/Y and
    /// rotation are animated, so the tail always trails along the travel direction.
    /// </summary>
    private Canvas CreateHead()
    {
        var radius = Math.Max(1, _profile.HeadRadius);
        var glowRadius = Math.Max(radius, _profile.GlowRadius);
        var tailLength = Math.Max(3, radius * TailLengthRatio);
        var half = Math.Max(glowRadius, tailLength) + 1;

        var head = new Canvas
        {
            Width = half * 2,
            Height = half * 2,
            Opacity = 0,
            IsHitTestVisible = false,
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
        };
        SetLeft(head, -half);
        SetTop(head, -half);

        var glow = new Ellipse
        {
            Width = glowRadius * 2,
            Height = glowRadius * 2,
            Fill = _brush,
            Opacity = GlowOpacity,
            IsHitTestVisible = false
        };
        SetLeft(glow, half - glowRadius);
        SetTop(glow, half - glowRadius);
        head.Children.Add(glow);

        head.Children.Add(new Line
        {
            StartPoint = new Point(half - tailLength, half),
            EndPoint = new Point(half, half),
            Stroke = _brush,
            StrokeThickness = Math.Max(1, radius * TailWidthRatio),
            StrokeLineCap = PenLineCap.Round,
            Opacity = HeadOpacity,
            IsHitTestVisible = false
        });

        var dot = new Ellipse
        {
            Width = radius * 2,
            Height = radius * 2,
            Fill = CreateCoreBrush(),
            IsHitTestVisible = false
        };
        SetLeft(dot, half - radius);
        SetTop(dot, half - radius);
        head.Children.Add(dot);

        return head;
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
            StrokeThickness = Math.Max(1, _visual.Thickness),
            StrokeLineCap = PenLineCap.Round,
            IsHitTestVisible = false
        });

        var impactRadius = Math.Max(2, _profile.SmokeRadius * 0.8);
        var dot = new Ellipse
        {
            Width = impactRadius * 2,
            Height = impactRadius * 2,
            Fill = _brush,
            Opacity = ReducedImpactOpacity,
            IsHitTestVisible = false
        };
        SetLeft(dot, _impact.X - impactRadius);
        SetTop(dot, _impact.Y - impactRadius);
        group.Children.Add(dot);

        Children.Add(group);
        return group;
    }

    private static Point SamplePath(IReadOnlyList<Point> path, double fraction)
    {
        var position = Math.Clamp(fraction, 0, 1) * (path.Count - 1);
        var index = Math.Min((int)position, path.Count - 2);
        var remainder = position - index;
        var from = path[index];
        var to = path[index + 1];
        return new Point(
            from.X + (to.X - from.X) * remainder,
            from.Y + (to.Y - from.Y) * remainder);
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

    /// <summary>
    /// Blends the palette colour toward white for the hot head, keeping the source alpha so a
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

    private sealed record Missile(
        Canvas Head,
        IReadOnlyList<Point> Path,
        Point End,
        IReadOnlyList<Ellipse> Puffs);
}

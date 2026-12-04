using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using MonacoLabs.Presto;
using MonacoLabs.Presto.Compositor;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// The flamer renderer for one resolved attack: a sustained cone of fire particles that cools into
/// smoke, plus a short impact puff when the shot hits. It draws in map/content coordinates on the
/// map's shared particle layer, so the pan/zoom transform applies and the particle simulation runs
/// off the UI thread.
/// </summary>
/// <remarks>
/// The particle systems live on the <see cref="ParticleScene"/> hosted by the map's
/// <see cref="CompositorCanvas"/>. They are added on the render thread through
/// <see cref="CompositorCanvas.Invoke{TScene}"/>, because a <see cref="ParticleScene"/> accepts
/// systems only on its own thread. Reduced motion swaps the scene for two static cones, so it emits
/// nothing. The bounded lifetime timer removes the effect after the last plume has faded.
/// </remarks>
internal sealed class FlamerJetControl : Canvas, IWeaponAttackEffect
{
    private const string SmokeResourceKey = "WeaponAttackSmokeBrush";
    private const double FallbackSize = HexCoordinatesPixelExtensions.HexWidth;
    private const double ReducedPeakOpacity = 0.75;
    private const double SmokeConeOpacity = 0.35;
    private const double FireConeOpacity = 0.85;
    private const double ImpactOpacity = 0.7;
    private const double Epsilon = 1e-6;

    private readonly WeaponAttackVisual _visual;
    private readonly FlamerJetProfile _profile;
    private readonly IBrush _fireBrush;
    private readonly IBrush _smokeBrush;
    private readonly Color _fireColor;
    private readonly Color _smokeColor;
    private readonly ControlScope _scope;
    private readonly CompositorCanvas _particleLayer;
    private readonly Canvas? _reducedGroup;
    private readonly List<Animation> _animations = [];
    private Timer? _timer;
    private bool _started;
    private bool _disposed;

    public FlamerJetControl(
        WeaponAttackVisual visual,
        FlamerJetProfile profile,
        CompositorCanvas particleLayer,
        IAvaloniaResourcesLocator resourcesLocator,
        double width,
        double height)
    {
        _visual = visual;
        _profile = profile;
        _particleLayer = particleLayer;
        Width = width > 0 ? width : FallbackSize;
        Height = height > 0 ? height : FallbackSize * 2;
        IsHitTestVisible = false;
        SetLeft(this, 0);
        SetTop(this, 0);

        _scope = PrestoAvalonia.CreateScope(this);
        _fireBrush = resourcesLocator.TryFindResource(visual.ColorResourceKey) as IBrush
                    ?? Brushes.OrangeRed;
        _smokeBrush = resourcesLocator.TryFindResource(SmokeResourceKey) as IBrush
                      ?? new SolidColorBrush(Color.FromRgb(158, 151, 140));
        _fireColor = (_fireBrush as ISolidColorBrush)?.Color ?? Colors.OrangeRed;
        _smokeColor = (_smokeBrush as ISolidColorBrush)?.Color ?? Color.FromRgb(158, 151, 140);

        if (visual.IsReducedMotion)
        {
            _reducedGroup = CreateReducedGroup();
        }
    }

    public event EventHandler? Completed;

    internal FlamerJetProfile Profile => _profile;

    internal CompositorCanvas ParticleCanvas => _particleLayer;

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
            // The compositor queues messages posted before it attaches and sends them right behind
            // the attach message, so the emitters always reach the live scene.
            EmitJet();
        }

        _timer = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = total,
            Autoplay = true,
            OnComplete = _ => Complete()
        }));
    }

    private void EmitJet()
    {
        if (_disposed) return;

        var origin = new Point(_visual.Origin.X, _visual.Origin.Y);
        _particleLayer.Invoke<ParticleScene>(scene =>
        {
            scene.Add(FlamerParticleRecipe.CreateFire(_profile, _fireColor), origin);
            scene.Add(FlamerParticleRecipe.CreateSmoke(_profile, _smokeColor), origin);
        });

        ScheduleImpact();
    }

    private void ScheduleImpact()
    {
        if (!_profile.IsHit) return;

        var delay = Math.Max(0, _profile.ImpactDelay.TotalMilliseconds);
        if (delay <= 1)
        {
            EmitImpact();
            return;
        }

        _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = delay,
            Autoplay = true,
            OnComplete = _ => EmitImpact()
        }));
    }

    private void EmitImpact()
    {
        if (_disposed) return;

        var impact = new Point(_visual.Impact.X, _visual.Impact.Y);
        _particleLayer.Invoke<ParticleScene>(scene =>
            scene.Add(FlamerParticleRecipe.CreateImpact(_profile, _fireColor, _smokeColor), impact));
    }

    /// <summary>
    /// Reduced motion: a static smoke cone with a brighter fire cone inside it and, on a hit, a
    /// small impact dot. Nothing is simulated; the whole group fades in, holds and fades out.
    /// </summary>
    private Canvas CreateReducedGroup()
    {
        var group = new Canvas
        {
            Width = Width,
            Height = Height,
            Opacity = 0,
            IsHitTestVisible = false
        };

        var origin = new Point(_visual.Origin.X, _visual.Origin.Y);
        var impact = new Point(_visual.Impact.X, _visual.Impact.Y);
        var (directionX, directionY) = ResolveDirection(origin, impact);
        var perpendicular = (-directionY, directionX);

        group.Children.Add(CreateCone(
            origin, impact, perpendicular, _profile.ImpactRadius * 2.2,
            _profile.MuzzleRadius * 1.2, _smokeBrush, SmokeConeOpacity));
        group.Children.Add(CreateCone(
            origin, impact, perpendicular, _profile.ImpactRadius * 1.3,
            _profile.MuzzleRadius * 0.8, _fireBrush, FireConeOpacity));

        if (_profile.IsHit)
        {
            var radius = Math.Max(2, _profile.ImpactRadius * 0.6);
            var dot = new Ellipse
            {
                Width = radius * 2,
                Height = radius * 2,
                Fill = _fireBrush,
                Opacity = ImpactOpacity,
                IsHitTestVisible = false
            };
            SetLeft(dot, impact.X - radius);
            SetTop(dot, impact.Y - radius);
            group.Children.Add(dot);
        }

        Children.Add(group);
        return group;
    }

    private static Polygon CreateCone(
        Point origin,
        Point impact,
        (double X, double Y) perpendicular,
        double impactHalfWidth,
        double originHalfWidth,
        IBrush brush,
        double opacity)
    {
        double Near(double value) => Math.Max(0.5, value);

        var originHalf = Near(originHalfWidth * 0.5);
        var impactHalf = Near(impactHalfWidth * 0.5);
        return new Polygon
        {
            Points = new List<Point>
            {
                new(origin.X + perpendicular.X * originHalf, origin.Y + perpendicular.Y * originHalf),
                new(impact.X + perpendicular.X * impactHalf, impact.Y + perpendicular.Y * impactHalf),
                new(impact.X - perpendicular.X * impactHalf, impact.Y - perpendicular.Y * impactHalf),
                new(origin.X - perpendicular.X * originHalf, origin.Y - perpendicular.Y * originHalf)
            },
            Fill = brush,
            Opacity = opacity,
            IsHitTestVisible = false
        };
    }

    private void AnimateReduced(double total)
    {
        if (_reducedGroup is not { } group) return;

        var fadeIn = Math.Min(40, total * 0.3);
        var fadeOut = Math.Min(60, total * 0.4);
        var hold = Math.Max(0, total - fadeIn - fadeOut);

        Track(group.Animate(b => b.Keyframes(k =>
        {
            k.Frame(f => f.Opacity(ReducedPeakOpacity).Duration(Math.Max(1, fadeIn)).Ease(Eases.None));
            k.Frame(f => f.Opacity(ReducedPeakOpacity).Duration(Math.Max(1, hold)).Ease(Eases.None));
            k.Frame(f => f.Opacity(0).Duration(Math.Max(1, fadeOut)).Ease(Eases.None));
        })));
    }

    private void Track(Animation animation) => _animations.Add(animation);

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

    private static (double X, double Y) ResolveDirection(Point from, Point to)
    {
        var offsetX = to.X - from.X;
        var offsetY = to.Y - from.Y;
        var distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY);
        return distance > Epsilon ? (offsetX / distance, offsetY / distance) : (1, 0);
    }
}

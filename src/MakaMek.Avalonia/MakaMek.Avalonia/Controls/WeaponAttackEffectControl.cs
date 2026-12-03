using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using MonacoLabs.Presto;
using Sanet.MakaMek.Avalonia.Controls.Services;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;

namespace Sanet.MakaMek.Avalonia.Controls;

/// <summary>
/// The baseline map effect for one resolved weapon attack: a short line from the weapon origin to
/// the impact point plus an impact flash. The per-weapon-family sub-issues replace this with their
/// own motion, but the lifetime, reduced-motion and map-coordinate rules stay the same.
/// </summary>
/// <remarks>
/// The control is sized to the whole board and draws in map/content coordinates, so it follows the
/// map's pan/zoom transform without mirroring it. It never touches the game state and removes
/// itself from its layer when the bounded effect time is over.
/// </remarks>
internal sealed class WeaponAttackEffectControl : Control, IWeaponAttackEffect
{
    private const double FallbackSize = HexCoordinatesPixelExtensions.HexWidth;

    private readonly WeaponAttackVisual _visual;
    private readonly IBrush _brush;
    private readonly ControlScope _scope;
    private Timer? _timer;
    private Animation? _fadeIn;
    private Animation? _fadeOut;
    private bool _started;
    private bool _disposed;

    public WeaponAttackEffectControl(
        WeaponAttackVisual visual,
        IAvaloniaResourcesLocator resourcesLocator,
        double width,
        double height)
    {
        _visual = visual;
        _brush = resourcesLocator.TryFindResource(visual.ColorResourceKey) as IBrush
                 ?? Brushes.White;
        Width = width > 0 ? width : FallbackSize;
        Height = height > 0 ? height : FallbackSize * 2;
        IsHitTestVisible = false;
        Opacity = 0;
        Canvas.SetLeft(this, 0);
        Canvas.SetTop(this, 0);

        _scope = PrestoAvalonia.CreateScope(this);
    }

    public event EventHandler? Completed;

    Control IWeaponAttackEffect.Control => this;

    public override void Render(DrawingContext context)
    {
        var origin = new Point(_visual.Origin.X, _visual.Origin.Y);
        var impact = new Point(_visual.Impact.X, _visual.Impact.Y);

        context.DrawLine(new Pen(_brush, _visual.Thickness), origin, impact);

        var flashRadius = _visual.IsReducedMotion ? 5 : 9;
        context.DrawEllipse(_brush, null, impact, flashRadius, flashRadius);
    }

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
        var fadeIn = Math.Max(1, Math.Min(40, total / 3));
        var fadeOut = Math.Max(1, total * 0.35);
        var hold = Math.Max(0, total - fadeIn - fadeOut);
        var peakOpacity = _visual.IsReducedMotion ? 0.75 : 1.0;

        // Both animations belong to the control scope, so disposing the effect also disposes them.
        _fadeIn = _scope.Execute(_ => this.Animate(b => b
            .Opacity(from: 0, to: peakOpacity)
            .Duration(fadeIn)
            .Ease(Eases.None)));
        _fadeIn.Then(_ =>
        {
            if (_disposed) return;
            _fadeOut = _scope.Execute(_ => this.Animate(b => b
                .Opacity(to: 0)
                .Delay(hold)
                .Duration(fadeOut)
                .Ease(Eases.OutQuad)));
        });

        _timer = _scope.Execute(_ => Presto.CreateTimer(new TimerParams
        {
            Duration = total,
            Autoplay = true,
            OnComplete = _ => Complete()
        }));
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
        _fadeIn?.Cancel();
        _fadeOut?.Cancel();
        _fadeIn = null;
        _fadeOut = null;
        _scope.Revert();

        if (Parent is Canvas canvas)
        {
            canvas.Children.Remove(this);
        }

        Completed?.Invoke(this, EventArgs.Empty);
    }
}

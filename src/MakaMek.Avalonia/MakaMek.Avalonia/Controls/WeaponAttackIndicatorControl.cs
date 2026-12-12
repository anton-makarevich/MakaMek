using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Avalonia.Controls;

public class WeaponAttackIndicatorControl : Panel, IDisposable
{
    private readonly WeaponAttackIndicatorViewModel _viewModel;
    private readonly Point _from;
    private readonly Point _to;
    private readonly IBrush _color;
    private readonly DirectionalDotsControl? _directionalDots;
    private bool _disposed;

    internal WeaponAttackLineControl? LineControl { get; private set; }
    
    public WeaponAttackIndicatorControl(WeaponAttackIndicatorViewModel viewModel)
    {
        _viewModel = viewModel;
        _from = new Point(viewModel.From.H + HexCoordinatesPixelExtensions.HexWidth * 0.5, viewModel.From.V + HexCoordinatesPixelExtensions.HexHeight * 0.5);
        _to = new Point(viewModel.To.H + HexCoordinatesPixelExtensions.HexWidth * 0.5, viewModel.To.V + HexCoordinatesPixelExtensions.HexHeight * 0.5);
        _color = new SolidColorBrush(Color.Parse(viewModel.AttackerTint));

        if (!HasDrawableLength(_from, _to)) return;

        var (from, to) = GetAdjustedEndpoints();
        LineControl = new WeaponAttackLineControl(from, to, _color, GetDashStyleForWeapon());
        Children.Add(LineControl);
        _directionalDots = new DirectionalDotsControl(
            new LineGeometry { StartPoint = from, EndPoint = to },
            _color);
        Children.Add(_directionalDots);
    }

    private IDashStyle? GetDashStyleForWeapon()
    {
        var weaponType = _viewModel.Weapon.Type;
        return weaponType switch
        {
            WeaponType.Energy => null,
            WeaponType.Missile => DashStyle.Dash,
            WeaponType.Ballistic => DashStyle.DashDotDot,
            _ => null // Default to solid
        };
    }

    private (Point From, Point To) GetAdjustedEndpoints()
    {
        if (_viewModel.LineOffset == 0 || !HasDrawableLength(_from, _to))
        {
            return (_from, _to);
        }

        var dx = _to.X - _from.X;
        var dy = _to.Y - _from.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        var offsetX = (-dy / length) * _viewModel.LineOffset;
        var offsetY = (dx / length) * _viewModel.LineOffset;
        var offset = new Point(offsetX, offsetY);

        return (_from + offset, _to + offset);
    }

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// Whether the two endpoints define a direction. A failed domino link can leave two units in
    /// the same hex, and such a line has no arrow to draw.
    /// </summary>
    internal static bool HasDrawableLength(Point from, Point to) =>
        Distance(from, to) > double.Epsilon;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _directionalDots?.Dispose();
    }

    internal sealed class WeaponAttackLineControl(Point from, Point to, IBrush color, IDashStyle? dashStyle)
        : Control
    {
        private readonly Point _from = from;
        private readonly Point _to = to;
        private readonly IBrush _color = color;
        private readonly IDashStyle? _dashStyle = dashStyle;

        internal Point From => _from;
        internal Point To => _to;
        internal IDashStyle? LineDashStyle => _dashStyle;

        public override void Render(DrawingContext context)
        {
            var pen = new Pen(_color, 2, dashStyle: _dashStyle);
            context.DrawLine(pen, _from, _to);
            DrawArrowhead(context);
        }

        private void DrawArrowhead(DrawingContext context)
        {
            const double arrowSize = 10;
            const double arrowAngle = Math.PI / 6; // 30 degrees

            var direction = _to - _from;
            var length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
            if (length < double.Epsilon) return;
            var normalizedDirection = new Point(direction.X / length, direction.Y / length);

            var angle1 = Math.Atan2(normalizedDirection.Y, normalizedDirection.X) + Math.PI - arrowAngle;
            var angle2 = Math.Atan2(normalizedDirection.Y, normalizedDirection.X) + Math.PI + arrowAngle;

            var arrowPoint1 = new Point(
                _to.X + arrowSize * Math.Cos(angle1),
                _to.Y + arrowSize * Math.Sin(angle1));
            var arrowPoint2 = new Point(
                _to.X + arrowSize * Math.Cos(angle2),
                _to.Y + arrowSize * Math.Sin(angle2));

            var geometry = new StreamGeometry();
            using (var context2 = geometry.Open())
            {
                context2.BeginFigure(_to);
                context2.LineTo(arrowPoint1);
                context2.LineTo(arrowPoint2);
            }

            context.DrawGeometry(_color, null, geometry);
        }
    }
}

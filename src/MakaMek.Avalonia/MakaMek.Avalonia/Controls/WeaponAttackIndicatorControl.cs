using System;
using Avalonia;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Sanet.MakaMek.Core.Models.Units.Components.Weapons;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Avalonia.Controls;

public class WeaponAttackIndicatorControl : DirectionalIndicatorControl
{
    private const double ArrowSize = 10;
    private const double ArrowAngle = Math.PI / 6; // 30 degrees

    private readonly WeaponAttackIndicatorViewModel _viewModel;
    private readonly Point _from;
    private readonly Point _to;
    private readonly IBrush _color;

    internal Path? LinePath { get; private set; }
    internal Path? ArrowPath { get; private set; }

    public WeaponAttackIndicatorControl(WeaponAttackIndicatorViewModel viewModel)
    {
        _viewModel = viewModel;
        _from = new Point(viewModel.From.H + HexCoordinatesPixelExtensions.HexWidth * 0.5, viewModel.From.V + HexCoordinatesPixelExtensions.HexHeight * 0.5);
        _to = new Point(viewModel.To.H + HexCoordinatesPixelExtensions.HexWidth * 0.5, viewModel.To.V + HexCoordinatesPixelExtensions.HexHeight * 0.5);
        _color = new SolidColorBrush(Color.Parse(viewModel.AttackerTint));

        if (!HasDrawableLength(_from, _to)) return;

        var (from, to) = GetAdjustedEndpoints();
        if (!TryCreateArrowheadPoints(from, to, out var arrowTip, out var arrowLeft, out var arrowRight))
            return;

        var bounds = BoundsCovering(DotOverscan, from, to, arrowLeft, arrowRight);
        PlaceIndicator(bounds);

        var localFrom = from - bounds.Position;
        var localTo = to - bounds.Position;
        var geometry = new LineGeometry { StartPoint = localFrom, EndPoint = localTo };

        LinePath = AddPath(
            geometry,
            stroke: _color,
            dashStyle: GetDashStyleForWeapon(_viewModel.Weapon.Type));
        ArrowPath = AddPath(
            CreateArrowheadGeometry(
                arrowTip - bounds.Position,
                arrowLeft - bounds.Position,
                arrowRight - bounds.Position),
            fill: _color);
        AddDots(geometry, _color);
    }

    public WeaponAttackIndicatorViewModel ViewModel => _viewModel;

    internal Geometry? ArrowGeometry => ArrowPath?.Data;

    /// <summary>
    /// Whether this control already draws the same declaration. The map uses it to keep a running
    /// indicator instead of rebuilding it and restarting its dots when other declarations change.
    /// </summary>
    public bool Shows(WeaponAttackIndicatorViewModel viewModel) =>
        _viewModel.AttackerId == viewModel.AttackerId
        && _viewModel.TargetId == viewModel.TargetId
        && _viewModel.From == viewModel.From
        && _viewModel.To == viewModel.To
        && _viewModel.LineOffset == viewModel.LineOffset
        && _viewModel.AttackerTint == viewModel.AttackerTint
        && _viewModel.Weapon.Type == viewModel.Weapon.Type;

    private static IDashStyle? GetDashStyleForWeapon(WeaponType weaponType) =>
        weaponType switch
        {
            WeaponType.Energy => null,
            WeaponType.Missile => DashStyle.Dash,
            WeaponType.Ballistic => DashStyle.DashDotDot,
            _ => null // Default to solid
        };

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

    private static bool TryCreateArrowheadPoints(
        Point from,
        Point to,
        out Point tip,
        out Point left,
        out Point right)
    {
        var direction = to - from;
        var length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
        if (length < double.Epsilon)
        {
            tip = left = right = default;
            return false;
        }

        var normalizedDirection = new Point(direction.X / length, direction.Y / length);
        var angle = Math.Atan2(normalizedDirection.Y, normalizedDirection.X);
        var angle1 = angle + Math.PI - ArrowAngle;
        var angle2 = angle + Math.PI + ArrowAngle;

        tip = to;
        left = new Point(
            to.X + ArrowSize * Math.Cos(angle1),
            to.Y + ArrowSize * Math.Sin(angle1));
        right = new Point(
            to.X + ArrowSize * Math.Cos(angle2),
            to.Y + ArrowSize * Math.Sin(angle2));
        return true;
    }

    private static StreamGeometry CreateArrowheadGeometry(Point tip, Point left, Point right)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        context.BeginFigure(tip);
        context.LineTo(left);
        context.LineTo(right);
        context.EndFigure(true);
        context.SetFillRule(FillRule.NonZero);
        return geometry;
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
}

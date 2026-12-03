using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Presentation.Models.Combat;

/// <summary>
/// Turns a unit's sprite cell and optional MMUX v2 part rect into board pixels. The unit control
/// draws a sprite cell 1:1, centred in the hex, and rotates the whole control around the centre of
/// its hex bounds, so both facts are part of the transform here.
/// </summary>
public static class WeaponAttackGeometry
{
    private const double DegreesToRadians = Math.PI / 180.0;
    private const double Epsilon = 1e-9;

    /// <summary>The centre of a hex in map/content coordinates.</summary>
    public static WeaponAttackPoint ResolveHexCenter(HexCoordinates hex) =>
        new(
            hex.H + HexCoordinatesPixelExtensions.HexWidth / 2.0,
            hex.V + HexCoordinatesPixelExtensions.HexHeight / 2.0);

    /// <summary>
    /// Resolves the centre of a part in map/content coordinates, or the hex centre when the package
    /// has no rect for that part.
    /// </summary>
    public static WeaponAttackPoint ResolvePartCenter(UnitAttackGeometry unit, PartLocation part)
    {
        if (!TryGetRect(unit.Rects, part, out var found)
            || found is not { } rect
            || unit.CellWidth <= 0
            || unit.CellHeight <= 0)
        {
            return ResolveHexCenter(unit.Hex);
        }

        var imageLeft = (HexCoordinatesPixelExtensions.HexWidth - unit.CellWidth) / 2.0;
        var imageTop = (HexCoordinatesPixelExtensions.HexHeight - unit.CellHeight) / 2.0;
        var localX = imageLeft + rect.X + rect.Width / 2.0;
        var localY = imageTop + rect.Y + rect.Height / 2.0;

        // The control rotates around its default RenderTransformOrigin, the centre of the hex.
        const double centerX = HexCoordinatesPixelExtensions.HexWidth / 2.0;
        const double centerY = HexCoordinatesPixelExtensions.HexHeight / 2.0;
        var offsetX = localX - centerX;
        var offsetY = localY - centerY;

        var angle = unit.FacingDegrees * DegreesToRadians;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        return new WeaponAttackPoint(
            unit.Hex.H + centerX + offsetX * cos - offsetY * sin,
            unit.Hex.V + centerY + offsetX * sin + offsetY * cos);
    }

    /// <summary>
    /// Picks a point on the target hex's edge for a miss, along <paramref name="angleDegrees"/>.
    /// The angle is a board-space direction: zero points right, positive turns clockwise.
    /// </summary>
    public static WeaponAttackPoint ResolveHexEdgePoint(HexCoordinates hex, double angleDegrees)
    {
        var center = ResolveHexCenter(hex);
        var radians = angleDegrees * DegreesToRadians;
        var directionX = Math.Cos(radians);
        var directionY = Math.Sin(radians);
        var corners = HexagonGeometry.GetCorners();

        var nearest = double.PositiveInfinity;
        for (var index = 0; index < corners.Length; index++)
        {
            var first = corners[index];
            var second = corners[(index + 1) % corners.Length];
            if (TryIntersectEdge(center, directionX, directionY,
                    hex.H + first.X, hex.V + first.Y,
                    hex.H + second.X, hex.V + second.Y,
                    out var distance)
                && distance < nearest)
            {
                nearest = distance;
            }
        }

        if (double.IsPositiveInfinity(nearest))
        {
            return center;
        }

        return new WeaponAttackPoint(
            center.X + directionX * nearest,
            center.Y + directionY * nearest);
    }

    private static bool TryIntersectEdge(
        WeaponAttackPoint center,
        double directionX,
        double directionY,
        double startX,
        double startY,
        double endX,
        double endY,
        out double distance)
    {
        var edgeX = endX - startX;
        var edgeY = endY - startY;
        var denominator = directionX * edgeY - directionY * edgeX;
        if (Math.Abs(denominator) < Epsilon)
        {
            distance = 0;
            return false;
        }

        var relativeX = startX - center.X;
        var relativeY = startY - center.Y;
        var rayDistance = (relativeX * edgeY - relativeY * edgeX) / denominator;
        var edgePosition = (relativeX * directionY - relativeY * directionX) / denominator;

        if (rayDistance <= Epsilon || edgePosition < -Epsilon || edgePosition > 1 + Epsilon)
        {
            distance = 0;
            return false;
        }

        distance = rayDistance;
        return true;
    }

    private static bool TryGetRect(
        IReadOnlyDictionary<string, UnitPartMaskCell> rects,
        PartLocation part,
        out UnitPartMaskCell? rect)
    {
        foreach (var (name, value) in rects)
        {
            if (name.Equals(part.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                rect = value;
                return true;
            }
        }

        rect = null;
        return false;
    }
}

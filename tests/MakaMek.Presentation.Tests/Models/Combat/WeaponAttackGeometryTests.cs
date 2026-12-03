using Sanet.MakaMek.Assets.Models.Units;
using Sanet.MakaMek.Core.Data.Units.Components;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Combat;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Combat;

public class WeaponAttackGeometryTests
{
    private static readonly UnitPartMaskCell CenterRect = new()
    {
        X = 40,
        Y = 30,
        Width = 20,
        Height = 20
    };

    [Fact]
    public void ResolveHexCenter_ReturnsTheCentreOfTheHex()
    {
        var point = WeaponAttackGeometry.ResolveHexCenter(new HexCoordinates(0, 0));

        point.X.ShouldBe(HexCoordinatesPixelExtensions.HexWidth / 2, 0.001);
        point.Y.ShouldBe(HexCoordinatesPixelExtensions.HexHeight / 2, 0.001);
    }

    [Fact]
    public void ResolvePartCenter_UsesThePartRectCentre()
    {
        var geometry = GeometryWithRect(0);

        var point = WeaponAttackGeometry.ResolvePartCenter(geometry, PartLocation.CenterTorso);

        point.X.ShouldBe(50, 0.001);
        point.Y.ShouldBe(40 + (HexCoordinatesPixelExtensions.HexHeight - 86) / 2, 0.001);
    }

    [Fact]
    public void ResolvePartCenter_RotatesAroundTheHexCentre()
    {
        var geometry = GeometryWithRect(90);

        var point = WeaponAttackGeometry.ResolvePartCenter(geometry, PartLocation.CenterTorso);

        // The cell is slightly shorter than the hex, so its centre sits a fraction below 40. A
        // clockwise quarter turn about the hex centre moves that offset onto the x axis.
        var localY = 40 + (HexCoordinatesPixelExtensions.HexHeight - 86) / 2;
        var centerY = HexCoordinatesPixelExtensions.HexHeight / 2;
        point.X.ShouldBe(HexCoordinatesPixelExtensions.HexWidth / 2 + centerY - localY, 0.001);
        point.Y.ShouldBe(centerY, 0.001);
    }

    [Fact]
    public void ResolvePartCenter_FallsBackToTheHexCentre_WhenThePartRectIsMissing()
    {
        var geometry = GeometryWithRect(0);

        var point = WeaponAttackGeometry.ResolvePartCenter(geometry, PartLocation.LeftArm);

        point.ShouldBe(WeaponAttackGeometry.ResolveHexCenter(geometry.Hex));
    }

    [Fact]
    public void ResolveHexEdgePoint_StopsOnTheHexBorder()
    {
        var point = WeaponAttackGeometry.ResolveHexEdgePoint(new HexCoordinates(0, 0), 0);

        point.X.ShouldBe(HexCoordinatesPixelExtensions.HexWidth, 0.001);
        point.Y.ShouldBe(HexCoordinatesPixelExtensions.HexHeight / 2, 0.001);
    }

    [Fact]
    public void ResolveHexEdgePoint_PointsDownForNinetyDegrees()
    {
        var point = WeaponAttackGeometry.ResolveHexEdgePoint(new HexCoordinates(0, 0), 90);

        point.X.ShouldBe(HexCoordinatesPixelExtensions.HexWidth / 2, 0.001);
        point.Y.ShouldBe(HexCoordinatesPixelExtensions.HexHeight, 0.001);
    }

    [Fact]
    public void Factory_ReturnsNull_WhenTheAttackerHasNoVisualMetadata()
    {
        var request = Request();
        var attacker = GeometryWithRect(0) with
        {
            Rects = new Dictionary<string, UnitPartMaskCell>(),
            CellWidth = 0,
            CellHeight = 0
        };
        var target = GeometryWithRect(0);

        var visual = WeaponAttackVisualFactory.Create(request, attacker, target, 0, false);

        visual.ShouldBeNull();
    }

    [Fact]
    public void Factory_FallsBackToTheHexCentre_WhenTheAttackerHasNoPartRects()
    {
        var request = Request();
        var attacker = GeometryWithRect(0) with
        {
            Rects = new Dictionary<string, UnitPartMaskCell>()
        };
        var target = GeometryWithRect(0);

        var visual = WeaponAttackVisualFactory.Create(request, attacker, target, 0, false);

        visual.ShouldNotBeNull();
        visual.Origin.ShouldBe(WeaponAttackGeometry.ResolveHexCenter(attacker.Hex));
    }

    [Fact]
    public void Factory_UsesTheTargetPartOnAHit()
    {
        var visual = WeaponAttackVisualFactory.Create(
            Request(isHit: true), GeometryWithRect(0), GeometryWithRect(0, 2), 0, false);

        visual.ShouldNotBeNull();
        var target = GeometryWithRect(0, 2);
        visual.Impact.ShouldBe(WeaponAttackGeometry.ResolvePartCenter(target, PartLocation.CenterTorso));
        visual.PhaseHoldDuration.ShouldBe(visual.Duration);
    }

    [Fact]
    public void Factory_UsesTheHexEdgeOnAMiss_AndNeverBlocksReducedMotion()
    {
        var visual = WeaponAttackVisualFactory.Create(
            Request(isHit: false), GeometryWithRect(0), GeometryWithRect(0, 2), 90, true);

        visual.ShouldNotBeNull();
        visual.Impact.ShouldBe(WeaponAttackGeometry.ResolveHexEdgePoint(new HexCoordinates(2, 2), 90));
        visual.IsReducedMotion.ShouldBeTrue();
        visual.PhaseHoldDuration.ShouldBe(TimeSpan.Zero);
    }

    private static UnitAttackGeometry GeometryWithRect(double facingDegrees, int column = 0) =>
        new(
            new HexCoordinates(column, column),
            (int)HexCoordinatesPixelExtensions.HexWidth,
            86,
            new Dictionary<string, UnitPartMaskCell>
            {
                [nameof(PartLocation.CenterTorso)] = CenterRect
            },
            facingDegrees);

    private static WeaponAttackVisualRequest Request(bool isHit = true) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.MediumLaser,
            PartLocation.CenterTorso,
            PartLocation.CenterTorso,
            isHit,
            "#FFFFFF",
            1,
            new WeaponAttackVisualStyle(
                WeaponAttackVisualKind.Laser,
                "WeaponAttackLaserMediumBrush",
                3,
                TimeSpan.FromMilliseconds(220),
                TimeSpan.FromMilliseconds(100)));
}

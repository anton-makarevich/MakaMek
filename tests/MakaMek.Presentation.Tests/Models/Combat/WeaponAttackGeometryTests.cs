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
    public void ResolvePartCenter_RotatesAnOffCentrePartAroundTheHexCentre()
    {
        var geometry = GeometryWithRect(0, cellWidth: 84);

        var unrotated = WeaponAttackGeometry.ResolvePartCenter(geometry, PartLocation.CenterTorso);

        // A narrower cell is inset by 8px, so the part centre sits 8px right of the hex centre.
        const double partX = 58;
        var partY = 40 + (HexCoordinatesPixelExtensions.HexHeight - 86) / 2;
        unrotated.X.ShouldBe(partX, 0.001);
        unrotated.Y.ShouldBe(partY, 0.001);

        var rotated = WeaponAttackGeometry.ResolvePartCenter(
            geometry with { FacingDegrees = 90 }, PartLocation.CenterTorso);

        // A clockwise quarter turn moves the (8, partY - centreY) offset onto
        // (partY - centreY, 8), so both coordinates change.
        rotated.X.ShouldBe(53, 0.001);
        rotated.Y.ShouldBe(HexCoordinatesPixelExtensions.HexHeight / 2 + 8, 0.001);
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
    public void ResolveHexEdgePoint_FallsBackToTheHexCentre_WhenNoEdgeCanBeIntersected()
    {
        // A non-finite direction has no ray to intersect, so the guard must return a finite point.
        var point = WeaponAttackGeometry.ResolveHexEdgePoint(new HexCoordinates(0, 0), double.NaN);

        point.ShouldBe(WeaponAttackGeometry.ResolveHexCenter(new HexCoordinates(0, 0)));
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
    public void Factory_UsesTheDistanceDerivedMissileDuration()
    {
        var style = MakaMekComponent.LRM20.Resolve();
        style.ShouldNotBeNull();
        var request = new WeaponAttackVisualRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.LRM20,
            PartLocation.CenterTorso,
            PartLocation.CenterTorso,
            true,
            "#FFFFFF",
            20,
            style,
            ClusterSize: 5,
            ClusterCount: 4);

        var near = WeaponAttackVisualFactory.Create(
            request, GeometryWithRect(0), GeometryWithRect(0, column: 1), 0, false);
        var far = WeaponAttackVisualFactory.Create(
            request, GeometryWithRect(0), GeometryWithRect(0, column: 20), 0, false);

        near.ShouldNotBeNull();
        far.ShouldNotBeNull();
        near.Duration.ShouldBeLessThan(far.Duration,
            "a missile salvo takes longer over a longer shot");
        far.PhaseHoldDuration.ShouldBeLessThan(far.Duration,
            "the smoke fade must keep running after the phase gate is released");
    }

    [Fact]
    public void Factory_UsesTheDistanceDerivedBallisticDuration()
    {
        var style = MakaMekComponent.AC20.Resolve();
        style.ShouldNotBeNull();
        var request = new WeaponAttackVisualRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.AC20,
            PartLocation.CenterTorso,
            PartLocation.CenterTorso,
            true,
            "#FFFFFF",
            1,
            style);

        var near = WeaponAttackVisualFactory.Create(
            request, GeometryWithRect(0), GeometryWithRect(0, column: 3), 0, false);
        var far = WeaponAttackVisualFactory.Create(
            request, GeometryWithRect(0), GeometryWithRect(0, column: 5), 0, false);

        near.ShouldNotBeNull();
        far.ShouldNotBeNull();
        near.Duration.ShouldBeLessThan(far.Duration,
            "a ballistic round flies at a constant speed, so a longer shot takes longer");
        near.PhaseHoldDuration.ShouldBe(near.Duration,
            "the gate waits for the whole round and its impact");
        far.PhaseHoldDuration.ShouldBe(far.Duration);
        far.Duration.ShouldBeLessThanOrEqualTo(style.Duration);
    }

    [Fact]
    public void Factory_UsesTheDistanceDerivedPpcDuration()
    {
        var style = MakaMekComponent.PPC.Resolve();
        style.ShouldNotBeNull();
        var request = new WeaponAttackVisualRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.PPC,
            PartLocation.CenterTorso,
            PartLocation.CenterTorso,
            true,
            "#FFFFFF",
            1,
            style);

        var near = WeaponAttackVisualFactory.Create(
            request, GeometryWithRect(0), GeometryWithRect(0, column: 1), 0, false);
        var far = WeaponAttackVisualFactory.Create(
            request, GeometryWithRect(0), GeometryWithRect(0, column: 20), 0, false);

        near.ShouldNotBeNull();
        far.ShouldNotBeNull();
        near.Duration.ShouldBeLessThan(far.Duration,
            "the bolt flies at a constant speed, so a longer shot takes longer");
        near.Duration.ShouldBeLessThan(style.Duration,
            "a short shot releases the phase before the style cap");
        near.PhaseHoldDuration.ShouldBe(near.Duration,
            "the gate waits for the whole bolt, unlike a missile salvo's smoke tail");
        far.PhaseHoldDuration.ShouldBe(far.Duration);
        far.Duration.ShouldBeLessThanOrEqualTo(style.Duration);
    }

    [Fact]
    public void Factory_MapsEveryRequestFieldOntoTheVisual()
    {
        var style = MakaMekComponent.LRM10.Resolve();
        style.ShouldNotBeNull();
        var request = new WeaponAttackVisualRequest(
            Guid.NewGuid(),
            Guid.NewGuid(),
            MakaMekComponent.LRM10,
            PartLocation.CenterTorso,
            PartLocation.CenterTorso,
            true,
            "#123456",
            6,
            style,
            ClusterSize: 5,
            ClusterCount: 2);
        var geometry = GeometryWithRect(0);

        var visual = WeaponAttackVisualFactory.Create(request, geometry, geometry, 0, false);

        visual.ShouldNotBeNull();
        var profile = visual.ResolveMissileProfile();
        profile.ShouldNotBeNull();
        visual.AttackerId.ShouldBe(request.AttackerId);
        visual.TargetId.ShouldBe(request.TargetId);
        visual.WeaponComponent.ShouldBe(request.WeaponComponent);
        visual.Kind.ShouldBe(style.Kind);
        visual.AttackerTint.ShouldBe(request.AttackerTint);
        visual.Origin.ShouldBe(WeaponAttackGeometry.ResolvePartCenter(geometry, PartLocation.CenterTorso));
        visual.Impact.ShouldBe(WeaponAttackGeometry.ResolvePartCenter(geometry, PartLocation.CenterTorso));
        visual.IsHit.ShouldBeTrue();
        visual.SalvoCount.ShouldBe(request.SalvoCount);
        visual.ColorResourceKey.ShouldBe(style.ColorResourceKey);
        visual.Thickness.ShouldBe(style.Thickness);
        visual.Duration.ShouldBe(profile.TotalDuration);
        visual.PhaseHoldDuration.ShouldBe(profile.PhaseHoldDuration);
        visual.IsReducedMotion.ShouldBeFalse();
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

    private static UnitAttackGeometry GeometryWithRect(
        double facingDegrees,
        int column = 0,
        int cellWidth = (int)HexCoordinatesPixelExtensions.HexWidth) =>
        new(
            new HexCoordinates(column, column),
            cellWidth,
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

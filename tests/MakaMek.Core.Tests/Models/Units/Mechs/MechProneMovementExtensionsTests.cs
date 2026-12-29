using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Units.Mechs;

public class MechProneMovementExtensionsTests
{
    [Fact]
    public void GetProneRotationPaths_ForAnUndeployedMech_ReturnsNoPaths()
    {
        var mech = CreateMech();

        var paths = mech.GetProneRotationPaths(3);

        paths.ShouldBeEmpty();
    }

    [Fact]
    public void GetProneRotationPaths_ForADeployedMech_ReturnsBothDirectionsWithCosts()
    {
        var mech = CreateMech();
        mech.Deploy(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top), null);

        var paths = mech.GetProneRotationPaths(2);

        paths[HexDirection.TopRight].TotalCost.ShouldBe(1);
        paths[HexDirection.TopLeft].TotalCost.ShouldBe(1);
        paths[HexDirection.BottomRight].TotalCost.ShouldBe(2);
        paths[HexDirection.BottomLeft].TotalCost.ShouldBe(2);
        paths.ContainsKey(HexDirection.Bottom).ShouldBeFalse("the opposite facing needs 3 steps");
    }

    [Fact]
    public void IsMovementPathLegalWhileProne_ForInHexRotation_ReturnsTrue()
    {
        var mech = CreateMech();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();

        var legal = mech.IsMovementPathLegalWhileProne(
            MovementType.Walk,
            [new PathSegment(position, position with { Facing = HexDirection.TopRight }, []).ToData()]);

        legal.ShouldBeTrue();
    }

    [Fact]
    public void IsMovementPathLegalWhileProne_ForTranslation_ReturnsFalse()
    {
        var mech = CreateMech();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();

        var legal = mech.IsMovementPathLegalWhileProne(
            MovementType.Walk,
            [new PathSegment(position, position with { Coordinates = new HexCoordinates(1, 2) }, []).ToData()]);

        legal.ShouldBeFalse();
    }

    [Fact]
    public void IsMovementPathLegalWhileProne_ForJump_ReturnsFalse()
    {
        var mech = CreateMech();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();

        var legal = mech.IsMovementPathLegalWhileProne(
            MovementType.Jump,
            [new PathSegment(position, position with { Facing = HexDirection.TopRight }, []).ToData()]);

        legal.ShouldBeFalse();
    }

    [Fact]
    public void IsMovementPathLegalWhileProne_ForPathInAnotherHex_ReturnsFalse()
    {
        var mech = CreateMech();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        var otherHex = new HexPosition(new HexCoordinates(2, 1), HexDirection.Top);
        mech.Deploy(position, null);
        mech.SetProne();

        var legal = mech.IsMovementPathLegalWhileProne(
            MovementType.Walk,
            [new PathSegment(otherHex, otherHex with { Facing = HexDirection.TopRight }, []).ToData()]);

        legal.ShouldBeFalse();
    }

    [Theory]
    [InlineData(MovementType.Walk)]
    [InlineData(MovementType.Run)]
    [InlineData(MovementType.Jump)]
    public void IsMovementPathLegalWhileProne_ForNonProneMech_ReturnsTrue(MovementType movementType)
    {
        var mech = CreateMech();
        var position = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        mech.Deploy(position, null);

        var legal = mech.IsMovementPathLegalWhileProne(
            movementType,
            [new PathSegment(position, position with { Coordinates = new HexCoordinates(1, 2) }, []).ToData()]);

        legal.ShouldBeTrue();
    }

    private static Mech CreateMech()
    {
        var rulesProvider = new TotalWarfareRulesProvider();
        return new MechFactory(
                rulesProvider,
                new ClassicBattletechComponentProvider(),
                Substitute.For<ILocalizationService>())
            .Create(MechFactoryTests.CreateDummyMechData());
    }
}

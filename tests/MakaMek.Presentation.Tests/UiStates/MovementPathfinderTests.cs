using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.UiStates;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.UiStates;

public class MovementPathfinderTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void RemainingMovementPoints_WithoutUnitOrPath_ReturnsZero(bool nullUnit, bool nullPath)
    {
        // Arrange
        var unit = nullUnit ? null : Substitute.For<IUnit>();
        var path = nullPath
            ? null
            : MovementPath.CreateSingleSegmentPath(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top));

        // Act
        var remaining = MovementPathfinder.RemainingMovementPoints(unit, path);

        // Assert
        remaining.ShouldBe(0);
    }

    [Fact]
    public void PathsToHex_WithoutBattleMap_ReturnsNoPaths()
    {
        // Arrange
        var game = Substitute.For<IClientGame>();
        game.BattleMap.Returns((IBattleMap?)null);

        // Act
        var paths = MovementPathfinder.PathsToHex(
            game,
            Substitute.For<IUnit>(),
            MovementPath.CreateSingleSegmentPath(new HexPosition(new HexCoordinates(1, 1), HexDirection.Top)),
            default,
            5,
            new MovementBoard(new HashSet<HexCoordinates>(), new HashSet<HexCoordinates>()),
            new HexCoordinates(2, 2),
            null);

        // Assert
        paths.ShouldBeEmpty();
    }

    [Fact]
    public void ProneRotationPaths_ForAnUndeployedMech_ReturnsNoPaths()
    {
        // Arrange
        var mech = CreateMech();

        // Act
        var paths = MovementPathfinder.ProneRotationPaths(mech, 3);

        // Assert
        paths.ShouldBeEmpty();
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

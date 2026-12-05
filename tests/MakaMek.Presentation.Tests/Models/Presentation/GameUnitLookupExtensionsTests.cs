using NSubstitute;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Presentation.Models.Presentation;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.Models.Presentation;

public class GameUnitLookupExtensionsTests
{
    private readonly IClientGame _game = Substitute.For<IClientGame>();

    [Fact]
    public void FindUnit_ReturnsTheUnitOwnedByAnyPlayer()
    {
        var firstUnit = UnitWithId(Guid.NewGuid());
        var secondUnit = UnitWithId(Guid.NewGuid());
        GameWithUnits(firstUnit, secondUnit);

        _game.FindUnit(secondUnit.Id).ShouldBe(secondUnit);
    }

    [Fact]
    public void FindUnit_ReturnsNull_WhenNoPlayerOwnsTheId()
    {
        GameWithUnits(UnitWithId(Guid.NewGuid()));

        _game.FindUnit(Guid.NewGuid()).ShouldBeNull();
    }

    [Fact]
    public void GetAllUnits_ReturnsEveryPlayersUnits()
    {
        var firstUnit = UnitWithId(Guid.NewGuid());
        var secondUnit = UnitWithId(Guid.NewGuid());
        GameWithUnits(firstUnit, secondUnit);

        _game.GetAllUnits().ShouldBe([firstUnit, secondUnit]);
    }

    private void GameWithUnits(params IUnit[] units)
    {
        var players = units
            .Select(unit =>
            {
                var player = Substitute.For<IPlayer>();
                player.Units.Returns([unit]);
                return player;
            })
            .ToList();
        _game.Players.Returns(players);
    }

    private static IUnit UnitWithId(Guid id)
    {
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(id);
        return unit;
    }
}

using NSubstitute;
using Sanet.MakaMek.Bots.Models.Movement;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Map.Models.MovementCosts;
using Sanet.MakaMek.Map.Models.Terrains;
using Shouldly;

namespace Sanet.MakaMek.Bots.Tests.Models.Movement;

public class MovementCommandSenderTests
{
    [Fact]
    public async Task Move_ShouldSendACompletedMoveCommand()
    {
        var game = Substitute.For<IClientGame>();
        var player = Substitute.For<IPlayer>();
        var unit = Substitute.For<IUnit>();
        var unitId = Guid.NewGuid();
        unit.Id.Returns(unitId);
        player.Id.Returns(Guid.NewGuid());
        var path = new MovementPath(
            [
                new PathSegment(
                    new HexPosition(1, 1, HexDirection.Top),
                    new HexPosition(1, 2, HexDirection.Bottom),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
            ],
            MovementType.Walk);
        MoveUnitCommand? sent = null;
        game.MoveUnit(Arg.Do<MoveUnitCommand>(command => sent = command))
            .Returns(true);
        var sut = new MovementCommandSender(game);

        await sut.Move(player, unit, path);

        sent.ShouldNotBeNull();
        sent.Value.UnitId.ShouldBe(unitId);
        sent.Value.IsCompleted.ShouldBeTrue();
    }
}

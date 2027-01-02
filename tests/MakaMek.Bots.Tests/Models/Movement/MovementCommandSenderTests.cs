using NSubstitute;
using Sanet.MakaMek.Bots.Models.Movement;
using Sanet.MakaMek.Bots.Tests.Models.DecisionEngines;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Components;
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

    [Fact]
    public async Task Move_WhenMoveIsRejected_ShouldFallBackToStandingStillAtCurrentPosition()
    {
        var game = Substitute.For<IClientGame>();
        var player = Substitute.For<IPlayer>();
        var unit = Substitute.For<IUnit>();
        unit.Id.Returns(Guid.NewGuid());
        player.Id.Returns(Guid.NewGuid());
        var origin = new HexPosition(new HexCoordinates(1, 1), HexDirection.Top);
        unit.Position.Returns(origin);
        var path = new MovementPath(
            [
                new PathSegment(
                    origin,
                    new HexPosition(1, 2, HexDirection.Bottom),
                    [new TerrainMovementCost { TerrainId = MakaMekTerrains.Clear, Value = 1 }])
            ],
            MovementType.Walk);
        game.MoveUnit(Arg.Is<MoveUnitCommand>(command => command.MovementType == MovementType.Walk))
            .Returns(false);
        game.MoveUnit(Arg.Is<MoveUnitCommand>(command => command.MovementType == MovementType.StandingStill))
            .Returns(true);
        var sut = new MovementCommandSender(game);

        await sut.Move(player, unit, path);

        var commands = game.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IClientGame.MoveUnit))
            .Select(call => (MoveUnitCommand)call.GetArguments()[0]!)
            .ToList();
        commands.Count.ShouldBe(2);
        var fallback = commands[1];
        fallback.MovementType.ShouldBe(MovementType.StandingStill);
        fallback.IsCompleted.ShouldBeTrue();
        fallback.MovementPath.Count.ShouldBe(1);
        fallback.MovementPath[0].From.Coordinates.ShouldBe(origin.Coordinates.ToData());
        fallback.MovementPath[0].To.Coordinates.ShouldBe(origin.Coordinates.ToData());
    }

    [Fact]
    public async Task TryStandUp_ShouldReturnWhetherTheCommandWasAccepted()
    {
        var game = Substitute.For<IClientGame>();
        var player = Substitute.For<IPlayer>();
        var mech = MovementEngineTests.CreateTestMech();
        mech.SetProne();
        player.Id.Returns(Guid.NewGuid());
        game.TryStandupUnit(Arg.Any<TryStandupCommand>()).Returns(false);
        var sut = new MovementCommandSender(game);

        (await sut.TryStandUp(player, mech)).ShouldBeFalse();

        game.TryStandupUnit(Arg.Any<TryStandupCommand>()).Returns(true);

        (await sut.TryStandUp(player, mech)).ShouldBeTrue();
    }

    [Fact]
    public async Task TryActivateMasc_ShouldSendCommand_WhenAvailable()
    {
        var game = Substitute.For<IClientGame>();
        var player = Substitute.For<IPlayer>();
        game.Id.Returns(Guid.NewGuid());
        player.Id.Returns(Guid.NewGuid());
        var mech = MovementEngineTests.CreateTestMech();
        mech.Parts[PartLocation.LeftTorso].TryAddComponent(new Masc(), [0]).ShouldBeTrue();
        MascActivationCommand? sent = null;
        game.ActivateMasc(Arg.Do<MascActivationCommand>(command => sent = command))
            .Returns(true);
        var sut = new MovementCommandSender(game);

        var accepted = await sut.TryActivateMasc(player, mech);

        accepted.ShouldBeTrue();
        sent.ShouldNotBeNull();
        sent.Value.PlayerId.ShouldBe(player.Id);
        sent.Value.UnitId.ShouldBe(mech.Id);
        sent.Value.GameOriginId.ShouldBe(game.Id);
    }
}

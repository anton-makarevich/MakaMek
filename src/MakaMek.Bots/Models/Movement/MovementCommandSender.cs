using Sanet.MakaMek.Bots.Exceptions;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Bots.Models.Movement;

/// <summary>
/// Sends movement commands through the game client.
/// </summary>
public sealed class MovementCommandSender(IClientGame game, Random? random = null) : IMovementCommandSender
{
    private readonly Random _random = random ?? new Random();

    public async Task<bool> TryStandUp(IPlayer player, IUnit unit)
    {
        if (unit is not Mech { IsProne: true } mech || !mech.CanStandup())
            return false;

        // Select a random facing direction
        var newFacing = HexDirectionExtensions.AllDirections[
            _random.Next(HexDirectionExtensions.AllDirections.Length)];

        var command = new TryStandupCommand
        {
            GameOriginId = game.Id,
            PlayerId = player.Id,
            UnitId = mech.Id,
            NewFacing = newFacing,
            MovementTypeAfterStandup = MovementType.Walk
        };

        return await game.TryStandupUnit(command);
    }

    public async Task<bool> TryActivateMasc(IPlayer player, IUnit unit)
    {
        if (unit is not Mech mech || !mech.CanActivateMasc) return false;

        var command = new MascActivationCommand
        {
            GameOriginId = game.Id,
            PlayerId = player.Id,
            UnitId = mech.Id
        };

        return await game.ActivateMasc(command);
    }

    public async Task Move(IPlayer player, IUnit unit, MovementPath path)
    {
        var command = new MoveUnitCommand
        {
            GameOriginId = game.Id,
            PlayerId = player.Id,
            UnitId = unit.Id,
            MovementType = path.MovementType,
            MovementPath = path.ToData(),
            IsCompleted = true
        };

        if (await game.MoveUnit(command))
            return;

        // A rejected move leaves the unit's movement unfinished, so fall back to standing still
        if (path.MovementType != MovementType.StandingStill && unit.Position != null)
            await Move(player, unit, MovementPath.CreateSingleSegmentPath(unit.Position));
    }

    public async Task SkipTurn(IPlayer player, IUnit? unit)
    {
        // Find any unit that hasn't moved yet (fallback)
        var unmovedUnit = unit ?? player.AliveUnits.FirstOrDefault(u => u.IsStillToActIn(PhaseNames.Movement));
        var position = unmovedUnit?.Position;
        if (unmovedUnit == null || position == null)
        {
            throw new BotDecisionException(
                $"No unmoved units available for player {player.Name}",
                "MovementEngine",
                player.Id);
        }

        // Send a StandingStill movement command
        await Move(player, unmovedUnit, MovementPath.CreateSingleSegmentPath(position));
    }
}

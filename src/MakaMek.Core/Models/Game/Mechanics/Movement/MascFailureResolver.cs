using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement.Actions;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Models.Units.Mechs;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;

/// <summary>
/// Resolves a failed MASC activation: one forced critical hit in each intact leg, the immediate
/// piloting skill rolls and falls those hits call for, and movement completion when the unit can
/// no longer move.
/// </summary>
internal sealed class MascFailureResolver(ServerGame game)
{
    public bool Resolve(Mech mech, Guid playerId)
    {
        var legLocations = mech.Parts.Values
            .Where(part => part.Location.IsLeg() && !part.IsDestroyed)
            .Select(part => part.Location)
            .ToList();

        var criticalHitsCommand = game.CriticalHitsCalculator
            .CalculateForcedCriticalHits(mech, legLocations);
        // Consciousness rolls must resolve before any fall PSR caused by the same critical hits.
        game.ResolveCriticalHitsAndPilotConsequences(
            mech,
            criticalHitsCommand,
            game.CommandPublisher.PublishCommand);

        var hitComponents = criticalHitsCommand?.CriticalHits
            .SelectMany(hit => hit.HitComponents ?? [])
            .ToList() ?? [];
        var destroyedParts = criticalHitsCommand?.DestroyedParts?.ToList() ?? [];
        var hasFallen = ApplyFallConsequences(mech, hitComponents, destroyedParts);
        var anyLegDestroyed = legLocations.Any(location => mech.Parts[location].IsDestroyed);

        if (!hasFallen && !anyLegDestroyed && !mech.IsOutOfCommission && !mech.IsImmobile) return false;

        CompleteUnitMovement(mech, playerId);
        return true;
    }

    private bool ApplyFallConsequences(
        Mech mech,
        List<ComponentHitData> hitComponents,
        List<PartLocation> destroyedParts)
    {
        var fallCommands = game.FallProcessor
            .ProcessPotentialFall(mech, game, hitComponents, destroyedParts)
            .ToList();

        foreach (var fallCommand in fallCommands)
        {
            if (fallCommand.DamageData != null)
            {
                foreach (var command in new ApplyFallAction(mech, fallCommand).Process(game))
                    game.CommandPublisher.PublishCommand(command);
                return true;
            }

            game.OnMechFalling(fallCommand);
            game.CommandPublisher.PublishCommand(fallCommand);
        }

        return false;
    }

    private void CompleteUnitMovement(Mech mech, Guid playerId)
    {
        if (mech.Position is not { } position) return;

        var completion = new MoveUnitCommand
        {
            GameOriginId = game.Id,
            Timestamp = DateTime.UtcNow,
            PlayerId = playerId,
            UnitId = mech.Id,
            MovementType = MovementType.StandingStill,
            MovementPath = MovementPath.CreateSingleSegmentPath(position).ToData(),
            IsCompleted = true
        };
        foreach (var command in new MoveUnitAction(completion, publish: true).Process(game))
            game.CommandPublisher.PublishCommand(command);
    }
}

using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.Movement.Actions;

public class ApplyFallAction(Mech mech, MechFallCommand command) : IGameAction
{
    public IReadOnlyList<IGameCommand> Process(ServerGame game)
    {
        var commands = new List<IGameCommand>();

        // game.OnMechFalling calls mech.ApplyFall which internally appends the Fall event to MovementTaken
        game.OnMechFalling(command);
        commands.Add(command);

        var allDamagedLocations = command.DamageData?.HitLocations.HitLocations
            .SelectMany(h => h.Damage)
            .ToList() ?? [];

        // Check for hull breach if the mech took damage while submerged
        if (allDamagedLocations.Count != 0)
        {
            var hullBreachCommand = game.HullBreachCalculator
                .CalculateAndApplyHullBreach(mech, allDamagedLocations);
            if (hullBreachCommand != null)
            {
                hullBreachCommand.GameOriginId = game.Id;
                commands.Add(hullBreachCommand);
            }
        }

        var locationsWithDamagedStructure = allDamagedLocations
            .Where(d => d.StructureDamage > 0)
            .ToList();
        var critCommand = locationsWithDamagedStructure.Count != 0
            ? game.CriticalHitsCalculator.CalculateCriticalHits(mech, locationsWithDamagedStructure)
            : null;

        game.ResolveCriticalHitsAndPilotConsequences(mech, critCommand, commands.Add);

        return commands;
    }
}

using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Phases;

/// <summary>
/// Shared consciousness-roll processing, usable by phases and by extracted resolution
/// collaborators that are not derived from <see cref="GamePhase"/>.
/// </summary>
internal static class ConsciousnessRolls
{
    extension(ServerGame game)
    {
        /// <summary>
        /// Creates, applies and returns the consciousness roll commands for a unit's pilot.
        /// Callers publish or collect the returned commands in the order they were produced.
        /// </summary>
        /// <param name="unit">The unit whose pilot needs consciousness rolls</param>
        public IReadOnlyList<PilotConsciousnessRollCommand> ApplyConsciousnessRolls(IUnit unit)
        {
            if (unit.Pilot == null) return [];

            var commands = new List<PilotConsciousnessRollCommand>();
            foreach (var command in game.ConsciousnessCalculator.MakeConsciousnessRolls(unit.Pilot))
            {
                var broadcastCommand = command;
                broadcastCommand.GameOriginId = game.Id;
                game.OnPilotConsciousnessRoll(broadcastCommand);
                commands.Add(broadcastCommand);
            }

            return commands;
        }

        /// <summary>
        /// Processes consciousness rolls for a unit's pilot
        /// </summary>
        /// <param name="unit">The unit whose pilot needs consciousness rolls</param>
        public void ProcessConsciousnessRolls(IUnit unit)
        {
            foreach (var command in game.ApplyConsciousnessRolls(unit))
            {
                game.CommandPublisher.PublishCommand(command);
            }
        }
    }
}

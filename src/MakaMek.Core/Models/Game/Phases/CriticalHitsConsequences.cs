using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Phases;

/// <summary>
/// Applies resolved critical hits and immediately resolves every queued pilot consequence,
/// including ammo explosion consciousness rolls, regardless of what caused the critical hits.
/// </summary>
internal static class CriticalHitsConsequences
{
    extension(ServerGame game)
    {
        public void ResolveCriticalHitsAndPilotConsequences(
            IUnit unit,
            CriticalHitsResolutionCommand? criticalHitsCommand,
            Action<IGameCommand> emit)
        {
            if (criticalHitsCommand != null)
            {
                game.ApplyCriticalHitsResolution(criticalHitsCommand);
                emit(criticalHitsCommand);
            }

            game.ResolvePilotConsequences(unit, emit);
        }

        public void ResolveAmmoExplosionAndPilotConsequences(
            AmmoExplosionCommand explosionCommand,
            Action<IGameCommand> emit)
        {
            var broadcastCommand = explosionCommand;
            broadcastCommand.GameOriginId = game.Id;
            var unit = game.OnAmmoExplosion(broadcastCommand);
            emit(broadcastCommand);
            game.ResolvePilotConsequences(unit, emit);
        }

        public void ResolvePilotConsequences(IUnit? unit, Action<IGameCommand> emit)
        {
            if (unit == null) return;

            foreach (var consciousnessCommand in game.ApplyConsciousnessRolls(unit))
            {
                emit(consciousnessCommand);
            }
        }
    }
}

using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Presentation.UiStates;

internal static class MovementMascExtensions
{
    extension(IMovementHost host)
    {
        public void ActivateMasc()
        {
            if (!host.CanPlayerAct) return;

            var game = host.Game;
            var activePlayer = game?.PhaseStepState?.ActivePlayer;
            if (game == null || activePlayer == null) return;
            if (host.SelectedUnit is not Mech mech || !mech.CanActivateMasc) return;

            var command = new MascActivationCommand
            {
                GameOriginId = game.Id,
                PlayerId = activePlayer.Id,
                UnitId = mech.Id
            };
            game.ActivateMasc(command);
        }
    }
}

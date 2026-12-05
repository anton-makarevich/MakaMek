using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Presentation.Models.Movement;

namespace Sanet.MakaMek.Presentation.Models.Presentation;

/// <summary>
/// Presentation-level classification of game commands: which ones drive a playback animation and
/// which ones interrupt a running playback because the board placement changed.
/// </summary>
public static class GameCommandPresentationExtensions
{
    extension(IGameCommand command)
    {
        /// <summary>
        /// True for commands that start or interrupt a playback. The phase animation gate must let
        /// them through even while it holds back the commands that advance the game state.
        /// </summary>
        public bool IsPlaybackCommand() =>
            command is MoveUnitCommand
                or DisplaceUnitCommand
                or DfaLandingCommand
                or MechSkidCommand
                or MechFallCommand
                or MechStandUpCommand;

        /// <summary>
        /// Maps a placement-changing command to the interruption a unit control uses to cancel its
        /// playback. A fall command only interrupts when the mech actually fell: the command is also
        /// published when the piloting skill roll succeeds and the mech stays upright.
        /// </summary>
        public bool TryGetPlaybackInterruption(out UnitPlaybackInterruption interruption)
        {
            switch (command)
            {
                case DisplaceUnitCommand displacement:
                    interruption = new UnitPlaybackInterruption(displacement.UnitId);
                    return true;
                case DfaLandingCommand landing:
                    interruption = new UnitPlaybackInterruption(landing.UnitId);
                    return true;
                case MechSkidCommand skid:
                    interruption = new UnitPlaybackInterruption(skid.UnitId);
                    return true;
                case MechFallCommand { DamageData: not null } fall:
                    interruption = new UnitPlaybackInterruption(fall.UnitId);
                    return true;
                case MechStandUpCommand standUp:
                    interruption = new UnitPlaybackInterruption(standUp.UnitId);
                    return true;
                default:
                    interruption = default;
                    return false;
            }
        }
    }
}

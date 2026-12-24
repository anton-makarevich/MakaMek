using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.Services;

namespace Sanet.MakaMek.Presentation.ViewModels.Setup;

/// <summary>
/// Dispatcher, dialog and hosting-configuration operations kept out of <see cref="GameSetupSession"/>
/// so its coupling stays focused on the lobby state.
/// </summary>
public static class GameSetupSessionExtensions
{
    extension(GameSetupSession session)
    {
        /// <summary>
        /// Creates a pilot for a unit added to a local player without an explicit pilot assignment.
        /// </summary>
        public PilotData CreateDefaultPilot() => session.PilotProvider.CreatePilot();

        /// <summary>
        /// Runs a server command on the UI thread through the injected dispatcher.
        /// </summary>
        public void Dispatch(IGameCommand command, Func<IGameCommand, Task> handler) =>
            session.Dispatcher.RunOnUIThread(async () => await handler(command));

        /// <summary>
        /// Refreshes the random-add bindings on the UI thread after a catalogue load.
        /// </summary>
        public void RefreshPlayersRandomAddStateOnUiThread()
        {
            session.Dispatcher.RunOnUIThread(session.RefreshPlayersRandomAddState);
        }

        /// <summary>
        /// Creates the local <see cref="ClientGame"/> via the session's game factory and initializes
        /// its bots. Any previously created local game is disposed first so the setup is safe to repeat.
        /// </summary>
        public ClientGame CreateAndInitializeLocalGame(
            ICommandPublisher publisher,
            Guid? serverGameId = null)
        {
            if (session.LocalGame != null)
            {
                session.LocalGame.Dispose();
                session.LocalGame = null;
            }

            session.LocalGame = session.GameFactory.CreateClientGame(publisher, serverGameId);
            session.LocalGame.InitializeBots(session.BotManager);
            return session.LocalGame;
        }

        /// <summary>
        /// Shows the available-units dialog and adds the picked unit to the player.
        /// </summary>
        public async Task ShowAvailableUnitsTableAsync(
            INavigationService navigationService,
            PlayerViewModel playerVm)
        {
            var selectedUnit = await session.Dialogs.ShowAvailableUnitsAsync(
                navigationService,
                [.. session.AvailableUnits],
                playerVm.CanAddUnit,
                playerVm.RemainingBattleValue);
            if (selectedUnit.HasValue)
            {
                await playerVm.AddUnit(selectedUnit.Value);
            }
        }

        /// <summary>
        /// Shows the unit info/pilot-edit dialog.
        /// </summary>
        public Task<PilotEditResult?> ShowUnitInfoAsync(
            INavigationService navigationService,
            UnitData unitData,
            PilotData? pilotData,
            bool canEdit) =>
            session.Dialogs.ShowUnitInfoAsync(navigationService, unitData, pilotData, canEdit);

        /// <summary>
        /// Shows the tint picker and applies the chosen color to the player and their units.
        /// </summary>
        public async Task ShowColorPickerAsync(INavigationService navigationService, PlayerViewModel playerVm)
        {
            var tint = await session.Dialogs.ShowColorPickerAsync(
                navigationService,
                playerVm.Tint,
                playerVm.CanEditTint);
            if (tint == null || !playerVm.CanEditTint) return;

            playerVm.UpdateTint(tint);
        }
    }
}

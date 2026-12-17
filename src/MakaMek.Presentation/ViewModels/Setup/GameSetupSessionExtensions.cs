using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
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
        /// Runs a server command on the UI thread through the injected dispatcher.
        /// </summary>
        public void Dispatch(IGameCommand command, Func<IGameCommand, Task> handler) =>
            session.Dispatcher.RunOnUIThread(async () => await handler(command));

        /// <summary>
        /// Shows the available-units dialog and adds the picked unit to the player.
        /// </summary>
        public async Task ShowAvailableUnitsTableAsync(
            INavigationService navigationService,
            PlayerViewModel playerVm)
        {
            if (!session.IsServerConfigSynchronized) return;

            var selectedUnit = await session.Dialogs.ShowAvailableUnitsAsync(
                navigationService,
                [.. session.AvailableUnits],
                playerVm.CanAddUnit,
                playerVm.RemainingBattleValue,
                () => playerVm.RemainingBattleValue,
                playerVm);
            if (selectedUnit is { } unit &&
                (playerVm.RemainingBattleValue is not { } remainingBattleValue ||
                 session.CalculateDesignBattleValue(unit) <= remainingBattleValue))
            {
                await playerVm.AddUnit(unit);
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

        public void SyncHostConfigToServer(IGameManager gameManager)
        {
            if (!session.IsHostSession || session.ServerConfig == GameServerConfig.Unlimited) return;
            gameManager.TryUpdateServerConfig(session.ServerConfig);
        }
    }
}

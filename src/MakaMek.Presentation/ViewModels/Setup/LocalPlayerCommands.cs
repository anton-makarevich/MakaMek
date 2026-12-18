using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Sanet.Localization;
using Sanet.MakaMek.Bots.Models;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;

namespace Sanet.MakaMek.Presentation.ViewModels.Setup;

/// <summary>
/// Publishes the local player's join and ready commands (registering its bot when it is one). Kept out
/// of the setup session so the session does not depend on the command payloads or the bot settings.
/// </summary>
public sealed class LocalPlayerCommands
{
    private readonly IBotManager _botManager;
    private readonly ILogger<LocalPlayerCommands> _logger;
    private readonly ILocalizationService? _localizationService;
    private readonly IDispatcherService? _dispatcherService;

    public LocalPlayerCommands(
        IBotManager botManager,
        ILogger<LocalPlayerCommands>? logger = null,
        ILocalizationService? localizationService = null,
        IDispatcherService? dispatcherService = null)
    {
        _botManager = botManager;
        _logger = logger ?? NullLogger<LocalPlayerCommands>.Instance;
        _localizationService = localizationService;
        _dispatcherService = dispatcherService;
    }

    public async Task PublishJoin(ClientGame game, PlayerViewModel playerVm)
    {
        // Project UnitViewModel wrappers back to UnitData for the join command
        var unitsData = playerVm.GetUnitsData();

        // Create pilot assignments for each unit
        var pilotAssignments = unitsData.Select(unit =>
        {
            var unitId = unit.Id ?? Guid.NewGuid();
            return new PilotAssignmentData
            {
                UnitId = unitId,
                PilotData = playerVm.GetPilotDataForUnit(unitId) ?? PilotData.CreateDefaultPilot("MechWarrior", "")
            };
        }).ToList();

        if (playerVm.Player.ControlType == PlayerControlType.Bot)
        {
            _botManager.AddBot(playerVm.Player, playerVm.GetBotSettings());
        }

        playerVm.JoinErrorMessage = null;
        bool joined;
        ErrorCode? joinError = null;
        try
        {
            joinError = await game.JoinGameWithUnitsWithError(playerVm.Player, unitsData, pilotAssignments);
            joined = joinError is null;
        }
        catch (Exception ex)
        {
            _logger.LogErrorPublishingJoin(ex);
            joined = false;
        }

        if (joined || playerVm.Player.Status != PlayerStatus.Joining) return;

        void ApplyFailure()
        {
            playerVm.Player.Status = PlayerStatus.NotJoined;
            playerVm.RefreshStatus();
            if (joinError is { } errorCode)
            {
                playerVm.JoinErrorMessage = _localizationService?.GetString($"Command_Error_{errorCode}")
                    ?? errorCode.ToString();
            }
        }

        if (_dispatcherService != null)
        {
            _dispatcherService.RunOnUIThread(ApplyFailure);
            return;
        }

        ApplyFailure();
    }
}

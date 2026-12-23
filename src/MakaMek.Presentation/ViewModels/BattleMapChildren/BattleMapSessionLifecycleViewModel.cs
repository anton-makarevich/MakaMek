using System.Windows.Input;
using AsyncAwaitBestPractices;
using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Presentation.Models.Logger;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.Services;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// Owns the end of a battle-map session: leaving the game, a lost transport, and navigating away
/// once the game is over. The parent view model stays the owner of the current game and of the
/// navigation stack; this type receives accessors for both and only sequences the flows.
/// </summary>
public class BattleMapSessionLifecycleViewModel : BaseViewModel
{
    private readonly ILocalizationService _localizationService;
    private readonly Func<IClientGame?> _gameAccessor;
    private readonly Action<IClientGame?> _setGame;
    private readonly Func<INavigationService> _navigationServiceAccessor;
    private readonly Action _notifyStateChanged;
    private readonly IGameManager? _gameManager;
    private readonly ILogger? _logger;
    private IGameConnector? _guestGameConnector;
    private bool _isHostingTornDown;
    private bool _leaveCommandsSent;

    public BattleMapSessionLifecycleViewModel(
        ILocalizationService localizationService,
        Func<IClientGame?> gameAccessor,
        Action<IClientGame?> setGame,
        Func<INavigationService> navigationServiceAccessor,
        Action notifyStateChanged,
        IGameManager? gameManager = null,
        ILogger? logger = null)
    {
        _localizationService = localizationService;
        _gameAccessor = gameAccessor;
        _setGame = setGame;
        _navigationServiceAccessor = navigationServiceAccessor;
        _notifyStateChanged = notifyStateChanged;
        _gameManager = gameManager;
        _logger = logger;
        LeaveGameCommand = new AsyncCommand(LeaveGame);
    }

    public ICommand LeaveGameCommand { get; }

    /// <summary>
    /// Attaches the connector that owns a joined client's online/LAN session so leaving or ending
    /// the game closes that connection and releases its background lifetime.
    /// </summary>
    internal void SetGuestGameConnector(IGameConnector? gameConnector) =>
        _guestGameConnector = gameConnector;

    /// <summary>
    /// Gets whether the replayable game has ended, whichever path ended it. The first end wins:
    /// a terminated connection and a late game-ended command must not show two dialogs.
    /// </summary>
    public bool IsGameOver
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Gets why the game ended, once it has.
    /// </summary>
    public GameEndReason GameEndReason
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Ends the session when the transport closes under a running game and informs the player with
    /// a single-button dialog.
    /// </summary>
    public void HandleTransportClosed()
    {
        if (_gameAccessor() == null || IsGameOver) return;
        IsGameOver = true;
        GameEndReason = GameEndReason.HostDisconnected;
        _notifyStateChanged();
        ShowOkThenGoToMainMenuAsync("Dialog_GameInterrupted_Title", "Dialog_GameInterrupted_Message")
            .SafeFireAndForget(ex => _gameAccessor()?.Logger.LogErrorShowingTransportClosedDialog(ex));
    }

    /// <summary>
    /// Applies a game-ended command: records the result and shows the interruption dialog unless
    /// the end is a victory (handled by the end-game screen) or the local player is the one who
    /// left (the leave flow already navigates).
    /// </summary>
    public async Task ProcessGameEnded(GameEndedCommand command)
    {
        // A terminated connection may already have ended the game (e.g. via the
        // transport-closed flow); do not show a second interruption dialog.
        if (IsGameOver) return;
        IsGameOver = true;
        GameEndReason = command.Reason;
        _notifyStateChanged();

        if (GameEndReason == GameEndReason.Victory)
        {
            // The victory flow is handled by the End phase / EndGameViewModel
            return;
        }

        // If the local client caused the leave, suppress the interruption dialog.
        // The LeaveGame() flow already performs navigation for this client.
        if (GameEndReason == GameEndReason.PlayersLeft
            && command.PlayerId.HasValue
            && _gameAccessor()?.LocalPlayers.Contains(command.PlayerId.Value) == true)
        {
            return;
        }

        // The game ended because of an interruption (e.g. the host disconnected).
        // Inform the player with a single-button dialog and return to the main menu.
        if (GameEndReason == GameEndReason.HostDisconnected)
        {
            await ShowOkThenGoToMainMenuAsync("Dialog_HostDisconnected_Title", "Dialog_HostDisconnected_Message");
            return;
        }

        await ShowOkThenGoToMainMenuAsync("Dialog_GameInterrupted_Title", "Dialog_GameInterrupted_Message");
    }

    /// <summary>
    /// Navigates away from the finished game: to the end-game screen on a victory, otherwise back
    /// to the main menu.
    /// </summary>
    public async Task NavigateToEndGame()
    {
        if (GameEndReason != GameEndReason.Victory)
        {
            await GoToMainMenu();
            return;
        }

        var endGameViewModel = await _navigationServiceAccessor().GetNewViewModelAsync<EndGameViewModel>();
        // Leaving the game during the lookup disposes and clears it; the results must not show it.
        if (endGameViewModel == null || _gameAccessor() is not { IsDisposed: false } game)
        {
            await GoToMainMenu();
            return;
        }

        endGameViewModel.Initialize(game, GameEndReason);
        var hostingStopped = await StopHostingAsync();
        // Leaving during the await disposed and cleared the game; the results must not override that.
        if (_gameAccessor() != game || game.IsDisposed) return;
        if (!hostingStopped)
        {
            await ShowHostingShutdownFailedAsync();
            if (_gameAccessor() != game || game.IsDisposed) return;
        }
        await StopGuestSessionAsync();
        if (_gameAccessor() != game || game.IsDisposed) return;
        await _navigationServiceAccessor().NavigateToViewModelAsync(endGameViewModel);
    }

    /// <summary>
    /// Tears down any hosted session when the battle map is disposed without an explicit
    /// navigation path. Repeated cleanup is idempotent in the game manager.
    /// </summary>
    internal void StopHostingOnDispose()
    {
        if (_gameManager is not null && !_isHostingTornDown)
        {
            StopHostingAsync().SafeFireAndForget(
                ex => (_logger ?? _gameAccessor()?.Logger)?.LogErrorStoppingHosting(ex));
        }

        if (_guestGameConnector is not null)
        {
            StopGuestSessionAsync().SafeFireAndForget(
                ex => (_logger ?? _gameAccessor()?.Logger)?.LogErrorStoppingGuestSession(ex));
        }
    }

    private async Task LeaveGame()
    {
        if (!_leaveCommandsSent)
        {
            var yesAction = new UiAction
            {
                Title = _localizationService.GetString("Dialog_Yes")
            };

            var noAction = new UiAction
            {
                Title = _localizationService.GetString("Dialog_No")
            };

            var selectedAction = await _navigationServiceAccessor().AskForActionAsync(
                _localizationService.GetString("Dialog_LeaveGame_Title"),
                _localizationService.GetString("Dialog_LeaveGame_Message"),
                yesAction,
                noAction);

            // If the user didn't select "Yes", cancel the operation
            if (selectedAction != yesAction)
            {
                return;
            }

            // Send PlayerLeftCommand for each local player
            if (_gameAccessor() is { } currentGame)
            {
                foreach (var playerId in currentGame.LocalPlayers)
                {
                    if (_gameAccessor() is not { IsDisposed: false } game) return;
                    game.LeaveGame(playerId);
                }

                _leaveCommandsSent = true;

                // Small delay to allow command to be sent
                await Task.Delay(100);
            }
        }

        await GoToMainMenu();
    }

    private async Task ShowOkThenGoToMainMenuAsync(string titleKey, string messageKey)
    {
        var okAction = new UiAction
        {
            Title = _localizationService.GetString("Dialog_Ok")
        };

        var selectedAction = await _navigationServiceAccessor().AskForActionAsync(
            _localizationService.GetString(titleKey),
            _localizationService.GetString(messageKey),
            okAction);

        if (selectedAction != okAction) return;

        await GoToMainMenu();
    }

    private async Task GoToMainMenu()
    {
        if (!await StopHostingAsync())
        {
            await ShowHostingShutdownFailedAsync();
            return;
        }

        await StopGuestSessionAsync();

        // Dispose of the game
        if (_gameAccessor() is { } game)
        {
            game.Dispose();
            _setGame(null);
        }

        await _navigationServiceAccessor().NavigateToRootAsync();
    }

    private async Task StopGuestSessionAsync()
    {
        var gameConnector = _guestGameConnector;
        if (gameConnector is null)
        {
            return;
        }

        _guestGameConnector = null;
        try
        {
            await gameConnector.Disconnect();
        }
        catch (Exception ex)
        {
            (_logger ?? _gameAccessor()?.Logger)?.LogErrorStoppingGuestSession(ex);
        }
    }

    private async Task<bool> StopHostingAsync()
    {
        if (_gameManager is null) return true;

        try
        {
            await _gameManager.StopHosting();
            // A failed room lock returns with the relay session still active; keep the
            // cleanup retryable instead of marking hosting as torn down.
            _isHostingTornDown = !_gameManager.IsOnlineServerRunning
                && string.IsNullOrEmpty(_gameManager.RoomCode);
            return _isHostingTornDown;
        }
        catch (Exception ex)
        {
            (_logger ?? _gameAccessor()?.Logger)?.LogErrorStoppingHosting(ex);
            return false;
        }
    }

    private async Task ShowHostingShutdownFailedAsync()
    {
        var okAction = new UiAction
        {
            Title = _localizationService.GetString("Dialog_Ok")
        };

        await _navigationServiceAccessor().AskForActionAsync(
            _localizationService.GetString("Dialog_HostingShutdownFailed_Title"),
            _localizationService.GetString("Dialog_HostingShutdownFailed_Message"),
            okAction);
    }
}

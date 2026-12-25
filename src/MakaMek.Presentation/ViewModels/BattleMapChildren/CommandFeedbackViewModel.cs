using System.Globalization;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// Holds the latest command rejection message and the game event wiring that feeds it. Server
/// errors are broadcast to every client, so only the game's events identify the rejections of this
/// client's own commands; locally rejected or timed-out commands never reach the server at all.
/// </summary>
public class CommandFeedbackViewModel : BaseViewModel
{
    private readonly ILocalizationService _localizationService;
    private readonly IDispatcherService _dispatcherService;
    private IClientGame? _game;

    public CommandFeedbackViewModel(
        ILocalizationService localizationService,
        IDispatcherService dispatcherService)
    {
        _localizationService = localizationService;
        _dispatcherService = dispatcherService;
    }

    /// <summary>
    /// Gets the latest server rejection message for display without opening the command log.
    /// </summary>
    public string? CommandFeedbackLabel
    {
        get;
        private set
        {
            if (string.Equals(field, value, StringComparison.Ordinal)) return;
            field = value;
            NotifyPropertyChanged();
            NotifyPropertyChanged(nameof(IsCommandFeedbackVisible));
        }
    }

    /// <summary>
    /// Gets whether a command rejection should be shown in the turn-status area.
    /// </summary>
    public bool IsCommandFeedbackVisible => !string.IsNullOrWhiteSpace(CommandFeedbackLabel);

    /// <summary>
    /// Starts observing the given game, replacing any previous subscription. Attaching the same
    /// game twice does not subscribe twice.
    /// </summary>
    public void Attach(IClientGame game)
    {
        if (ReferenceEquals(_game, game)) return;

        Detach();
        _game = game;
        _game.CommandTimedOut += OnCommandTimedOut;
        _game.CommandRejectedLocally += OnCommandRejectedLocally;
        _game.CommandRejected += OnCommandRejected;
    }

    /// <summary>
    /// Stops observing the attached game. Safe to call more than once, and called from every
    /// teardown path so a detached view model never outlives its subscription.
    /// </summary>
    public void Detach()
    {
        if (_game != null)
        {
            _game.CommandTimedOut -= OnCommandTimedOut;
            _game.CommandRejectedLocally -= OnCommandRejectedLocally;
            _game.CommandRejected -= OnCommandRejected;
        }

        _game = null;
    }

    /// <summary>
    /// Reports a command the client refused to send. These never reach the server, so no
    /// <see cref="ErrorCommand"/> comes back and this is the only way the player sees them.
    /// </summary>
    public void ShowRejected(ErrorCode errorCode) =>
        _dispatcherService.RunOnUIThread(() => ShowError(
            _localizationService.GetString($"Command_Error_{errorCode}")));

    public void ShowTimedOut() =>
        _dispatcherService.RunOnUIThread(() =>
        {
            CommandFeedbackLabel = _localizationService.GetString("BattleMap_CommandTimedOut");
        });

    /// <summary>
    /// Reports the message of a rejected command, formatted like a server error command.
    /// </summary>
    public void ShowError(string message) =>
        CommandFeedbackLabel = string.Format(
            CultureInfo.InvariantCulture,
            _localizationService.GetString("BattleMap_CommandRejected"),
            message);

    public void Clear() => CommandFeedbackLabel = null;

    private void OnCommandRejectedLocally(ErrorCode errorCode) => ShowRejected(errorCode);

    private void OnCommandTimedOut() => ShowTimedOut();

    /// <summary>
    /// Reports a server rejection of a command this client sent. A local bot shares the client with
    /// the human, so its rejections are left to the bot.
    /// </summary>
    private void OnCommandRejected(ErrorCode errorCode, Guid playerId)
    {
        var player = _game?.Players.FirstOrDefault(p => p.Id == playerId);
        if (player?.ControlType == PlayerControlType.Bot) return;
        ShowRejected(errorCode);
    }
}

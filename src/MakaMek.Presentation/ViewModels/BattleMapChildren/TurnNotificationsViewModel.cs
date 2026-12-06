using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using AsyncAwaitBestPractices.MVVM;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MVVM.Core.ViewModels;

namespace Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;

/// <summary>
/// Queues and formats the transient announcements shown by the turn banner. Simultaneous
/// notifications are kept in <see cref="TurnNotificationKind"/> rank order so a new turn always
/// reads turn, then phase, then whose turn it is, whatever order the server's commands arrive in.
/// </summary>
public class TurnNotificationsViewModel : BaseViewModel
{
    private readonly ILocalizationService _localizationService;
    private readonly Func<IClientGame?> _gameAccessor;
    private readonly Func<string> _activePlayerTintAccessor;
    private Guid? _announcedActivePlayerId;

    public TurnNotificationsViewModel(
        ILocalizationService localizationService,
        Func<IClientGame?> gameAccessor,
        Func<string> activePlayerTintAccessor)
    {
        _localizationService = localizationService;
        _gameAccessor = gameAccessor;
        _activePlayerTintAccessor = activePlayerTintAccessor;
        TurnNotificationShownCommand = new AsyncCommand<TurnNotification>(notification =>
        {
            if (notification != null)
                TurnNotifications.Remove(notification);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Pending state-change announcements, in the order they should be shown. The banner control
    /// animates them one at a time and reports each one back through
    /// <see cref="TurnNotificationShownCommand"/>, which is what removes it.
    /// </summary>
    public ObservableCollection<TurnNotification> TurnNotifications { get; } = [];

    /// <summary>
    /// Invoked by the banner once a notification has finished animating.
    /// </summary>
    public ICommand TurnNotificationShownCommand { get; }

    public void AnnounceTurn(int turnNumber) => Announce(new TurnNotification(
        TurnNotificationKind.Turn,
        string.Format(CultureInfo.InvariantCulture,
            _localizationService.GetString("BattleMap_Notification_Turn"), turnNumber)
            .ToUpperInvariant(),
        _activePlayerTintAccessor()));

    /// <summary>
    /// Announces a phase change, skipping the resolution phases: they are book-keeping steps
    /// rather than phases a player acts in.
    /// </summary>
    public void AnnouncePhase(PhaseNames phase)
    {
        if (phase.ToString().EndsWith("AttackResolution", StringComparison.Ordinal)) return;

        Announce(new TurnNotification(
            TurnNotificationKind.Phase,
            string.Format(CultureInfo.InvariantCulture,
                _localizationService.GetString("BattleMap_Notification_Phase"),
                _localizationService.GetString($"Phase_{phase}")).ToUpperInvariant(),
            _activePlayerTintAccessor()));
    }

    /// <summary>
    /// Announces whose turn it is, once per change. Re-announcing the same player is suppressed:
    /// several commands can arrive while one player is still active.
    /// </summary>
    public void AnnounceActivePlayer(Guid playerId)
    {
        if (_gameAccessor()?.Players.FirstOrDefault(p => p.Id == playerId) is not { } activePlayer) return;
        if (_announcedActivePlayerId == activePlayer.Id) return;
        _announcedActivePlayerId = activePlayer.Id;

        // Announce the player the command names, not the live active player: a queued change is
        // replayed after a later one already reached the game, so the live state would announce the
        // wrong player and suppress the correct one.
        var text = IsLocalHumanPlayer(activePlayer)
            ? _localizationService.GetString("BattleMap_Notification_YourTurn")
            : string.Format(CultureInfo.InvariantCulture,
                _localizationService.GetString("BattleMap_Notification_PlayersTurn"),
                activePlayer.Name);

        Announce(new TurnNotification(
            TurnNotificationKind.ActivePlayer,
            text.ToUpperInvariant(),
            activePlayer.Tint));
    }

    /// <summary>
    /// Announces the player who won initiative and the roll that decided it.
    /// </summary>
    public void AnnounceInitiativeWinner(InitiativeWinner winner) =>
        Announce(new TurnNotification(
            TurnNotificationKind.Initiative,
            string.Format(CultureInfo.InvariantCulture,
                _localizationService.GetString("BattleMap_Notification_InitiativeWinner"),
                winner.Player.Name, winner.Roll).ToUpperInvariant(),
            winner.Player.Tint));

    /// <summary>
    /// Clears the active-player de-duplication so the next assigned player is announced again.
    /// Entering initiative does this because initiative only assigns a player to attribute each
    /// roll: without the reset the first player of the new turn could stay de-duplicated and never
    /// be announced when the movement phase starts.
    /// </summary>
    public void ResetActivePlayerAnnouncement() => _announcedActivePlayerId = null;

    /// <summary>
    /// Queues an announcement, keeping simultaneous ones in <see cref="TurnNotificationKind"/>
    /// order so a new turn always reads turn, then phase, then whose turn it is.
    /// </summary>
    private void Announce(TurnNotification notification)
    {
        var rank = notification.Kind.AnnouncementRank();
        var index = 0;
        while (index < TurnNotifications.Count && TurnNotifications[index].Kind.AnnouncementRank() <= rank)
            index++;
        TurnNotifications.Insert(index, notification);
    }

    private bool IsLocalHumanPlayer(IPlayer player) =>
        player.ControlType == PlayerControlType.Human
        && _gameAccessor()?.LocalPlayers.Contains(player.Id) == true;
}

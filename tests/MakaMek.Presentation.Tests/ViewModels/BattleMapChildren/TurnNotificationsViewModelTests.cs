using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.Models;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapChildren;

public class TurnNotificationsViewModelTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly IClientGame _game = Substitute.For<IClientGame>();
    private readonly List<IPlayer> _players = [];
    private string _tint = "#FFFFFF";

    public TurnNotificationsViewModelTests()
    {
        _localizationService.GetString("BattleMap_Notification_Turn").Returns("TURN {0}");
        _localizationService.GetString("BattleMap_Notification_Phase").Returns("{0} PHASE");
        _localizationService.GetString("BattleMap_Notification_YourTurn").Returns("your turn");
        _localizationService.GetString("BattleMap_Notification_PlayersTurn").Returns("{0}'s turn");
        _localizationService.GetString("BattleMap_Notification_InitiativeWinner").Returns("{0} won with {1}");
        _localizationService.GetString("Phase_Movement").Returns("MOVEMENT");
        _localizationService.GetString("Phase_WeaponsAttack").Returns("WEAPONS ATTACK");

        _game.Players.Returns(_players);
    }

    private TurnNotificationsViewModel CreateSut() =>
        new(_localizationService, () => _game, () => _tint);

    private IPlayer AddPlayer(string name, string tint, bool isLocal)
    {
        var player = Substitute.For<IPlayer>();
        player.Id.Returns(Guid.NewGuid());
        player.Name.Returns(name);
        player.Tint.Returns(tint);
        player.ControlType.Returns(PlayerControlType.Human);
        _players.Add(player);
        if (isLocal)
        {
            var localIds = _players.Where(p => p == player).Select(p => p.Id).ToList();
            _game.LocalPlayers.Returns(localIds);
        }

        return player;
    }

    [Fact]
    public void AnnounceTurn_AddsAnUppercasedTurnNotificationInTheActiveTint()
    {
        _tint = "#FF0000";
        var sut = CreateSut();

        sut.AnnounceTurn(3);

        var notification = sut.TurnNotifications.ShouldHaveSingleItem();
        notification.Kind.ShouldBe(TurnNotificationKind.Turn);
        notification.Text.ShouldBe("TURN 3");
        notification.Tint.ShouldBe("#FF0000");
    }

    [Fact]
    public void AnnouncePhase_AddsAnUppercasedPhaseNotification()
    {
        var sut = CreateSut();

        sut.AnnouncePhase(PhaseNames.Movement);

        var notification = sut.TurnNotifications.ShouldHaveSingleItem();
        notification.Kind.ShouldBe(TurnNotificationKind.Phase);
        notification.Text.ShouldBe("MOVEMENT PHASE");
    }

    [Theory]
    [InlineData(PhaseNames.WeaponAttackResolution)]
    [InlineData(PhaseNames.PhysicalAttackResolution)]
    public void AnnouncePhase_SkipsResolutionPhases(PhaseNames phase)
    {
        var sut = CreateSut();

        sut.AnnouncePhase(phase);

        sut.TurnNotifications.ShouldBeEmpty();
    }

    [Fact]
    public void AnnounceActivePlayer_AnnouncesOurOwnTurnForALocalHumanPlayer()
    {
        var local = AddPlayer("Local", "#00FF00", isLocal: true);
        var sut = CreateSut();

        sut.AnnounceActivePlayer(local.Id);

        var notification = sut.TurnNotifications.ShouldHaveSingleItem();
        notification.Kind.ShouldBe(TurnNotificationKind.ActivePlayer);
        notification.Text.ShouldBe("YOUR TURN");
        notification.Tint.ShouldBe("#00FF00");
    }

    [Fact]
    public void AnnounceActivePlayer_NamesTheOpponentWhoseTurnItIs()
    {
        var remote = AddPlayer("Remote", "#0000FF", isLocal: false);
        var sut = CreateSut();

        sut.AnnounceActivePlayer(remote.Id);

        sut.TurnNotifications.ShouldHaveSingleItem().Text.ShouldBe("REMOTE'S TURN");
    }

    [Fact]
    public void AnnounceActivePlayer_DoesNotRepeatTheSamePlayer()
    {
        var local = AddPlayer("Local", "#00FF00", isLocal: true);
        var sut = CreateSut();

        sut.AnnounceActivePlayer(local.Id);
        sut.AnnounceActivePlayer(local.Id);

        sut.TurnNotifications.Count(n => n.Kind == TurnNotificationKind.ActivePlayer).ShouldBe(1);
    }

    [Fact]
    public void ResetActivePlayerAnnouncement_AllowsTheSamePlayerToBeAnnouncedAgain()
    {
        var local = AddPlayer("Local", "#00FF00", isLocal: true);
        var sut = CreateSut();
        sut.AnnounceActivePlayer(local.Id);

        sut.ResetActivePlayerAnnouncement();
        sut.AnnounceActivePlayer(local.Id);

        sut.TurnNotifications.Count(n => n.Kind == TurnNotificationKind.ActivePlayer).ShouldBe(2);
    }

    [Fact]
    public void AnnounceActivePlayer_IgnoresAnUnknownPlayer()
    {
        var sut = CreateSut();

        sut.AnnounceActivePlayer(Guid.NewGuid());

        sut.TurnNotifications.ShouldBeEmpty();
    }

    [Fact]
    public void AnnounceActivePlayer_WithoutAGame_DoesNothing()
    {
        var sut = new TurnNotificationsViewModel(_localizationService, () => null, () => _tint);

        sut.AnnounceActivePlayer(Guid.NewGuid());

        sut.TurnNotifications.ShouldBeEmpty();
    }

    [Fact]
    public void AnnounceActivePlayer_WhenTheGameIsDetachedMidAnnouncement_TreatsThePlayerAsRemote()
    {
        var remote = AddPlayer("Remote", "#0000FF", isLocal: false);
        var calls = 0;
        var sut = new TurnNotificationsViewModel(
            _localizationService,
            () => calls++ == 0 ? _game : null,
            () => _tint);

        sut.AnnounceActivePlayer(remote.Id);

        sut.TurnNotifications.ShouldHaveSingleItem().Text.ShouldBe("REMOTE'S TURN");
    }

    [Fact]
    public void AnnounceActivePlayer_NamesABotOpponent()
    {
        var bot = AddPlayer("Bot", "#0000FF", isLocal: false);
        bot.ControlType.Returns(PlayerControlType.Bot);
        var sut = CreateSut();

        sut.AnnounceActivePlayer(bot.Id);

        sut.TurnNotifications.ShouldHaveSingleItem().Text.ShouldBe("BOT'S TURN");
    }

    [Fact]
    public void SimultaneousNotifications_AreOrderedTurnThenPhaseThenActivePlayer()
    {
        var local = AddPlayer("Local", "#00FF00", isLocal: true);
        var sut = CreateSut();

        sut.AnnounceActivePlayer(local.Id);
        sut.AnnouncePhase(PhaseNames.Movement);
        sut.AnnounceTurn(2);

        sut.TurnNotifications.Select(n => n.Kind).ShouldBe([
            TurnNotificationKind.Turn,
            TurnNotificationKind.Phase,
            TurnNotificationKind.ActivePlayer
        ]);
    }

    [Fact]
    public void AnnounceInitiativeWinner_IsQueuedBetweenThePhaseBanners()
    {
        var local = AddPlayer("Local", "#00FF00", isLocal: true);
        var sut = CreateSut();
        sut.AnnouncePhase(PhaseNames.Initiative);
        sut.AnnounceInitiativeWinner(new InitiativeWinner(local, 9));
        sut.AnnouncePhase(PhaseNames.Movement);

        var kinds = sut.TurnNotifications.Select(n => n.Kind).ToList();
        kinds.IndexOf(TurnNotificationKind.Initiative)
            .ShouldBeGreaterThan(kinds.IndexOf(TurnNotificationKind.Phase));
        kinds.IndexOf(TurnNotificationKind.Initiative)
            .ShouldBeLessThan(kinds.LastIndexOf(TurnNotificationKind.Phase));
        sut.TurnNotifications
            .Single(n => n.Kind == TurnNotificationKind.Initiative)
            .Text.ShouldBe("LOCAL WON WITH 9");
    }

    [Fact]
    public void TurnNotificationShownCommand_RemovesTheNotificationItWasGiven()
    {
        var sut = CreateSut();
        sut.AnnounceTurn(1);
        var notification = sut.TurnNotifications.ShouldHaveSingleItem();

        sut.TurnNotificationShownCommand.Execute(notification);

        sut.TurnNotifications.ShouldBeEmpty();
    }

    [Fact]
    public void TurnNotificationShownCommand_WithNoNotification_KeepsTheQueue()
    {
        var sut = CreateSut();
        sut.AnnounceTurn(1);

        sut.TurnNotificationShownCommand.Execute(null);

        sut.TurnNotifications.Count.ShouldBe(1);
    }
}

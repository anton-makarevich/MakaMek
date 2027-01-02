using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Services;
using Shouldly;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapChildren;

public class CommandFeedbackViewModelTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly IDispatcherService _dispatcherService = Substitute.For<IDispatcherService>();
    private readonly IClientGame _game = Substitute.For<IClientGame>();
    private readonly List<IPlayer> _players = [];

    public CommandFeedbackViewModelTests()
    {
        _game.Players.Returns(_players);
        _dispatcherService.RunOnUIThread(Arg.InvokeDelegate<Action>());
        _localizationService.GetString("BattleMap_CommandRejected").Returns("Rejected: {0}");
        _localizationService.GetString("BattleMap_CommandTimedOut").Returns("No response from the server");
    }

    private CommandFeedbackViewModel CreateSut() => new(_localizationService, _dispatcherService);

    [Fact]
    public void LocallyRejectedCommand_ShowsLocalizedFeedback()
    {
        _localizationService.GetString("Command_Error_ValidationFailed").Returns("Validation failed");
        var sut = CreateSut();
        sut.Attach(_game);

        _game.CommandRejectedLocally += Raise.Event<Action<ErrorCode>>(ErrorCode.ValidationFailed);

        sut.CommandFeedbackLabel.ShouldBe("Rejected: Validation failed");
        sut.IsCommandFeedbackVisible.ShouldBeTrue();
    }

    [Fact]
    public void ServerRejectionOfAHumansCommand_ShowsLocalizedFeedback()
    {
        _localizationService.GetString("Command_Error_InvalidGameState").Returns("Invalid game state");
        var human = AddPlayer(PlayerControlType.Human);
        var sut = CreateSut();
        sut.Attach(_game);

        _game.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(ErrorCode.InvalidGameState, human.Id, Guid.NewGuid());

        sut.CommandFeedbackLabel.ShouldBe("Rejected: Invalid game state");
    }

    [Fact]
    public void ServerRejectionForPlayerMissingFromGame_ShowsLocalizedFeedback()
    {
        _localizationService.GetString("Command_Error_InvalidGameState").Returns("Invalid game state");
        var sut = CreateSut();
        sut.Attach(_game);

        _game.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(
            ErrorCode.InvalidGameState, Guid.NewGuid(), Guid.NewGuid());

        sut.CommandFeedbackLabel.ShouldBe("Rejected: Invalid game state");
    }

    [Fact]
    public void ServerRejectionOfABotsCommand_ShowsNoFeedback()
    {
        // A local bot shares the client with the human; its rejections are the bot's business
        _localizationService.GetString("Command_Error_InvalidGameState").Returns("Invalid game state");
        var bot = AddPlayer(PlayerControlType.Bot);
        var sut = CreateSut();
        sut.Attach(_game);

        _game.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(ErrorCode.InvalidGameState, bot.Id, Guid.NewGuid());

        sut.CommandFeedbackLabel.ShouldBeNull();
    }

    private IPlayer AddPlayer(PlayerControlType controlType)
    {
        var player = new Player(Guid.NewGuid(), controlType.ToString(), controlType);
        _players.Add(player);
        return player;
    }

    [Fact]
    public void TimedOutCommand_ShowsFeedback()
    {
        var sut = CreateSut();
        sut.Attach(_game);

        _game.CommandTimedOut += Raise.Event<Action>();

        sut.CommandFeedbackLabel.ShouldBe("No response from the server");
        sut.IsCommandFeedbackVisible.ShouldBeTrue();
    }

    [Fact]
    public void AcceptedCommand_ClearsTheFeedback()
    {
        var sut = CreateSut();
        sut.ShowError("Validation failed");

        sut.Clear();

        sut.CommandFeedbackLabel.ShouldBeNull();
        sut.IsCommandFeedbackVisible.ShouldBeFalse();
    }

    [Fact]
    public void ShowError_FormatsTheRejectionWithTheGivenMessage()
    {
        var sut = CreateSut();

        sut.ShowError("Invalid move");

        sut.CommandFeedbackLabel.ShouldBe("Rejected: Invalid move");
    }

    [Fact]
    public void SettingTheSameFeedback_DoesNotRaiseAChange()
    {
        var sut = CreateSut();
        sut.ShowError("Validation failed");
        var changed = new List<string?>();
        sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        sut.ShowError("Validation failed");

        changed.ShouldBeEmpty();
    }

    [Fact]
    public void FeedbackChanges_RaiseBothDerivedProperties()
    {
        var sut = CreateSut();
        var changed = new List<string?>();
        sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        sut.ShowError("Validation failed");

        changed.ShouldContain(nameof(CommandFeedbackViewModel.CommandFeedbackLabel));
        changed.ShouldContain(nameof(CommandFeedbackViewModel.IsCommandFeedbackVisible));
    }

    [Fact]
    public void Detach_StopsReactingToTheAttachedGame()
    {
        var sut = CreateSut();
        sut.Attach(_game);

        sut.Detach();
        _game.CommandTimedOut += Raise.Event<Action>();
        _game.CommandRejectedLocally += Raise.Event<Action<ErrorCode>>(ErrorCode.ValidationFailed);
        _game.CommandRejected += Raise.Event<Action<ErrorCode, Guid, Guid>>(
            ErrorCode.InvalidGameState, Guid.NewGuid(), Guid.NewGuid());

        sut.CommandFeedbackLabel.ShouldBeNull();
    }

    [Fact]
    public void Attach_DoesNotSubscribeTwiceToTheSameGame()
    {
        var sut = CreateSut();
        sut.Attach(_game);
        sut.Attach(_game);
        var changed = 0;
        sut.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CommandFeedbackViewModel.CommandFeedbackLabel))
                changed++;
        };

        _game.CommandTimedOut += Raise.Event<Action>();

        changed.ShouldBe(1);
    }

    [Fact]
    public void Attach_ReplacesAFormerGameSubscription()
    {
        var otherGame = Substitute.For<IClientGame>();
        var sut = CreateSut();
        sut.Attach(_game);
        sut.Attach(otherGame);

        _game.CommandTimedOut += Raise.Event<Action>();

        sut.CommandFeedbackLabel.ShouldBeNull();
    }
}

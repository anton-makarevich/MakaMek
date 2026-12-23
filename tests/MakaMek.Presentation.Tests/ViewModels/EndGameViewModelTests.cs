using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;
using Microsoft.Extensions.Logging;
using AsyncAwaitBestPractices.MVVM;
using NSubstitute;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Units;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Core.Services.Cryptography;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Tests.Utils;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.TestHelpers;
using Sanet.MakaMek.Map.Factories;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels;

public class EndGameViewModelTests
{
    private readonly EndGameViewModel _sut;
    private readonly INavigationService _navigationService;
    private readonly IGameManager _gameManager = Substitute.For<IGameManager>();
    private readonly ClientGame _game;
    private readonly MechFactory _mechFactory;
    private readonly IImageService _imageService = Substitute.For<IImageService>();

    public EndGameViewModelTests()
    {
        var localizationService = TestLocalizationService.Create();
        _navigationService = Substitute.For<INavigationService>();

        // Create a test game
        var rulesProvider = new TotalWarfareRulesProvider();
        _mechFactory = new MechFactory(
            rulesProvider,
            new ClassicBattletechComponentProvider(),
            localizationService);
        _sut = new EndGameViewModel(
            localizationService, _mechFactory, new MechBattleValueCalculator(rulesProvider), _imageService,
            _gameManager);
        _sut.SetNavigationService(_navigationService);

        var commandPublisher = Substitute.For<ICommandPublisher>();
        var toHitCalculator = Substitute.For<IToHitCalculator>();
        var pilotingSkillCalculator = Substitute.For<IPilotingSkillCalculator>();
        var consciousnessCalculator = Substitute.For<IConsciousnessCalculator>();
        var heatEffectsCalculator = Substitute.For<IHeatEffectsCalculator>();
        var mapFactory = Substitute.For<IBattleMapFactory>();
        var hashService = Substitute.For<IHashService>();

        _game = new ClientGame(rulesProvider,
            _mechFactory,
            commandPublisher,
            toHitCalculator,
            pilotingSkillCalculator,
            consciousnessCalculator,
            heatEffectsCalculator,
            Substitute.For<IBattleValueCalculator>(),
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            mapFactory,
            hashService,
            Substitute.For<ILogger<ClientGame>>());
    }

    private Unit CreateMech()
    {
        var mechData = MechFactoryTests.CreateDummyMechData();
        return _mechFactory.Create(mechData);
    }

    private static Player CreatePlayer()
    {
        return new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
    }

    private void JoinPlayer(Player player, UnitData unitData,
        List<PilotAssignmentData>? pilotAssignments = null)
    {
        // Note: GameOriginId must be different from the game's ID for the command to be processed
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            PlayerName = player.Name,
            Tint = player.Tint,
            Units = [unitData],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = pilotAssignments ?? []
        });
    }

    [Fact]
    public void Constructor_ShouldInitializeProperties()
    {
        // Assert
        _sut.Players.ShouldBeEmpty();
        _sut.ReturnToMenuCommand.ShouldNotBeNull();
    }

    [Fact]
    public void ImageService_ShouldBeTheInjectedService()
    {
        _sut.ImageService.ShouldBeSameAs(_imageService);
    }

    [Fact]
    public void Initialize_ShouldPopulatePlayers()
    {
        // Arrange
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human, "#00FF00");
        var mech1 = CreateMech();
        var mech2 = CreateMech();

        var mech1Data = mech1.ToData();
        var mech2Data = mech2.ToData();

        // Manually handle join commands to add players to the game
        // Note: GameOriginId must be different from the game's ID for the command to be processed
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player1.Id,
            PlayerName = player1.Name,
            Tint = player1.Tint,
            Units = [mech1Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player2.Id,
            PlayerName = player2.Name,
            Tint = player2.Tint,
            Units = [mech2Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        // Act
        _sut.Initialize(_game, GameEndReason.Victory);

        // Assert
        _sut.Players.Count.ShouldBe(2);
    }

    [Fact]
    public void Initialize_ShouldOrderPlayersByVictoryStatus()
    {
        // Arrange
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human, "#00FF00");
        var mech1 = CreateMech();
        var mech2 = CreateMech();

        // Destroy player1's mech by destroying its head
        var head = mech1.Parts[PartLocation.Head];
        var totalDamage = head.MaxArmor + head.MaxStructure;
        head.ApplyDamage(totalDamage, HitDirection.Front);

        var mech1Data = mech1.ToData();
        var mech2Data = mech2.ToData();

        // Manually handle join commands to add players to the game
        // Note: GameOriginId must be different from the game's ID for the command to be processed
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player1.Id,
            PlayerName = player1.Name,
            Tint = player1.Tint,
            Units = [mech1Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player2.Id,
            PlayerName = player2.Name,
            Tint = player2.Tint,
            Units = [mech2Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        // Act
        _sut.Initialize(_game, GameEndReason.Victory);

        // Assert
        _sut.Players.Count.ShouldBe(2);
        _sut.Players[0].IsVictor.ShouldBeTrue(); // Player2 should be first (victor)
        _sut.Players[0].Name.ShouldBe("Player2");
        _sut.Players[1].IsVictor.ShouldBeFalse(); // Player1 should be second
        _sut.Players[1].Name.ShouldBe("Player1");
    }

    [Fact]
    public void TitleText_ShouldReturnVictoryTitle_WhenReasonIsVictory()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player.Id,
            PlayerName = player.Name,
            Tint = player.Tint,
            Units = [MechFactoryTests.CreateDummyMechData()],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        // Act
        _sut.Initialize(_game, GameEndReason.Victory);

        // Assert
        _sut.TitleText.ShouldBe("Victory!");
    }
    
    [Fact]
    public void TitleText_ShouldReturnGameOverTitle_WhenNoVictor()
    {
        // No player with active units
        // Act
        _sut.Initialize(_game, GameEndReason.Victory);

        // Assert
        _sut.TitleText.ShouldBe("Game Over");
    }

    [Fact]
    public async Task TitleText_ShouldReturnGenericTitle_WhenReasonIsNotVictory()
    {
        // Arrange
        var player = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human);
        await _game.JoinGameWithUnits(player, [], []);

        // Act
        _sut.Initialize(_game, GameEndReason.PlayersLeft);

        // Assert
        _sut.TitleText.ShouldBe("Game Over");
    }

    [Fact]
    public void SubtitleText_ShouldReturnVictorName_WhenThereIsAVictor()
    {
        // Arrange
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human, "#00FF00");
        var mech1 = CreateMech();
        var mech2 = CreateMech();

        // Destroy player1's mech by destroying its head
        var head = mech1.Parts[PartLocation.Head];
        var totalDamage = head.MaxArmor + head.MaxStructure;
        head.ApplyDamage(totalDamage, HitDirection.Front);

        var mech1Data = mech1.ToData();
        var mech2Data = mech2.ToData();

        // Manually handle join commands to add players to the game
        // Note: GameOriginId must be different from the game's ID for the command to be processed
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player1.Id,
            PlayerName = player1.Name,
            Tint = player1.Tint,
            Units = [mech1Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player2.Id,
            PlayerName = player2.Name,
            Tint = player2.Tint,
            Units = [mech2Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        // Act
        _sut.Initialize(_game, GameEndReason.Victory);

        // Assert
        _sut.SubtitleText.ShouldBe("Player2 is victorious!");
    }

    [Fact]
    public void SubtitleText_ShouldReturnDrawMessage_WhenNoVictor()
    {
        // Arrange
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
        var player2 = new Player(Guid.NewGuid(), "Player2", PlayerControlType.Human, "#00FF00");
        var mech1 = CreateMech();
        var mech2 = CreateMech();

        // Destroy both mechs by destroying their heads
        var head1 = mech1.Parts[PartLocation.Head];
        var totalDamage1 = head1.MaxArmor + head1.MaxStructure;
        head1.ApplyDamage(totalDamage1, HitDirection.Front);

        var head2 = mech2.Parts[PartLocation.Head];
        var totalDamage2 = head2.MaxArmor + head2.MaxStructure;
        head2.ApplyDamage(totalDamage2, HitDirection.Front);

        var mech1Data = mech1.ToData();
        var mech2Data = mech2.ToData();

        // Manually handle join commands to add players to the game
        // Note: GameOriginId must be different from the game's ID for the command to be processed
        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player1.Id,
            PlayerName = player1.Name,
            Tint = player1.Tint,
            Units = [mech1Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        _game.HandleCommand(new JoinGameCommand
        {
            PlayerId = player2.Id,
            PlayerName = player2.Name,
            Tint = player2.Tint,
            Units = [mech2Data],
            GameOriginId = Guid.NewGuid(),
            PilotAssignments = []
        });

        // Act
        _sut.Initialize(_game, GameEndReason.Victory);

        // Assert
        _sut.SubtitleText.ShouldBe("The battle ended in a draw");
    }

    [Fact]
    public void SubtitleText_ShouldReturnReasonMessage_WhenReasonIsNotVictory()
    {
        // Act
        _sut.Initialize(_game, GameEndReason.PlayersLeft);

        // Assert
        _sut.SubtitleText.ShouldBe("All players have left the game");
    }

    [Fact]
    public async Task ReturnToMenuCommand_ShouldNavigateToRoot()
    {
        // Arrange
        _sut.Initialize(_game, GameEndReason.Victory);

        // Act
        await ((IAsyncCommand)_sut.ReturnToMenuCommand).ExecuteAsync();

        // Assert
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task ReturnToMenuCommand_ShouldStopHostingAndDisposeTheGame()
    {
        // Arrange
        _sut.Initialize(_game, GameEndReason.Victory);

        // Act
        await ((IAsyncCommand)_sut.ReturnToMenuCommand).ExecuteAsync();

        // Assert
        await _gameManager.Received(1).StopHosting();
        _game.IsDisposed.ShouldBeTrue();
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task ReturnToMenuCommand_WhenStopHostingThrows_KeepsGameAndShowsError()
    {
        // Arrange
        _navigationService.AskForActionAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(new UiAction { Title = "OK" });
        _gameManager.StopHosting().Returns(_ => Task.FromException(new InvalidOperationException("lock failed")));
        _sut.Initialize(_game, GameEndReason.Victory);

        // Act
        await ((IAsyncCommand)_sut.ReturnToMenuCommand).ExecuteAsync();

        // Assert
        _game.IsDisposed.ShouldBeFalse();
        await _navigationService.DidNotReceive().NavigateToRootAsync();
        await _navigationService.Received(1).AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>());
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "ABCDEF")]
    public async Task ReturnToMenuCommand_WhenHostingRemainsActive_KeepsGameForRetry(
        bool isOnlineServerRunning,
        string? roomCode)
    {
        // Arrange
        _navigationService.AskForActionAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(new UiAction { Title = "OK" });
        _gameManager.IsOnlineServerRunning.Returns(isOnlineServerRunning);
        _gameManager.RoomCode.Returns(roomCode);
        _sut.Initialize(_game, GameEndReason.Victory);

        // Act - first attempt is deferred because the hosted room is still active
        await ((IAsyncCommand)_sut.ReturnToMenuCommand).ExecuteAsync();

        // Assert
        await _gameManager.Received(1).StopHosting();
        _game.IsDisposed.ShouldBeFalse();
        await _navigationService.DidNotReceive().NavigateToRootAsync();
        await _navigationService.Received(1).AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>());

        // Arrange - retrying once teardown succeeds
        _gameManager.IsOnlineServerRunning.Returns(false);
        _gameManager.RoomCode.Returns((string?)null);

        // Act
        await ((IAsyncCommand)_sut.ReturnToMenuCommand).ExecuteAsync();

        // Assert
        await _gameManager.Received(2).StopHosting();
        _game.IsDisposed.ShouldBeTrue();
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public void ReturnToMenuText_ShouldReturnExpectedText()
    {
        // Arrange
        _sut.Initialize(_game, GameEndReason.Victory);

        // Assert
        _sut.ReturnToMenuText.ShouldBe("Return to Menu");
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldShowReadOnlyUnitInfo_WhenUnitIsProvided()
    {
        // Arrange
        var player = CreatePlayer();
        var unitData = MechFactoryTests.CreateDummyMechData() with { Id = Guid.NewGuid() };
        var pilotData = PilotData.CreateDefaultPilot("Test", "Pilot");
        JoinPlayer(player, unitData,
            [new PilotAssignmentData { UnitId = unitData.Id!.Value, PilotData = pilotData }]);
        _sut.Initialize(_game, GameEndReason.Victory);
        var unitVm = _sut.Players.Single().Units.Single();

        // Act
        await ((IAsyncCommand<EndGameUnitViewModel>)_sut.ShowUnitInfoCommand).ExecuteAsync(unitVm);

        // Assert
        await _navigationService.Received(1).ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(
            Arg.Is<UnitInfoViewModel>(vm => !vm.CanEdit && vm.HasPilot));
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldShowUnitInfoWithoutPilot_WhenUnitHasNoPilot()
    {
        // Arrange
        JoinPlayer(CreatePlayer(), MechFactoryTests.CreateDummyMechData());
        _sut.Initialize(_game, GameEndReason.Victory);
        var unitVm = _sut.Players.Single().Units.Single();

        // Act
        await ((IAsyncCommand<EndGameUnitViewModel>)_sut.ShowUnitInfoCommand).ExecuteAsync(unitVm);

        // Assert
        await _navigationService.Received(1).ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(
            Arg.Is<UnitInfoViewModel>(vm => !vm.CanEdit && !vm.HasPilot));
    }

    [Fact]
    public async Task ShowUnitInfoCommand_ShouldNotNavigate_WhenParameterIsNull()
    {
        // Arrange
        _sut.Initialize(_game, GameEndReason.Victory);

        // Act
        await ((IAsyncCommand<EndGameUnitViewModel>)_sut.ShowUnitInfoCommand).ExecuteAsync(null!);

        // Assert
        await _navigationService.DidNotReceiveWithAnyArgs()
            .ShowViewModelForResultAsync<UnitInfoViewModel, PilotEditResult?>(null!);
    }
    
    [Fact]
    public async Task Initialize_ShouldClearPreviousPlayers_WhenCalledMultipleTimes()
    {
        // Arrange
        var player1 = new Player(Guid.NewGuid(), "Player1", PlayerControlType.Human, "#FF0000");
        await _game.JoinGameWithUnits(player1, [MechFactoryTests.CreateDummyMechData()], []);
        
        // Act - Initialize twice
        _sut.Initialize(_game, GameEndReason.Victory);
        var firstCount = _sut.Players.Count;
        _sut.Initialize(_game, GameEndReason.Victory);
        
        // Assert - Count should remain the same, not double
        _sut.Players.Count.ShouldBe(firstCount);
    }
}


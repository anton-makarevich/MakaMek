using AsyncAwaitBestPractices.MVVM;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Sanet.Localization;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Utils;
using Sanet.MakaMek.Presentation.ViewModels;
using Sanet.MakaMek.Presentation.ViewModels.BattleMapChildren;
using Sanet.MakaMek.Services;
using Sanet.MVVM.Core.Models;
using Sanet.MVVM.Core.Services;
using Shouldly;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Presentation.Tests.ViewModels.BattleMapChildren;

public class BattleMapSessionLifecycleViewModelTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly INavigationService _navigationService = Substitute.For<INavigationService>();
    private readonly IGameManager _gameManager = Substitute.For<IGameManager>();
    private readonly IGameConnector _gameConnector = Substitute.For<IGameConnector>();
    private readonly IClientGame _game = Substitute.For<IClientGame>();
    private readonly List<string> _stateChangeNotifications = [];
    private IClientGame? _currentGame;
    private readonly BattleMapSessionLifecycleViewModel _sut;

    public BattleMapSessionLifecycleViewModelTests()
    {
        _currentGame = _game;
        _game.Players.Returns([]);
        _localizationService.GetString("Dialog_Yes").Returns("Yes");
        _localizationService.GetString("Dialog_No").Returns("No");
        _sut = new BattleMapSessionLifecycleViewModel(
            _localizationService,
            () => _currentGame,
            game => _currentGame = game,
            () => _navigationService,
            () => _stateChangeNotifications.Add("changed"),
            _gameManager);
    }

    [Fact]
    public void HandleTransportClosed_SetsTheEndStateAndNavigatesHomeAfterOneDialog()
    {
        AllowDialog();
        _localizationService.GetString("Dialog_GameInterrupted_Title").Returns("Interrupted");
        _localizationService.GetString("Dialog_GameInterrupted_Message").Returns("Connection lost");

        // Act
        _sut.HandleTransportClosed();

        // Assert
        _sut.IsGameOver.ShouldBeTrue();
        _sut.GameEndReason.ShouldBe(GameEndReason.HostDisconnected);
        _stateChangeNotifications.ShouldContain("changed");
        WaitForAsync(() => _currentGame == null).GetAwaiter().GetResult();
        _navigationService.Received(1).AskForActionAsync("Interrupted", "Connection lost", Arg.Any<UiAction>());
        _game.Received(1).Dispose();
        _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public void HandleTransportClosed_DoesNothing_WhenThereIsNoGame()
    {
        _currentGame = null;

        _sut.HandleTransportClosed();

        _sut.IsGameOver.ShouldBeFalse();
        _stateChangeNotifications.ShouldBeEmpty();
        _navigationService.DidNotReceive().AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction[]>());
    }

    [Fact]
    public void HandleTransportClosed_DoesNotShowADialog_WhenTheGameAlreadyEnded()
    {
        _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        }).GetAwaiter().GetResult();

        _sut.HandleTransportClosed();

        _sut.GameEndReason.ShouldBe(GameEndReason.Victory);
        _navigationService.DidNotReceive().AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction[]>());
    }

    [Fact]
    public async Task ProcessGameEnded_AfterConnectionLoss_DoesNotShowASecondDialog()
    {
        AllowDialog();
        _sut.HandleTransportClosed();
        await WaitForAsync(() => _currentGame == null);
        _navigationService.ClearReceivedCalls();

        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.HostDisconnected
        });

        await _navigationService.DidNotReceive().AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction[]>());
    }

    [Fact]
    public async Task LeaveGame_WhenApproved_LeavesForEveryLocalPlayerThenNavigatesHome()
    {
        var firstPlayer = Guid.NewGuid();
        var secondPlayer = Guid.NewGuid();
        _game.LocalPlayers.Returns([firstPlayer, secondPlayer]);
        ConfigureLeaveDialog(0);

        await ((AsyncCommand)_sut.LeaveGameCommand).ExecuteAsync();

        _game.Received(1).LeaveGame(firstPlayer);
        _game.Received(1).LeaveGame(secondPlayer);
        _game.Received(1).Dispose();
        await _gameManager.Received(1).StopHosting();
        _currentGame.ShouldBeNull();
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task LeaveGame_WhenCancelled_KeepsTheGameAndDoesNotNavigate()
    {
        var player = Guid.NewGuid();
        _game.LocalPlayers.Returns([player]);
        ConfigureLeaveDialog(1);

        await ((AsyncCommand)_sut.LeaveGameCommand).ExecuteAsync();

        _game.DidNotReceive().LeaveGame(Arg.Any<Guid>());
        _game.DidNotReceive().Dispose();
        _currentGame.ShouldBeSameAs(_game);
        await _navigationService.DidNotReceive().NavigateToRootAsync();
    }

    [Fact]
    public async Task LeaveGame_StopsLeavingPlayers_WhenTheGameIsDisposedMidFlow()
    {
        var firstPlayer = Guid.NewGuid();
        var secondPlayer = Guid.NewGuid();
        _game.LocalPlayers.Returns([firstPlayer, secondPlayer]);
        _game.IsDisposed.Returns(false, true);
        ConfigureLeaveDialog(0);

        await ((AsyncCommand)_sut.LeaveGameCommand).ExecuteAsync();

        _game.Received(1).LeaveGame(firstPlayer);
        _game.DidNotReceive().LeaveGame(secondPlayer);
        _currentGame.ShouldBeSameAs(_game);
        await _navigationService.DidNotReceive().NavigateToRootAsync();
    }

    [Fact]
    public async Task ProcessGameEnded_PlayersLeftWithoutAGame_ShowsTheInterruptionDialog()
    {
        AllowDialog();
        _currentGame = null;

        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.PlayersLeft,
            PlayerId = Guid.NewGuid()
        });

        await _navigationService.Received(1).AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>());
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task LeaveGame_StopsLeavingPlayers_WhenTheGameDisappearsMidFlow()
    {
        var firstPlayer = Guid.NewGuid();
        var secondPlayer = Guid.NewGuid();
        _game.LocalPlayers.Returns([firstPlayer, secondPlayer]);
        _game.When(game => game.LeaveGame(firstPlayer)).Do(_ => _currentGame = null);
        ConfigureLeaveDialog(0);

        await ((AsyncCommand)_sut.LeaveGameCommand).ExecuteAsync();

        _game.Received(1).LeaveGame(firstPlayer);
        _game.DidNotReceive().LeaveGame(secondPlayer);
        _currentGame.ShouldBeNull();
        await _navigationService.DidNotReceive().NavigateToRootAsync();
    }

    [Fact]
    public async Task ProcessGameEnded_Victory_RecordsTheResultWithoutADialog()
    {
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        _sut.IsGameOver.ShouldBeTrue();
        _sut.GameEndReason.ShouldBe(GameEndReason.Victory);
        _stateChangeNotifications.ShouldContain("changed");
        await _navigationService.DidNotReceive().AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction[]>());
    }

    [Fact]
    public async Task ProcessGameEnded_HostDisconnected_ShowsTheHostDialogAndNavigatesHome()
    {
        AllowDialog();
        _localizationService.GetString("Dialog_HostDisconnected_Title").Returns("Host left");
        _localizationService.GetString("Dialog_HostDisconnected_Message").Returns("Host is gone");

        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.HostDisconnected
        });

        await _navigationService.Received(1)
            .AskForActionAsync("Host left", "Host is gone", Arg.Any<UiAction>());
        _game.Received(1).Dispose();
        await _gameManager.Received(1).StopHosting();
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task ProcessGameEnded_PlayersLeftByALocalPlayer_SuppressesTheDialog()
    {
        var localPlayer = Guid.NewGuid();
        _game.LocalPlayers.Returns([localPlayer]);

        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.PlayersLeft,
            PlayerId = localPlayer
        });

        _sut.IsGameOver.ShouldBeTrue();
        await _navigationService.DidNotReceive().AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction[]>());
    }

    [Fact]
    public async Task ProcessGameEnded_PlayersLeftByAnotherPlayer_ShowsTheInterruptionDialog()
    {
        AllowDialog();
        _game.LocalPlayers.Returns([Guid.NewGuid()]);

        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.PlayersLeft,
            PlayerId = Guid.NewGuid()
        });

        await _navigationService.Received(1).AskForActionAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>());
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task ProcessGameEnded_WhenTheDialogIsDismissed_DoesNotNavigateOrDispose()
    {
        _navigationService.AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(new UiAction { Title = "Dismiss" });

        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.PlayersLeft
        });

        _game.DidNotReceive().Dispose();
        _currentGame.ShouldBeSameAs(_game);
        await _navigationService.DidNotReceive().NavigateToRootAsync();
    }

    [Fact]
    public async Task NavigateToEndGame_WithoutVictory_NavigatesToRoot()
    {
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.PlayersLeft
        });

        await _sut.NavigateToEndGame();

        await _navigationService.Received(1).NavigateToRootAsync();
        await _navigationService.DidNotReceive().GetNewViewModelAsync<EndGameViewModel>();
    }

    [Fact]
    public async Task NavigateToEndGame_OnVictory_InitializesAndShowsTheEndGameViewModel()
    {
        var endGameViewModel = new EndGameViewModel(
            _localizationService,
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        _navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        await _sut.NavigateToEndGame();

        await _navigationService.Received(1).GetNewViewModelAsync<EndGameViewModel>();
        await _navigationService.Received(1).NavigateToViewModelAsync(endGameViewModel);
        await _gameManager.Received(1).StopHosting();
        endGameViewModel.Players.ShouldNotBeNull();
    }

    [Fact]
    public async Task NavigateToEndGame_WhenTheEndGameViewModelIsMissing_NavigatesToRoot()
    {
        _navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns((EndGameViewModel?)null);
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        await _sut.NavigateToEndGame();

        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task NavigateToEndGame_WhenTheGameIsClearedDuringTheLookup_NavigatesToRoot()
    {
        var endGameViewModel = new EndGameViewModel(
            _localizationService,
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        _navigationService.GetNewViewModelAsync<EndGameViewModel>()
            .Returns(_ =>
            {
                // Leaving the game finishes while the results view model is being resolved.
                _currentGame = null;
                return Task.FromResult<EndGameViewModel?>(endGameViewModel);
            });
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        await _sut.NavigateToEndGame();

        await _navigationService.Received(1).NavigateToRootAsync();
        await _navigationService.DidNotReceive().NavigateToViewModelAsync(Arg.Any<EndGameViewModel>());
    }

    [Fact]
    public async Task ProcessGameEnded_RaisesPropertyChangedForBothForwardedFlags()
    {
        var changed = new List<string?>();
        _sut.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        changed.ShouldContain(nameof(BattleMapSessionLifecycleViewModel.IsGameOver));
        changed.ShouldContain(nameof(BattleMapSessionLifecycleViewModel.GameEndReason));
    }

    [Fact]
    public async Task StopHostingOnDispose_StopsHosting_WhenNavigationDidNotAlreadyCleanUp()
    {
        _sut.StopHostingOnDispose();

        await _gameManager.Received(1).StopHosting();
    }

    [Fact]
    public async Task StopHostingOnDispose_DoesNotRepeatCleanup_AfterSuccessfulNavigationCleanup()
    {
        AllowDialog();
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.HostDisconnected
        });

        _sut.StopHostingOnDispose();

        await _gameManager.Received(1).StopHosting();
    }

    [Fact]
    public async Task StopHostingOnDispose_RetriesCleanup_WhenRelayLockKeptHostingActive()
    {
        AllowDialog();
        _gameManager.IsOnlineServerRunning.Returns(true);
        _gameManager.RoomCode.Returns("ABCDEF");
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.HostDisconnected
        });

        _sut.StopHostingOnDispose();

        await _gameManager.Received(2).StopHosting();
    }

    [Fact]
    public async Task StopHostingOnDispose_RetriesCleanup_WhenStoppingHostingThrows()
    {
        var stopHostingCalls = 0;
        _gameManager.StopHosting().Returns(_ =>
        {
            stopHostingCalls++;
            if (stopHostingCalls == 1)
                throw new InvalidOperationException("stop failed");
            return Task.CompletedTask;
        });

        _sut.StopHostingOnDispose();
        await WaitForAsync(() => stopHostingCalls == 1);

        _sut.StopHostingOnDispose();
        await WaitForAsync(() => stopHostingCalls == 2);

        stopHostingCalls.ShouldBe(2);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "ABCDEF")]
    public async Task LeaveGame_WhenHostingRemainsActive_KeepsGameAndRetriesBeforeNavigating(
        bool isOnlineServerRunning,
        string? roomCode)
    {
        var player = Guid.NewGuid();
        _game.LocalPlayers.Returns([player]);
        _gameManager.IsOnlineServerRunning.Returns(isOnlineServerRunning);
        _gameManager.RoomCode.Returns(roomCode);
        _localizationService.GetString("Dialog_HostingShutdownFailed_Title").Returns("Could Not Stop Hosting");
        _localizationService.GetString("Dialog_HostingShutdownFailed_Message").Returns("Try again");
        ConfigureLeaveDialog(0);
        AllowDialog();

        await ((AsyncCommand)_sut.LeaveGameCommand).ExecuteAsync();

        _game.Received(1).LeaveGame(player);
        _game.DidNotReceive().Dispose();
        _currentGame.ShouldBeSameAs(_game);
        await _navigationService.DidNotReceive().NavigateToRootAsync();
        await _navigationService.Received(1).AskForActionAsync(
            "Could Not Stop Hosting", "Try again", Arg.Any<UiAction>());

        _gameManager.IsOnlineServerRunning.Returns(false);
        _gameManager.RoomCode.Returns((string?)null);

        await ((AsyncCommand)_sut.LeaveGameCommand).ExecuteAsync();

        _game.Received(1).LeaveGame(player);
        _game.Received(1).Dispose();
        _currentGame.ShouldBeNull();
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task NavigateToEndGame_OnVictory_WhenHostingShutdownFails_ShowsErrorBeforeResults()
    {
        var endGameViewModel = new EndGameViewModel(
            _localizationService,
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        _navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        _gameManager.IsOnlineServerRunning.Returns(true);
        _localizationService.GetString("Dialog_HostingShutdownFailed_Title").Returns("Could Not Stop Hosting");
        _localizationService.GetString("Dialog_HostingShutdownFailed_Message").Returns("Try again");
        AllowDialog();
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        await _sut.NavigateToEndGame();

        await _navigationService.Received(1).AskForActionAsync(
            "Could Not Stop Hosting", "Try again", Arg.Any<UiAction>());
        await _navigationService.Received(1).NavigateToViewModelAsync(endGameViewModel);
    }

    [Fact]
    public async Task NavigateToEndGame_WhenGameIsClearedDuringHostingStop_DoesNotNavigateToEndGame()
    {
        var endGameViewModel = new EndGameViewModel(
            _localizationService,
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        _navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        var stopStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _gameManager.StopHosting().Returns(_ =>
        {
            stopStarted.TrySetResult();
            return stopGate.Task;
        });
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        var navigateTask = _sut.NavigateToEndGame();
        await stopStarted.Task;
        // The player left during the host cleanup: the game was disposed and cleared.
        _game.IsDisposed.Returns(true);
        _currentGame = null;
        stopGate.SetResult();

        await navigateTask;

        await _navigationService.DidNotReceive().NavigateToViewModelAsync(Arg.Any<EndGameViewModel>());
    }

    [Fact]
    public async Task LeaveGame_WhenGuestConnectorAttached_DisconnectsBeforeNavigatingHome()
    {
        var player = Guid.NewGuid();
        _game.LocalPlayers.Returns([player]);
        ConfigureLeaveDialog(0);
        _sut.SetGuestGameConnector(_gameConnector);

        await ((AsyncCommand)_sut.LeaveGameCommand).ExecuteAsync();

        _game.Received(1).LeaveGame(player);
        await _gameConnector.Received(1).Disconnect(Arg.Any<CancellationToken>());
        _game.Received(1).Dispose();
        await _navigationService.Received(1).NavigateToRootAsync();
    }

    [Fact]
    public async Task NavigateToEndGame_OnVictory_DisconnectsGuestConnectorBeforeShowingResults()
    {
        var endGameViewModel = new EndGameViewModel(
            _localizationService,
            Substitute.For<IMechFactory>(),
            Substitute.For<IBattleValueCalculator>(), Substitute.For<IImageService>());
        _navigationService.GetNewViewModelAsync<EndGameViewModel>().Returns(endGameViewModel);
        _sut.SetGuestGameConnector(_gameConnector);
        await _sut.ProcessGameEnded(new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory
        });

        await _sut.NavigateToEndGame();

        await _gameConnector.Received(1).Disconnect(Arg.Any<CancellationToken>());
        await _gameManager.Received(1).StopHosting();
        await _navigationService.Received(1).NavigateToViewModelAsync(endGameViewModel);
    }

    [Fact]
    public async Task StopHostingOnDispose_WhenGuestConnectorAttached_DisconnectsGuestSession()
    {
        _sut.SetGuestGameConnector(_gameConnector);

        _sut.StopHostingOnDispose();

        await _gameConnector.Received(1).Disconnect(Arg.Any<CancellationToken>());
        await _gameManager.Received(1).StopHosting();
    }

    [Fact]
    public async Task StopHostingOnDispose_WhenGuestDisconnectThrows_LogsAndCompletes()
    {
        var logger = Substitute.For<ILogger>();
        _gameConnector.Disconnect(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException(new InvalidOperationException("disconnect failed")));
        var session = new BattleMapSessionLifecycleViewModel(
            _localizationService,
            () => _currentGame,
            game => _currentGame = game,
            () => _navigationService,
            () => _stateChangeNotifications.Add("changed"),
            logger: logger);
        session.SetGuestGameConnector(_gameConnector);

        session.StopHostingOnDispose();

        await WaitForAsync(() => logger.ReceivedCalls().Any());
    }

    private void AllowDialog(int actionIndex = 0)
    {
        _navigationService
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>())
            .Returns(ci => ((UiAction[])ci.Args()[2])[actionIndex]);
    }

    private void ConfigureLeaveDialog(int actionIndex)
    {
        _navigationService
            .AskForActionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<UiAction>(), Arg.Any<UiAction>())
            .Returns(ci => ((UiAction[])ci.Args()[2])[actionIndex]);
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Condition was not met in time");

            await Task.Delay(10);
        }
    }
}

using Sanet.MakaMek.Map.Factories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.SignalR.Client;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using System.Reactive.Subjects;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Dice;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Mechs.Falling;
using Sanet.MakaMek.Core.Models.Game.Mechanics.WeaponAttack;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Services.Transport.Relay;
using Sanet.Transport.Relay.Contracts;
using Sanet.Transport.SignalR.Client.Relay;
using Sanet.Transport;
using Sanet.Transport.SignalR.Client.Factories;
using Sanet.Transport.SignalR.Client.Publishers;
using Shouldly;
using Sanet.MakaMek.Core.Services.Logging.Factories;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Services.Logging;
using Sanet.MakaMek.Core.Utils;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Core.Tests.Models.Game;

public class GameManagerTests : IDisposable
{
    private const string RelayTicketValue = "relay-ticket";

    private readonly GameManager _sut;
    private readonly ICommandPublisher _commandPublisher;
    private readonly CommandTransportAdapter _transportAdapter;
    private readonly IGameFactory _gameFactory;
    private readonly ServerGame _serverGame;
    private readonly INetworkHostService _networkHostService;
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();
    private readonly ICommandLoggerFactory _commandLoggerFactory = Substitute.For<ICommandLoggerFactory>();
    private readonly ILogger<GameManager> _logger = Substitute.For<ILogger<GameManager>>();
    private readonly IOnlineStatusForwarder _forwarder = Substitute.For<IOnlineStatusForwarder>();
    private readonly IOnlineSessionLifetime _onlineSessionLifetime = Substitute.For<IOnlineSessionLifetime>();
    private readonly BehaviorSubject<ConnectionStatus> _forwarderSubject = new(ConnectionStatus.NotConnected);

    public GameManagerTests()
    {
        _commandPublisher = Substitute.For<ICommandPublisher>();
        // Use a real adapter with a mock publisher for testing AddPublisher calls
        var initialPublisher = Substitute.For<ITransportPublisher>(); 
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger<CommandTransportAdapter>().Returns(Substitute.For<ILogger<CommandTransportAdapter>>());
        _transportAdapter = new CommandTransportAdapter(loggerFactory, [initialPublisher]);
        _gameFactory = Substitute.For<IGameFactory>();
        _networkHostService = Substitute.For<INetworkHostService>();

        _forwarder.OnlineConnectionStatus.Returns(_forwarderSubject);

        _serverGame = CreateServerGame();
        _gameFactory.CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>()).Returns(_serverGame);
        _commandPublisher.Adapter.Returns(_transportAdapter);

        _sut = new GameManager(
            _commandPublisher,
            _gameFactory,
            _localizationService,
            _commandLoggerFactory,
            _logger,
            _onlineSessionLifetime,
            _networkHostService,
            onlineStatusForwarder: _forwarder);
    }

    private ServerGame CreateServerGame()
    {
        var rulesProvider = Substitute.For<IRulesProvider>();
        var mechFactory = Substitute.For<IMechFactory>();
        var diceRoller = Substitute.For<IDiceRoller>();
        var toHitCalculator = Substitute.For<IToHitCalculator>();
        var damageTransferCalculator = Substitute.For<IDamageTransferCalculator>();
        var criticalHitsCalculator = Substitute.For<ICriticalHitsCalculator>();
        var pilotingSkillCalculator = Substitute.For<IPilotingSkillCalculator>();
        var consciousnessCalculator = Substitute.For<IConsciousnessCalculator>();
        var heatEffectsCalculator = Substitute.For<IHeatEffectsCalculator>();
        var fallProcessor = Substitute.For<IFallProcessor>();

        return new ServerGame(rulesProvider,
            mechFactory,
            _commandPublisher,
            diceRoller,
            toHitCalculator,
            damageTransferCalculator,
            criticalHitsCalculator,
            Substitute.For<IHullBreachCalculator>(),
            pilotingSkillCalculator,
            consciousnessCalculator,
            heatEffectsCalculator,
            Substitute.For<IBattleValueCalculator>(),
            new PhysicalAttackEligibility(),
            Substitute.For<IPhysicalAttackCalculator>(),
            Substitute.For<IMovementAttackValidator>(),
            fallProcessor,
            Substitute.For<IWeaponAttackResolver>(),
            Substitute.For<IPhysicalAttackResolver>(),
            Substitute.For<ILogger<ServerGame>>(),
            new BattleTechPhaseManager());
    }
    
    private GameManager CreateSutWithNullHost() => new GameManager(
        _commandPublisher,
        _gameFactory,
        _localizationService,
        _commandLoggerFactory,
        _logger,
        _onlineSessionLifetime,
        onlineStatusForwarder: _forwarder);

    private GameManager CreateSutWithRelay(
        IRelayRoomClient relayRoomClient,
        IPublisherFactory relayPublisherFactory,
        INetworkHostService? networkHostService = null,
        ILogger<GameManager>? logger = null,
        string baseUrl = "http://hub.local",
        string apiKey = "api-key",
        IRelayHubConfigurationProvider? hubConfigurationProvider = null)
    {
        var provider = hubConfigurationProvider ?? Substitute.For<IRelayHubConfigurationProvider>();
        if (hubConfigurationProvider is null)
        {
            provider.GetActiveOptions().Returns(Task.FromResult(new RelayClientOptions
            {
                BaseUrl = baseUrl,
                ApiKey = apiKey
            }));
        }
        return new GameManager(
            _commandPublisher,
            _gameFactory,
            _localizationService,
            _commandLoggerFactory,
            logger ?? _logger,
            _onlineSessionLifetime,
            networkHostService,
            relayRoomClient,
            relayPublisherFactory,
            provider,
            _forwarder);
    }

    private static RelayClientPublisher CreateRelayPublisher(string roomCode, string relayTicket) =>
        new("http://hub.local/hubs/relay", roomCode, relayTicket, NullLogger<RelayClientPublisher>.Instance);

    private static RelayPublisherOptions RelayOptions(string roomCode) =>
        Arg.Is<RelayPublisherOptions>(options =>
            options.HubUrl == "http://hub.local/hubs/relay"
            && options.RoomCode == roomCode
            && options.RelayTicket == RelayTicketValue
            && options.TicketRefresh != null);

    [Fact]
    public async Task InitializeLobby_WithLanEnabled_AndNotRunning_StartsNetworkHostAndAddsPublisher()
    {
        // Arrange
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);

        // Act
        await _sut.InitializeLobby();

        // Assert
        await _networkHostService.Received(1).Start();
        _transportAdapter.TransportPublishers.Count.ShouldBe(2); // Initial mock + network publisher
        _transportAdapter.TransportPublishers.ShouldContain(networkPublisher);
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
    }
    
    [Fact]
    public async Task InitializeLobby_CreatesServerGame()
    {
        // Act
        await _sut.InitializeLobby();

        // Assert
        _sut.ServerGameId.ShouldNotBeNull();
    }

    [Fact]
    public async Task InitializeLobby_WhenCancelledWhileHostStartIsPending_StopsHostAndThrows()
    {
        // Arrange
        var startTcs = new TaskCompletionSource();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Start().Returns(startTcs.Task);
        _networkHostService.Publisher.Returns(Substitute.For<ITransportPublisher>());

        using var cts = new CancellationTokenSource();
        var initTask = _sut.InitializeLobby(cts.Token);

        // Act - cancel while Start() is still pending, then let Start complete
        await cts.CancelAsync();
        _networkHostService.IsRunning.Returns(true); // Host started despite cancellation
        startTcs.SetResult();

        // Assert
        await Should.ThrowAsync<OperationCanceledException>(() => initTask);
        await _networkHostService.Received(1).Stop();
        _transportAdapter.TransportPublishers.Count.ShouldBe(1); // Publisher not added
        _gameFactory.DidNotReceive().CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
    }

    [Fact]
    public async Task InitializeLobby_WithLanEnabled_AndNetworkPublisherIsNull_StartsNetworkHostButDoesNotAddPublisher()
    {
        // Arrange
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.CanStart.Returns(true);
        _networkHostService.Publisher.Returns((ITransportPublisher?)null);

        // Act
        await _sut.InitializeLobby();

        // Assert
        await _networkHostService.Received(1).Start();
        _transportAdapter.TransportPublishers.Count.ShouldBe(1); // Only the initial mock publisher
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
    }

    [Fact]
    public async Task InitializeLobby_WithLanEnabled_AndAlreadyRunning_DoesNotStartNetworkHost()
    {
        // Arrange
        _networkHostService.IsRunning.Returns(true);

        // Act
        await _sut.InitializeLobby();

        // Assert
        await _networkHostService.DidNotReceive().Start();
        _transportAdapter.TransportPublishers.Count.ShouldBe(1); // Only initial mock publisher
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
    }

    [Fact]
    public async Task InitializeLobby_WhenNetworkHostNotSupported_DoesNotStartNetworkHostOrAddPublisher()
    {
        // Arrange
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.CanStart.Returns(false);

        // Act
        await _sut.InitializeLobby();

        // Assert
        await _networkHostService.DidNotReceive().Start();
        _transportAdapter.TransportPublishers.Count.ShouldBe(1);
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
    }

    [Fact]
    public void GetLanServerAddress_WhenRunning_ReturnsHubUrl()
    {
        // Arrange
        var expectedUrl = "http://localhost:2439";
        _networkHostService.IsRunning.Returns(true);
        _networkHostService.HubUrl.Returns(expectedUrl);

        // Act
        var result = _sut.GetLanServerAddress();

        // Assert
        result.ShouldBe(expectedUrl);
    }

    [Fact]
    public void GetLanServerAddress_WhenNotRunning_ReturnsNull()
    {
        // Arrange
        _networkHostService.IsRunning.Returns(false);

        // Act
        var result = _sut.GetLanServerAddress();

        // Assert
        result.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsLanServerRunning_ReturnsCorrectValueFromNetworkHost(bool isRunning)
    {
        // Arrange
        _networkHostService.IsRunning.Returns(isRunning);

        // Act & Assert
        _sut.IsLanServerRunning.ShouldBe(isRunning);
    }

    [Fact]
    public void IsLanServerRunning_WhenHostIsNull_ReturnsFalse()
    {
        // Arrange
        var sutWithNullHost = CreateSutWithNullHost();

        // Act & Assert
        sutWithNullHost.IsLanServerRunning.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CanStartLanServer_ReturnsCorrectValueFromNetworkHost(bool canStart)
    {
        // Arrange
        _networkHostService.CanStart.Returns(canStart);

        // Act & Assert
        _sut.CanStartLanServer.ShouldBe(canStart);
    }

    [Fact]
    public void CanStartLanServer_WhenHostIsNull_ReturnsFalse()
    {
        // Arrange
        var sutWithNullHost = CreateSutWithNullHost();

        // Act & Assert
        sutWithNullHost.CanStartLanServer.ShouldBeFalse();
    }

    [Fact]
    public async Task StartServer_CalledMultipleTimes_StartsNetworkHostOnlyOnce()
    {
        // Arrange
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false); // Start as not running
        _networkHostService.Publisher.Returns(networkPublisher);

        // Act
        await _sut.InitializeLobby(); // First call, enable LAN
        _networkHostService.IsRunning.Returns(true);  // Simulate network host is now running
        await _sut.InitializeLobby(); // Second call

        // Assert
        await _networkHostService.Received(1).Start(); // Should only be called once
    }

    [Fact]
    public void Dispose_CallsNetworkHostDispose()
    {
        // Act
        _sut.Dispose();

        // Assert
        _networkHostService.Received(1).Dispose();
    }

    [Fact]
    public void Dispose_WhenHostIsNull_DoesNotThrow()
    {
        // Arrange
        var sutWithNullHost = CreateSutWithNullHost();

        // Act & Assert
        Should.NotThrow(sutWithNullHost.Dispose);
    }

    [Fact]
    public void Dispose_CalledMultipleTimes_DisposesHostOnlyOnce()
    {
        // Act
        _sut.Dispose();
        _sut.Dispose(); // Call again

        // Assert
        _networkHostService.Received(1).Dispose(); // Should still be called only once
    }

    [Fact]
    public async Task Dispose_WhenRemoveLanPublisherThrows_SwallowsAndContinues()
    {
        // Arrange - InitializeLobby sets _lanPublisher via network host
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);
        await _sut.InitializeLobby();

        // Make RemovePublisher throw
        var throwingAdapter = Substitute.For<ICommandTransportAdapter>();
        throwingAdapter.When(x => x.RemovePublisher(Arg.Any<ITransportPublisher>()))
            .Do(_ => throw new InvalidOperationException("adapter disposed"));
        _commandPublisher.Adapter.Returns(throwingAdapter);

        // Act & Assert - should not throw despite RemovePublisher failing
        Should.NotThrow(() => _sut.Dispose());
    }

    [Fact]
    public async Task SetBattleMap_CallsSetBattleMapOnServerGame()
    {
        // Arrange
        await _sut.InitializeLobby(); // Ensure _serverGame is created via factory
        var battleMap = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);

        // Act
        _serverGame.BattleMap.ShouldBeNull();
        _sut.SetBattleMap(battleMap);

        // Assert
        _serverGame.BattleMap.ShouldBe(battleMap); // Verify the map was set
        _serverGame.TurnPhase.ShouldBe(PhaseNames.Start); // SetBattleMap must not transition
    }

    [Fact]
    public async Task TryStartGame_DelegatesToServerGame()
    {
        // Arrange
        await _sut.InitializeLobby();
        var battleMap = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        var playerId = Guid.NewGuid();

        // The host player joins and becomes ready so the transition gate is met
        _serverGame.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Host",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        _serverGame.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });

        // Act - the map is set (broadcast only, no transition)...
        _sut.SetBattleMap(battleMap);
        _serverGame.TurnPhase.ShouldBe(PhaseNames.Start);

        // ...and TryStartGame is the explicit trigger for the phase transition
        _sut.TryStartGame();

        // Assert - the manager delegates to the server game which moves Start → Deployment
        _serverGame.TurnPhase.ShouldBe(PhaseNames.Deployment);
    }

    [Fact]
    public async Task IsGameStarted_ShouldBeFalse_WhileServerGameIsInStartPhase()
    {
        // Arrange
        await _sut.InitializeLobby();

        // Assert
        _sut.IsGameStarted.ShouldBeFalse();
    }

    [Fact]
    public async Task IsGameStarted_ShouldBeTrue_AfterServerGameLeavesStartPhase()
    {
        // Arrange
        await _sut.InitializeLobby();
        var battleMap = (BattleMap)new BattleMapFactory().CreateEmpty(10, 10);
        var playerId = Guid.NewGuid();
        _serverGame.HandleCommand(new JoinGameCommand
        {
            PlayerId = playerId,
            PlayerName = "Host",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        _serverGame.HandleCommand(new UpdatePlayerStatusCommand
        {
            PlayerId = playerId,
            GameOriginId = Guid.NewGuid(),
            PlayerStatus = PlayerStatus.Ready
        });

        // Act
        _sut.SetBattleMap(battleMap);
        _sut.TryStartGame();

        // Assert
        _sut.IsGameStarted.ShouldBeTrue();
    }

    [Fact]
    public void IsGameStarted_ShouldBeFalse_WhenNoServerGameExists()
    {
        _sut.IsGameStarted.ShouldBeFalse();
    }

    [Fact]
    public async Task InitializeLobby_SubscribesLoggerAndLogsOnReceivedCommand()
    {
        // Arrange
        var logger = Substitute.For<ICommandLogger>();
        _commandLoggerFactory.CreateLogger(_localizationService, _serverGame).Returns(logger);
        Action<IGameCommand>? capturedHandler = null;
        _commandPublisher
            .When(cp => cp.Subscribe(Arg.Any<Action<IGameCommand>>(), Arg.Any<ITransportPublisher>()))
            .Do(ci => capturedHandler = ci.Arg<Action<IGameCommand>>());

        // Act
        await _sut.InitializeLobby();

        // Assert subscription and factory usage
        _commandLoggerFactory.Received(1).CreateLogger(_localizationService, _serverGame);
        _commandPublisher.Received()
            .Subscribe(Arg.Any<Action<IGameCommand>>(), Arg.Any<ITransportPublisher>());
        capturedHandler.ShouldNotBeNull();

        // When publisher invokes handler, logger.Log should be called
        var cmd = Substitute.For<IGameCommand>();
        capturedHandler!(cmd);
        logger.Received(1).Log(cmd);
    }

    [Fact]
    public async Task InitializeLobby_SafeLog_SwallowsLoggerExceptions()
    {
        // Arrange
        var logger = Substitute.For<ICommandLogger>();
        _commandLoggerFactory.CreateLogger(_localizationService, _serverGame).Returns(logger);
        Action<IGameCommand>? capturedHandler = null;
        _commandPublisher
            .When(cp => cp.Subscribe(Arg.Any<Action<IGameCommand>>(), Arg.Any<ITransportPublisher>()))
            .Do(ci => capturedHandler = ci.Arg<Action<IGameCommand>>());
        await _sut.InitializeLobby();
        capturedHandler.ShouldNotBeNull();
        var cmd = Substitute.For<IGameCommand>();
        logger
            .When(l => l.Log(cmd))
            .Do(_ => throw new Exception("Logger failure"));

        // Act & Assert: handler should not throw despite logger throwing
        Should.NotThrow(() => capturedHandler!(cmd));
        logger.Received(1).Log(cmd);
    }

    [Fact]
    public async Task InitializeLobby_CalledMultipleTimes_UnsubscribesLoggerBeforeResubscribing()
    {
        // Arrange
        var logger = Substitute.For<ICommandLogger>();
        _commandLoggerFactory.CreateLogger(_localizationService, _serverGame).Returns(logger);

        // Act
        await _sut.InitializeLobby();
        await _sut.InitializeLobby();

        // Assert
        _commandPublisher.Received()
            .Subscribe(Arg.Any<Action<IGameCommand>>(), Arg.Any<ITransportPublisher>());
        _commandLoggerFactory.Received(2).CreateLogger(_localizationService, _serverGame);
        _commandPublisher.Received().Unsubscribe(Arg.Any<Action<IGameCommand>>());
    }

    [Fact]
    public async Task InitializeLocalLobby_CreatesServerGame()
    {
        // Act
        await _sut.InitializeLocalLobby();

        // Assert
        _sut.ServerGameId.ShouldNotBeNull();
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
    }

    [Fact]
    public async Task InitializeLocalLobby_WhenCancelledDuringReset_ReturnsFalseAndDoesNotCreateServerGame()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        _networkHostService.IsRunning.Returns(true);
        _networkHostService.Stop().Returns(_ =>
        {
            cts.Cancel();
            return Task.CompletedTask;
        });
        // Act
        var result = await _sut.InitializeLocalLobby(cts.Token);

        // Assert
        result.ShouldBeFalse();
        _gameFactory.DidNotReceive().CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
        _sut.ServerGameId.ShouldBeNull();
    }

    [Fact]
    public async Task SetServerConfig_AppliesConfigToTheEmptyLiveServerGame()
    {
        await _sut.InitializeLocalLobby();
        var config = new GameServerConfig { MaxBattleValuePerPlayer = 3000 };

        _sut.SetServerConfig(config);

        _serverGame.ServerConfig.ShouldBe(config);
    }

    [Fact]
    public async Task SetServerConfig_BeforeLobbyInitialization_IsPassedWhenCreatingTheServerGame()
    {
        var config = new GameServerConfig { MaxBattleValuePerPlayer = 3000 };

        _sut.SetServerConfig(config);
        await _sut.InitializeLocalLobby();

        _gameFactory.Received(1).CreateServerGame(_commandPublisher,
            Arg.Is<GameServerConfig?>(passed => passed == config));
    }

    [Fact]
    public void SetServerConfig_WhenLiveGameHasPlayers_RecordsConfigForTheNextServerGame()
    {
        var host = new ServerGameHost(_commandPublisher, _gameFactory, _localizationService, _commandLoggerFactory);
        host.Create();
        _serverGame.HandleCommand(new JoinGameCommand
        {
            PlayerId = Guid.NewGuid(),
            PlayerName = "Player1",
            GameOriginId = Guid.NewGuid(),
            Units = [],
            Tint = "#FF0000",
            PilotAssignments = []
        });
        var config = new GameServerConfig { MaxBattleValuePerPlayer = 5000 };

        host.SetServerConfig(config);

        _serverGame.ServerConfig.ShouldBe(GameServerConfig.Unlimited);
        host.DisposeGame();
        _gameFactory.ClearReceivedCalls();
        host.Create();
        _gameFactory.Received(1).CreateServerGame(_commandPublisher,
            Arg.Is<GameServerConfig?>(passed => passed == config));
    }

    [Fact]
    public async Task InitializeLocalLobby_DoesNotStartLanHost()
    {
        // Act
        await _sut.InitializeLocalLobby();

        // Assert
        await _networkHostService.DidNotReceive().Start();
    }

    [Fact]
    public async Task InitializeLocalLobby_DoesNotAddLanPublisher()
    {
        // Arrange
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);

        // Act
        await _sut.InitializeLocalLobby();

        // Assert
        _transportAdapter.TransportPublishers.Count.ShouldBe(1); // Only initial publisher
        _transportAdapter.TransportPublishers.ShouldNotContain(networkPublisher);
    }

    [Fact]
    public async Task StopHosting_StopsLanHost()
    {
        // Arrange
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);
        await _sut.InitializeLobby();
        _networkHostService.IsRunning.Returns(true);

        // Act
        await _sut.StopHosting();

        // Assert
        await _networkHostService.Received(1).Stop();
    }

    [Fact]
    public async Task StopHosting_RemovesLanPublisherFromAdapter()
    {
        // Arrange
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);
        await _sut.InitializeLobby();
        _transportAdapter.TransportPublishers.ShouldContain(networkPublisher);
        _networkHostService.IsRunning.Returns(true);

        // Act
        await _sut.StopHosting();

        // Assert
        _transportAdapter.TransportPublishers.ShouldNotContain(networkPublisher);
    }

    [Fact]
    public async Task StopHosting_ClosesOnlineRoom()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();
        sut.IsOnlineServerRunning.ShouldBeTrue();

        // Act
        await sut.StopHosting();

        // Assert
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        sut.IsOnlineServerRunning.ShouldBeFalse();
    }

    [Fact]
    public async Task StopHosting_WhenRelayLockFails_RetainsRetryableStateAndRetriesOnNextStop()
    {
        // Arrange
        var (sut, relayRoomClient, publisher) = await CreateOnlineHostWithLockResult(
            RoomOperationResult.Failed(new RelayClientError(RelayClientErrorCode.Unknown, "Lock failed")));

        // Act
        await sut.StopHosting();

        // Assert - state is retained so the lock can be retried
        sut.IsOnlineServerRunning.ShouldBeTrue();
        _transportAdapter.TransportPublishers.ShouldContain(publisher);

        // Arrange - next lock attempt succeeds
        relayRoomClient.Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());

        // Act
        await sut.StopHosting();

        // Assert - cleanup retried the lock and completed the shutdown
        await relayRoomClient.Received(2).Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        sut.IsOnlineServerRunning.ShouldBeFalse();
        _transportAdapter.TransportPublishers.ShouldNotContain(publisher);
    }

    [Fact]
    public async Task InitializeLocalLobby_WhenRelayLockFails_PreservesRelayStateAndRetriesOnNextCall()
    {
        // Arrange
        var (sut, relayRoomClient, publisher) = await CreateOnlineHostWithLockResult(
            RoomOperationResult.Failed(new RelayClientError(RelayClientErrorCode.Unknown, "Lock failed")));
        _gameFactory.CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>()).Returns(_serverGame);

        // Act
        await sut.InitializeLocalLobby();

        // Assert - relay state preserved, no reset performed
        sut.IsOnlineServerRunning.ShouldBeTrue();
        _transportAdapter.TransportPublishers.ShouldContain(publisher);
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>()); // only the one from InitializeLobbyOnline

        // Arrange - next lock attempt succeeds
        relayRoomClient.Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());

        // Act
        await sut.InitializeLocalLobby();

        // Assert - retry locked the room and completed the local lobby reset
        await relayRoomClient.Received(2).Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        _transportAdapter.TransportPublishers.ShouldNotContain(publisher);
        sut.ServerGameId.ShouldNotBeNull();
    }

    private async Task<(GameManager Sut, IRelayRoomClient RelayRoomClient, ITransportPublisher Publisher)> CreateOnlineHostWithLockResult(
        RoomOperationResult lockResult)
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(lockResult);
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();
        sut.IsOnlineServerRunning.ShouldBeTrue();
        return (sut, relayRoomClient, publisher);
    }

    [Fact]
    public async Task StopHosting_WhenHosted_DisposesServerGameAndCommandLogger()
    {
        var commandLogger = Substitute.For<ICommandLogger>();
        _commandLoggerFactory.CreateLogger(_localizationService, _serverGame).Returns(commandLogger);
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());

        await sut.StopHosting();

        _serverGame.IsDisposed.ShouldBeTrue();
        sut.IsGameStarted.ShouldBeFalse();
        commandLogger.Received(1).Dispose();
    }

    [Fact]
    public async Task StopHosting_WhenRelayLockFails_KeepsServerGameForRetry()
    {
        var (sut, relayRoomClient, _) = await CreateOnlineHostWithLockResult(
            RoomOperationResult.Failed(new RelayClientError(RelayClientErrorCode.Unknown, "Lock failed")));

        await sut.StopHosting();

        _serverGame.IsDisposed.ShouldBeFalse();

        relayRoomClient.Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());

        await sut.StopHosting();

        _serverGame.IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task StopHosting_ThenInitializeLocalLobby_CreatesFreshServerGame()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());
        await sut.StopHosting();
        _serverGame.IsDisposed.ShouldBeTrue();
        var freshServerGame = CreateServerGame();
        _gameFactory.CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>()).Returns(freshServerGame);

        var initialized = await sut.InitializeLocalLobby();

        initialized.ShouldBeTrue();
        _serverGame.IsDisposed.ShouldBeTrue("the previous server game must stay disposed");
        freshServerGame.IsDisposed.ShouldBeFalse();
        sut.ServerGameId.ShouldBe(freshServerGame.Id);
    }

    [Fact]
    public async Task StopHosting_CalledTwice_DoesNotThrow()
    {
        // Arrange
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);
        await _sut.InitializeLobby();
        _networkHostService.IsRunning.Returns(true);

        // Act & Assert
        await Should.NotThrowAsync(() => _sut.StopHosting());
        await Should.NotThrowAsync(() => _sut.StopHosting());
    }

    [Fact]
    public async Task StopHosting_WhenNothingRunning_DoesNotThrow()
    {
        // Act & Assert
        await Should.NotThrowAsync(() => _sut.StopHosting());
    }

    [Fact]
    public async Task Dispose_DisposesCommandLogger()
    {
        // Arrange
        var logger = Substitute.For<ICommandLogger>();
        _commandLoggerFactory.CreateLogger(_localizationService, _serverGame).Returns(logger);
        await _sut.InitializeLobby();

        // Act
        await _sut.DisposeAsync();

        // Assert
        logger.Received(1).Dispose();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenRelayNotConfigured_SetsConfigurationError()
    {
        var sut = CreateSutWithNullHost();

        await sut.InitializeLobbyOnline();

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.Received(1).Release();
        sut.OnlineError.ShouldNotBeNull();
        sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.ConfigurationError);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        _gameFactory.DidNotReceive().CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenActiveBaseUrlIsBlank_SetsConfigurationError()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, baseUrl: "   ");

        await sut.InitializeLobbyOnline();

        sut.OnlineError.ShouldNotBeNull();
        sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.ConfigurationError);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        await relayRoomClient.DidNotReceive().Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenCreateRoomFails_SetsErrorAndDisposesServerGame()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        var error = new RelayClientError(RelayClientErrorCode.HubAtCapacity, "Hub is full");
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Failed(error));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();

        sut.OnlineError.ShouldBe(error);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        sut.ServerGameId.ShouldBeNull();
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
        await relayRoomClient.DidNotReceive().Ready(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenCreateRoomResultMissingGameInfo_SetsErrorAndDisposesServerGame()
    {
        // Arrange - a success response without the echoed game identity cannot be trusted to host
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(new RoomSessionResult(true, "ABCDEF", "session-token", "Host", Guid.NewGuid(), null, null));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        // Act
        await sut.InitializeLobbyOnline();

        // Assert
        sut.OnlineError.ShouldNotBeNull();
        sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.Unknown);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        sut.ServerGameId.ShouldBeNull();
        await relayRoomClient.DidNotReceive().Ready(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_CreatesRoomWithServerGameIdAsHostGameId()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(
                roomCode, sessionToken, "Host", Guid.NewGuid(), RelayGameInfoFactory.Create(_serverGame.Id)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        // Act
        await sut.InitializeLobbyOnline();

        // Assert - the room advertises this game instance as its host so joiners can attribute
        // host-originated commands to it
        await relayRoomClient.Received(1).Create(
            RelayGameInfoFactory.Create(_serverGame.Id), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenCreateRoomSucceeds_StartsOnlineServerAndSetsRoomCode()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        var networkHostService = Substitute.For<INetworkHostService>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, networkHostService);

        await sut.InitializeLobbyOnline();

        sut.RoomCode.ShouldBe(roomCode);
        sut.IsOnlineServerRunning.ShouldBeTrue();
        sut.OnlineError.ShouldBeNull();
        _gameFactory.Received(1).CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());
        _transportAdapter.TransportPublishers.ShouldContain(publisher);
        await relayRoomClient.Received(1).Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        await networkHostService.DidNotReceive().Start();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenActiveHubChangesDuringInit_PinsRoomLifecycleToOriginallySelectedHub()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        var originalOptions = new RelayClientOptions { BaseUrl = "http://hub.local", ApiKey = "api-key" };
        var changedOptions = new RelayClientOptions { BaseUrl = "http://other-hub.local", ApiKey = "other-key" };
        var hubConfigurationProvider = Substitute.For<IRelayHubConfigurationProvider>();
        hubConfigurationProvider.GetActiveOptions()
            .Returns(Task.FromResult(originalOptions), Task.FromResult(changedOptions));
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, hubConfigurationProvider: hubConfigurationProvider);

        // Act - host a room, then lock it; the active hub changes between provider reads
        await sut.InitializeLobbyOnline();
        await sut.LockOnlineRoom();

        // Assert - Create, Ready, Lock and the publisher all stay on the hub that was
        // selected when hosting began, even though the provider returns a different value now
        await relayRoomClient.Received(1).Create(
            RelayGameInfoFactory.Create(_serverGame.Id), Arg.Any<CancellationToken>(), originalOptions);
        await relayRoomClient.Received(1).Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), originalOptions);
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), originalOptions);
        await relayPublisherFactory.Received(1)
            .Create(RelayOptions(roomCode), Arg.Any<CancellationToken>());
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenReadyFails_ClearsStateAndDisposesServerGame()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var readyError = new RelayClientError(RelayClientErrorCode.HostNotReady, "Host did not confirm ready");
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Failed(readyError));
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();

        sut.OnlineError.ShouldBe(readyError);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        sut.ServerGameId.ShouldBeNull();
        _transportAdapter.TransportPublishers.ShouldNotContain(publisher);
        // Verify LockAsync was called as best-effort cleanup
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenRelayTicketFails_SetsErrorAndCleansUp()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var ticketError = new RelayClientError(RelayClientErrorCode.Unknown, "No ticket");
        relayRoomClient.GetRelayTicket(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Failed(ticketError));
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();

        sut.OnlineError.ShouldBe(ticketError);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        sut.ServerGameId.ShouldBeNull();
        await relayPublisherFactory.DidNotReceive().Create(
            Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>());
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenPublisherFactoryThrows_SetsErrorAndCleansUp()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var playerId = Guid.NewGuid();
        var hostId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", playerId, RelayGameInfoFactory.Create(hostId)));
        relayPublisherFactory.Create(Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("boom"));
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.Received(1).Release();
        sut.OnlineError.ShouldNotBeNull();
        sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.Unknown);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        sut.ServerGameId.ShouldBeNull();
        // Verify LockAsync was called as best-effort cleanup
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenLockThrowsDuringFailureCleanup_SwallowsAndCleansUp()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var readyError = new RelayClientError(RelayClientErrorCode.HostNotReady, "Host did not confirm ready");
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Failed(readyError));
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .ThrowsAsync(new HttpRequestException("relay unreachable"));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();

        sut.OnlineError.ShouldBe(readyError);
        sut.RoomCode.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        sut.ServerGameId.ShouldBeNull();
        _transportAdapter.TransportPublishers.ShouldNotContain(publisher);
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task Dispose_WhenOnlineServerRunning_DisposesRelayPublisher()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();
        sut.IsOnlineServerRunning.ShouldBeTrue();

        await sut.DisposeAsync();

        sut.IsOnlineServerRunning.ShouldBeFalse();
        publisher.State.ShouldBe(HubConnectionState.Disconnected);
        _transportAdapter.TransportPublishers.ShouldNotContain(publisher);
    }

    [Fact]
    public async Task InitializeLobbyOnline_CalledTwice_RemovesPreviousPublisherBeforeInstallingNewOne()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var firstPublisher = CreateRelayPublisher(roomCode, sessionToken);
        var secondPublisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(firstPublisher), Task.FromResult<ITransportPublisher>(secondPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();
        _transportAdapter.TransportPublishers.ShouldContain(firstPublisher);

        await sut.InitializeLobbyOnline();

        _transportAdapter.TransportPublishers.ShouldNotContain(firstPublisher);
        _transportAdapter.TransportPublishers.ShouldContain(secondPublisher);
        firstPublisher.State.ShouldBe(HubConnectionState.Disconnected);
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenCancelled_CleansUpAndRethrows()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.When(x => x.Create(
                Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>()))
            .Do(_ => cts.Cancel());
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Throws<OperationCanceledException>();
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await Should.ThrowAsync<OperationCanceledException>(
            () => sut.InitializeLobbyOnline(cts.Token));

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.Received(1).Release();
        sut.RoomCode.ShouldBeNull();
        sut.ServerGameId.ShouldBeNull();
        sut.IsOnlineServerRunning.ShouldBeFalse();
        sut.OnlineError.ShouldBeNull();
        _transportAdapter.TransportPublishers.ShouldNotContain(publisher);
        // Verify LockAsync was called as best-effort cleanup
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_CalledTwice_WhenRemovePublisherThrows_SwallowsAndContinues()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var firstPublisher = CreateRelayPublisher(roomCode, sessionToken);
        var secondPublisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(firstPublisher), Task.FromResult<ITransportPublisher>(secondPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();
        sut.IsOnlineServerRunning.ShouldBeTrue();

        // Make RemovePublisher throw so the swallow-catch in RemoveAndDisposeOnlinePublisherAsync runs
        var throwingAdapter = Substitute.For<ICommandTransportAdapter>();
        throwingAdapter.When(x => x.RemovePublisher(Arg.Any<ITransportPublisher>()))
            .Do(_ => throw new InvalidOperationException("boom"));
        _commandPublisher.Adapter.Returns(throwingAdapter);

        await Should.NotThrowAsync(() => sut.InitializeLobbyOnline());

        sut.RoomCode.ShouldBe(roomCode);
        sut.IsOnlineServerRunning.ShouldBeTrue();
        firstPublisher.State.ShouldBe(HubConnectionState.Disconnected);
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task LockOnlineRoomAsync_WhenNoOnlineRoomActive_ReturnsTrue()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        // Act
        var result = await sut.LockOnlineRoom();

        // Assert
        result.ShouldBeTrue();
        await relayRoomClient.DidNotReceive().Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
    }

    [Fact]
    public async Task LockOnlineRoomAsync_WhenOnlineRoomActive_LocksRoomAndClearsStateAndReturnsTrue()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();
        sut.RoomCode.ShouldBe(roomCode);

        // Act
        var result = await sut.LockOnlineRoom();

        // Assert
        result.ShouldBeTrue();
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        sut.RoomCode.ShouldBeNull();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task LockOnlineRoomAsync_CalledTwice_OnlyLocksRoomOnce()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();

        // Act - lock twice; second call should be a no-op (room already locked / state cleared)
        var result1 = await sut.LockOnlineRoom();
        var result2 = await sut.LockOnlineRoom();

        // Assert
        result1.ShouldBeTrue();
        result2.ShouldBeTrue();
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenLockOnlineRoomFails_AbortsAndSetsError()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .ThrowsAsync(new InvalidOperationException("boom"));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();
        sut.RoomCode.ShouldBe(roomCode);

        // Act - try to initialize again, which should try to lock the existing room and fail
        await sut.InitializeLobbyOnline();

        // Assert - should have set an error and not cleared the room code
        sut.OnlineError.ShouldNotBeNull();
        sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.Unknown);
        sut.RoomCode.ShouldBe(roomCode);
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task LockOnlineRoomAsync_WhenLockThrows_ReturnsFalseAndDoesNotClearState()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .ThrowsAsync(new InvalidOperationException("boom"));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var logger = Substitute.For<ILogger<GameManager>>();
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, logger: logger);
        await sut.InitializeLobbyOnline();

        // Act & Assert - lock should return false and not throw
        var result = await sut.LockOnlineRoom();
        result.ShouldBeFalse();

        // State is not cleared since the lock call failed, allowing a retry
        sut.RoomCode.ShouldBe(roomCode);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
        await sut.DisposeAsync();
    }

[Fact]
    public async Task LockOnlineRoomAsync_WhenCancelled_ReturnsFalseAndDoesNotClearState()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .ThrowsAsync(new OperationCanceledException());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var logger = Substitute.For<ILogger<GameManager>>();
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, logger: logger);
        await sut.InitializeLobbyOnline();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act & Assert - a cancelled lock should return false without throwing
        var result = await sut.LockOnlineRoom(cts.Token);
        result.ShouldBeFalse();

        // State is preserved so the lock can be retried once the token is usable again
        sut.RoomCode.ShouldBe(roomCode);
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task LockOnlineRoomAsync_WhenLockReturnsFailed_ReturnsFalseAndDoesNotClearState()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var lockError = new RelayClientError(RelayClientErrorCode.Unknown, "Lock failed");
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Failed(lockError));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var logger = Substitute.For<ILogger<GameManager>>();
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, logger: logger);
        await sut.InitializeLobbyOnline();

        // Act
        var result = await sut.LockOnlineRoom();

        // Assert - lock should return false without clearing state
        result.ShouldBeFalse();
        sut.RoomCode.ShouldBe(roomCode);
        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Is<Exception?>(ex => ex == null),
            Arg.Any<Func<object, Exception?, string>>());
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task DisposeAsync_LocksOnlineRoomBeforeDisposingPublisher()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();

        // Act
        await sut.DisposeAsync();

        // Assert
        await relayRoomClient.Received(1).Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>());
        sut.RoomCode.ShouldBeNull();
    }

    [Fact]
    public async Task DisposeAsync_WhenPublisherDisposeAsyncThrows_SwallowsException()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var throwingPublisher = Substitute.For<ITransportPublisher, IAsyncDisposable>();
        ((IAsyncDisposable)throwingPublisher).When(x => x.DisposeAsync())
            .Throw(new InvalidOperationException("dispose boom"));
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(throwingPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();
        sut.IsOnlineServerRunning.ShouldBeTrue();

        // Act & Assert - DisposeAsync should not throw even though the publisher's dispose does
        await Should.NotThrowAsync(() => sut.DisposeAsync().AsTask());
        await ((IAsyncDisposable)throwingPublisher).Received(1).DisposeAsync();
        sut.IsOnlineServerRunning.ShouldBeFalse();
    }

    [Fact]
    public async Task InitializeLobby_ThenOnline_RemovesLanPublisherAndStopsHost()
    {
        // Arrange - create a SUT with both relay and network host support
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var relayPublisher = CreateRelayPublisher(roomCode, relayTicket: RelayTicketValue);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(relayPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, _networkHostService);

        // Start in LAN mode
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);
        await sut.InitializeLobby();
        _transportAdapter.TransportPublishers.ShouldContain(networkPublisher);
        // Simulate host has started
        _networkHostService.IsRunning.Returns(true);

        // Act - transition to online
        await sut.InitializeLobbyOnline();

        // Assert - LAN publisher removed, relay publisher added, host stopped
        _transportAdapter.TransportPublishers.ShouldNotContain(networkPublisher);
        _transportAdapter.TransportPublishers.ShouldContain(relayPublisher);
        await _networkHostService.Received(1).Stop();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_ThenLan_RemovesRelayPublisherAndAddsLan()
    {
        // Arrange - set up online first
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var relayPublisher = CreateRelayPublisher(roomCode, relayTicket: RelayTicketValue);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(relayPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, _networkHostService);

        await sut.InitializeLobbyOnline();
        _transportAdapter.TransportPublishers.ShouldContain(relayPublisher);

        // Arrange - set up LAN publisher
        var lanPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(lanPublisher);

        // Act
        await sut.InitializeLobby();

        // Assert
        _transportAdapter.TransportPublishers.ShouldNotContain(relayPublisher);
        _transportAdapter.TransportPublishers.ShouldContain(lanPublisher);
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobby_ThenOnline_AdapterContainsLocalAndRelayPublishersOnly()
    {
        // Arrange - create a SUT with both relay and network host support
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var relayPublisher = CreateRelayPublisher(roomCode, relayTicket: RelayTicketValue);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(relayPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, _networkHostService);

        // Start in LAN mode
        var networkPublisher = Substitute.For<ITransportPublisher>();
        _networkHostService.CanStart.Returns(true);
        _networkHostService.IsRunning.Returns(false);
        _networkHostService.Publisher.Returns(networkPublisher);
        await sut.InitializeLobby();
        _transportAdapter.TransportPublishers.ShouldContain(networkPublisher);
        // Simulate host has started
        _networkHostService.IsRunning.Returns(true);

        // Act - transition to online
        await sut.InitializeLobbyOnline();

        // Assert - only the local-loopback publisher and relay publisher remain;
        // the LAN publisher was removed, guaranteeing single delivery of host-local commands
        _transportAdapter.TransportPublishers.ShouldNotContain(networkPublisher);
        _transportAdapter.TransportPublishers.ShouldContain(relayPublisher);
        _transportAdapter.TransportPublishers.Count.ShouldBe(2); // initial local + relay
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task RemoveLanPublisher_WhenRemovePublisherThrows_LogsDebugAndDoesNotThrow()
    {
        // Arrange - fully isolated setup
        var commandPublisher = Substitute.For<ICommandPublisher>();
        var initialPublisher = Substitute.For<ITransportPublisher>();
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger<CommandTransportAdapter>().Returns(Substitute.For<ILogger<CommandTransportAdapter>>());
        var adapter = new CommandTransportAdapter(loggerFactory, [initialPublisher]);
        commandPublisher.Adapter.Returns(adapter);
        var gameFactory = Substitute.For<IGameFactory>();
        var networkHostService = Substitute.For<INetworkHostService>();
        var logger = Substitute.For<ILogger<GameManager>>();
        var gameManager = new GameManager(
            commandPublisher, gameFactory, _localizationService, _commandLoggerFactory,
            logger, _onlineSessionLifetime, networkHostService);

        var networkPublisher = Substitute.For<ITransportPublisher>();
        networkHostService.CanStart.Returns(true);
        networkHostService.IsRunning.Returns(false);
        networkHostService.Publisher.Returns(networkPublisher);
        await gameManager.InitializeLobby();
        adapter.TransportPublishers.ShouldContain(networkPublisher);

        // Now make the adapter throw on RemovePublisher
        var throwingAdapter = Substitute.For<ICommandTransportAdapter>();
        throwingAdapter.TransportPublishers.Returns(adapter.TransportPublishers);
        throwingAdapter.When(x => x.RemovePublisher(Arg.Any<ITransportPublisher>()))
            .Do(_ => throw new InvalidOperationException("adapter boom"));
        commandPublisher.Adapter.Returns(throwingAdapter);

        // Act - InitializeLobby calls ResetForNewGame which calls RemoveLanPublisherAndStopHost
        await Should.NotThrowAsync(() => gameManager.InitializeLobby());

        // Assert
        logger.Received().Log(
            LogLevel.Debug,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task StopHost_WhenStopThrows_LogsDebugAndDoesNotThrow()
    {
        // Arrange - fully isolated setup
        var commandPublisher = Substitute.For<ICommandPublisher>();
        var initialPublisher = Substitute.For<ITransportPublisher>();
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger<CommandTransportAdapter>().Returns(Substitute.For<ILogger<CommandTransportAdapter>>());
        var adapter = new CommandTransportAdapter(loggerFactory, [initialPublisher]);
        commandPublisher.Adapter.Returns(adapter);
        var gameFactory = Substitute.For<IGameFactory>();
        var networkHostService = Substitute.For<INetworkHostService>();
        var logger = Substitute.For<ILogger<GameManager>>();
        var gameManager = new GameManager(
            commandPublisher, gameFactory, _localizationService, _commandLoggerFactory,
            logger, _onlineSessionLifetime, networkHostService);

        var networkPublisher = Substitute.For<ITransportPublisher>();
        networkHostService.CanStart.Returns(true);
        networkHostService.IsRunning.Returns(false);
        networkHostService.Publisher.Returns(networkPublisher);
        await gameManager.InitializeLobby();
        networkHostService.IsRunning.Returns(true);
        networkHostService.Stop().ThrowsAsync(new InvalidOperationException("stop boom"));

        // Act & Assert - should not throw even though Stop throws
        await Should.NotThrowAsync(() => gameManager.InitializeLobby());
        logger.Received().Log(
            LogLevel.Debug,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task DisposeAsync_WhenRemoveLanPublisherThrows_LogsDebugAndDoesNotThrow()
    {
        // Arrange - fully isolated setup
        var commandPublisher = Substitute.For<ICommandPublisher>();
        var initialPublisher = Substitute.For<ITransportPublisher>();
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger<CommandTransportAdapter>().Returns(Substitute.For<ILogger<CommandTransportAdapter>>());
        var adapter = new CommandTransportAdapter(loggerFactory, [initialPublisher]);
        commandPublisher.Adapter.Returns(adapter);
        var gameFactory = Substitute.For<IGameFactory>();
        var networkHostService = Substitute.For<INetworkHostService>();
        var logger = Substitute.For<ILogger<GameManager>>();
        var gameManager = new GameManager(
            commandPublisher, gameFactory, _localizationService, _commandLoggerFactory,
            logger, _onlineSessionLifetime, networkHostService);

        var networkPublisher = Substitute.For<ITransportPublisher>();
        networkHostService.CanStart.Returns(true);
        networkHostService.IsRunning.Returns(false);
        networkHostService.Publisher.Returns(networkPublisher);
        await gameManager.InitializeLobby();
        networkHostService.IsRunning.Returns(true);

        // Make the adapter throw on RemovePublisher
        var throwingAdapter = Substitute.For<ICommandTransportAdapter>();
        throwingAdapter.TransportPublishers.Returns(adapter.TransportPublishers);
        throwingAdapter.When(x => x.RemovePublisher(Arg.Any<ITransportPublisher>()))
            .Do(_ => throw new InvalidOperationException("adapter boom"));
        commandPublisher.Adapter.Returns(throwingAdapter);

        // Act & Assert
        await Should.NotThrowAsync(() => gameManager.DisposeAsync().AsTask());
        logger.Received().Log(
            LogLevel.Debug,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task InitializeLobbyOnline_StartsHostingLifetimeBeforeFirstAsyncHostingStep()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        var provider = Substitute.For<IRelayHubConfigurationProvider>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var lifetimeStarted = false;
        var lifetimeStartedBeforeOptions = false;
        _onlineSessionLifetime.When(x => x.Acquire(OnlineSessionRole.Host)).Do(_ => lifetimeStarted = true);
        provider.GetActiveOptions().Returns(_ =>
        {
            lifetimeStartedBeforeOptions = lifetimeStarted;
            return Task.FromResult(new RelayClientOptions
            {
                BaseUrl = "http://hub.local",
                ApiKey = "api-key"
            });
        });
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Substitute.For<ITransportPublisher>()));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, hubConfigurationProvider: provider);

        await sut.InitializeLobbyOnline();

        lifetimeStartedBeforeOptions.ShouldBeTrue();
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.DidNotReceive().Release();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenHosted_KeepsHostingLifetimeActive()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.DidNotReceive().Release();

        await sut.DisposeAsync();
    }

    [Fact]
    public async Task StopHosting_WhenRelayLockFails_KeepsHostingLifetimeActiveUntilRetrySucceeds()
    {
        var (sut, relayRoomClient, _) = await CreateOnlineHostWithLockResult(
            RoomOperationResult.Failed(new RelayClientError(RelayClientErrorCode.Unknown, "Lock failed")));

        await sut.StopHosting();

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.DidNotReceive().Release();

        relayRoomClient.Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());

        await sut.StopHosting();

        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task InitializeLobbyOnline_WhenLockFails_KeepsHostingLifetimeActive()
    {
        var (sut, relayRoomClient, _) = await CreateOnlineHostWithLockResult(
            RoomOperationResult.Failed(new RelayClientError(RelayClientErrorCode.Unknown, "Lock failed")));
        _onlineSessionLifetime.ClearReceivedCalls();

        await sut.InitializeLobbyOnline();

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.DidNotReceive().Release();

        relayRoomClient.Lock(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        await sut.StopHosting();

        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task StopHosting_DuringPendingOnlineInitialization_WaitsForHostingToFinishBeforeReleasingLifetime()
    {
        var optionsTcs = new TaskCompletionSource<RelayClientOptions>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = Substitute.For<IRelayHubConfigurationProvider>();
        provider.GetActiveOptions().Returns(optionsTcs.Task);
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory, hubConfigurationProvider: provider);

        var initialization = sut.InitializeLobbyOnline();
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);

        var stopTask = sut.StopHosting();

        stopTask.IsCompleted.ShouldBeFalse();
        _onlineSessionLifetime.DidNotReceive().Release();

        optionsTcs.SetResult(new RelayClientOptions
        {
            BaseUrl = "http://hub.local",
            ApiKey = "api-key"
        });

        await initialization;
        await stopTask;

        sut.IsOnlineServerRunning.ShouldBeFalse();
        _onlineSessionLifetime.Received(1).Release();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobbyOnline_QueuedBehindStopHosting_AcquiresLifetimeBeforeStopCompletes()
    {
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var firstPublisher = CreateRelayPublisher(roomCode, sessionToken);
        var secondPublisher = CreateRelayPublisher(roomCode, sessionToken);
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(firstPublisher), Task.FromResult<ITransportPublisher>(secondPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);
        await sut.InitializeLobbyOnline();
        _onlineSessionLifetime.ClearReceivedCalls();

        var stopLockStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopLockTcs = new TaskCompletionSource<RoomOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(_ => stopLockTcs.Task);
        relayRoomClient.When(x => x.Lock(
                roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>()))
            .Do(_ => stopLockStarted.TrySetResult());

        var stopTask = sut.StopHosting();
        await stopLockStarted.Task;

        var rehostTask = sut.InitializeLobbyOnline();

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        stopTask.IsCompleted.ShouldBeFalse();
        rehostTask.IsCompleted.ShouldBeFalse();

        stopLockTcs.SetResult(RoomOperationResult.Succeeded());
        await stopTask;

        _onlineSessionLifetime.DidNotReceive().Release();

        await rehostTask;

        sut.IsOnlineServerRunning.ShouldBeTrue();
        _onlineSessionLifetime.DidNotReceive().Release();
        await sut.StopHosting();
        _onlineSessionLifetime.Received(1).Release();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLocalLobby_QueuedBehindStopHosting_WaitsForStopToCompleteBeforeCreatingServer()
    {
        var freshServerGame = CreateServerGame();
        _gameFactory.CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>()).Returns(freshServerGame);
        _networkHostService.IsRunning.Returns(true);
        var stopStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _networkHostService.Stop().Returns(_ =>
        {
            stopStarted.TrySetResult();
            return stopGate.Task;
        });

        var stopTask = _sut.StopHosting();
        await stopStarted.Task;
        _networkHostService.IsRunning.Returns(false);

        var localTask = _sut.InitializeLocalLobby();

        localTask.IsCompleted.ShouldBeFalse();
        _gameFactory.DidNotReceive().CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());

        stopGate.SetResult();
        await stopTask;

        (await localTask).ShouldBeTrue();
        freshServerGame.IsDisposed.ShouldBeFalse();
        _sut.ServerGameId.ShouldBe(freshServerGame.Id);
        await _sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLocalLobby_CancelledWhileWaitingForGate_ReturnsFalseWithoutCreatingServer()
    {
        _networkHostService.IsRunning.Returns(true);
        var stopStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _networkHostService.Stop().Returns(_ =>
        {
            stopStarted.TrySetResult();
            return stopGate.Task;
        });
        var stopTask = _sut.StopHosting();
        await stopStarted.Task;

        using var cts = new CancellationTokenSource();
        var localTask = _sut.InitializeLocalLobby(cts.Token);
        await cts.CancelAsync();

        (await localTask).ShouldBeFalse();
        _gameFactory.DidNotReceive().CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());

        stopGate.SetResult();
        await stopTask;
        await _sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLobby_QueuedBehindStopHosting_WaitsForStopToCompleteBeforeCreatingServer()
    {
        var freshServerGame = CreateServerGame();
        _gameFactory.CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>()).Returns(freshServerGame);
        _networkHostService.IsRunning.Returns(true);
        var stopStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _networkHostService.Stop().Returns(_ =>
        {
            stopStarted.TrySetResult();
            return stopGate.Task;
        });

        var stopTask = _sut.StopHosting();
        await stopStarted.Task;
        _networkHostService.IsRunning.Returns(false);

        var initTask = _sut.InitializeLobby();

        initTask.IsCompleted.ShouldBeFalse();
        _gameFactory.DidNotReceive().CreateServerGame(_commandPublisher, Arg.Any<GameServerConfig?>());

        stopGate.SetResult();
        await stopTask;
        await Should.NotThrowAsync(() => initTask);

        freshServerGame.IsDisposed.ShouldBeFalse();
        _sut.ServerGameId.ShouldBe(freshServerGame.Id);
        await _sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLocalLobby_CancelledByQueuedOnlineInitialization_DoesNotReleaseOnlineLifetime()
    {
        var optionsTcs = new TaskCompletionSource<RelayClientOptions>(TaskCreationOptions.RunContinuationsAsynchronously);
        var onlineReachedOptions = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hubConfigurationProvider = Substitute.For<IRelayHubConfigurationProvider>();
        hubConfigurationProvider.GetActiveOptions().Returns(_ =>
        {
            onlineReachedOptions.TrySetResult();
            return optionsTcs.Task;
        });
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        var stopStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _networkHostService.IsRunning.Returns(true);
        _networkHostService.Stop().Returns(_ =>
        {
            stopStarted.TrySetResult();
            return stopTcs.Task;
        });
        var sut = CreateSutWithRelay(
            relayRoomClient,
            relayPublisherFactory,
            _networkHostService,
            hubConfigurationProvider: hubConfigurationProvider);

        using var localCts = new CancellationTokenSource();
        var localTask = sut.InitializeLocalLobby(localCts.Token);
        await stopStarted.Task;

        using var onlineCts = new CancellationTokenSource();
        var onlineTask = sut.InitializeLobbyOnline(onlineCts.Token);

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        await localCts.CancelAsync();
        stopTcs.SetResult();

        (await localTask).ShouldBeFalse();
        await onlineReachedOptions.Task;
        _onlineSessionLifetime.DidNotReceive().Release();

        optionsTcs.SetCanceled();
        await Should.ThrowAsync<OperationCanceledException>(() => onlineTask);
        _onlineSessionLifetime.Received(1).Release();
        sut.Dispose();
    }

    [Fact]
    public async Task InitializeLobbyOnline_CancelledWhileWaitingForGate_ReleasesLifetimeWithoutHosting()
    {
        var (sut, relayRoomClient, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());
        _onlineSessionLifetime.ClearReceivedCalls();

        var stopLockStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopLockTcs = new TaskCompletionSource<RoomOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        relayRoomClient.Lock(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(_ => stopLockTcs.Task);
        relayRoomClient.When(x => x.Lock(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>()))
            .Do(_ => stopLockStarted.TrySetResult());

        var stopTask = sut.StopHosting();
        await stopLockStarted.Task;

        using var onlineCts = new CancellationTokenSource();
        var onlineTask = sut.InitializeLobbyOnline(onlineCts.Token);

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        await onlineCts.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => onlineTask);

        _onlineSessionLifetime.DidNotReceive().Release();

        stopLockTcs.SetResult(RoomOperationResult.Succeeded());
        await stopTask;

        _onlineSessionLifetime.Received(1).Release();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task LockAndStartGameTransitions_DoNotStopHostingLifetime()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());
        _onlineSessionLifetime.ClearReceivedCalls();

        (await sut.LockOnlineRoom()).ShouldBeTrue();
        sut.TryStartGame();

        _onlineSessionLifetime.DidNotReceive().Release();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task InitializeLocalLobby_AfterOnlineHosting_StopsHostingLifetime()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());

        await sut.InitializeLocalLobby();

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task InitializeLobby_AfterOnlineHosting_StopsHostingLifetime()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());

        await sut.InitializeLobby();

        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Host);
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task StopHosting_WhenRelayLockSucceeds_ReleasesHostingLifetime()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());
        _onlineSessionLifetime.ClearReceivedCalls();

        await sut.StopHosting();

        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task Dispose_ReleasesHostingLifetime()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());
        _onlineSessionLifetime.ClearReceivedCalls();

        sut.Dispose();

        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task DisposeAsync_ReleasesHostingLifetime()
    {
        var (sut, _, _) = await CreateOnlineHostWithLockResult(RoomOperationResult.Succeeded());
        _onlineSessionLifetime.ClearReceivedCalls();

        await sut.DisposeAsync();

        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public void NoOpOnlineSessionLifetime_RepeatedAcquireAndRelease_DoesNotThrow()
    {
        var lifetime = new NoOpOnlineSessionLifetime();

        Should.NotThrow(() =>
        {
            lifetime.Acquire(OnlineSessionRole.Host);
            lifetime.Acquire(OnlineSessionRole.Guest);
            lifetime.Release();
            lifetime.Release();
        });
    }

    public void Dispose()
    {
        _sut.Dispose();
    }

    // ---------- Online connection status forwarding ----------

    [Fact]
    public async Task InitializeLobbyOnline_StartsStatusForwarding()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var relayPublisher = Substitute.For<ITransportPublisher>();
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(relayPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        // The manager's status stream is the forwarder's stream; status flows through it
        var statuses = new List<ConnectionStatus>();
        sut.OnlineConnectionStatus.Subscribe(statuses.Add);

        // Act - host online, then push a degraded status directly into the forwarder stream
        await sut.InitializeLobbyOnline();
        _forwarderSubject.OnNext(ConnectionStatus.Disconnected);

        // Assert - the manager forwards to the forwarder and the stream reflects its subject
        _forwarder.Received(1).Start(_transportAdapter);
        statuses.ShouldContain(ConnectionStatus.NotConnected);
        statuses.ShouldContain(ConnectionStatus.Disconnected);

        await sut.DisposeAsync();
    }

    [Fact]
    public async Task DisposeAsync_ResetsStatusForwarding()
    {
        // Arrange
        var relayRoomClient = Substitute.For<IRelayRoomClient>();
        relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        var relayPublisherFactory = Substitute.For<IPublisherFactory>();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        relayRoomClient.Create(Arg.Any<RoomGameInfo>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Host", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        relayRoomClient.Ready(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        relayRoomClient.Lock(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        var relayPublisher = Substitute.For<ITransportPublisher>();
        relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(relayPublisher));
        var sut = CreateSutWithRelay(relayRoomClient, relayPublisherFactory);

        await sut.InitializeLobbyOnline();
        _forwarderSubject.OnNext(ConnectionStatus.Closed);
        _forwarder.ClearReceivedCalls();

        // Act
        await sut.DisposeAsync();

        // Assert - the forwarder is reset so no stale status survives the session teardown
        _forwarder.Received(1).Reset();
    }
}

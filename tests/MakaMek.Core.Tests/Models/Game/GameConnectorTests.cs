using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using System.Reactive.Subjects;
using System.Text.Json;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Services.Transport.Relay;
using Sanet.Transport.Relay.Contracts;
using Sanet.Transport.Rx;
using Sanet.Transport.SignalR.Client.Relay;
using Sanet.Transport;
using Sanet.Transport.SignalR.Client.Factories;
using Sanet.Transport.SignalR.Client.Publishers;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game;

public class GameConnectorTests : IDisposable
{
    private const string RelayTicketValue = "relay-ticket";

    private readonly ICommandPublisher _commandPublisher;
    private readonly ICommandTransportAdapter _transportAdapter;
    private readonly ITransportFactory _transportFactory;
    private readonly IRelayRoomClient _relayRoomClient;
    private readonly IPublisherFactory _relayPublisherFactory;
    private readonly ILogger<GameConnector> _logger;
    private readonly IOnlineSessionLifetime _onlineSessionLifetime = Substitute.For<IOnlineSessionLifetime>();
    private readonly IOnlineStatusForwarder _forwarder = Substitute.For<IOnlineStatusForwarder>();
    private readonly BehaviorSubject<ConnectionStatus> _forwarderSubject = new(ConnectionStatus.NotConnected);
    private readonly GameConnector _sut;

    public GameConnectorTests()
    {
        _commandPublisher = Substitute.For<ICommandPublisher>();
        // Use a substitute for the adapter to allow simulating exceptions in tests
        _transportAdapter = Substitute.For<ICommandTransportAdapter>();
        _commandPublisher.Adapter.Returns(_transportAdapter);
        var connectionStatusSubject = new BehaviorSubject<ConnectionStatus>(ConnectionStatus.NotConnected);
        _transportAdapter.ConnectionStatusChanges.Returns(connectionStatusSubject);
        _forwarder.OnlineConnectionStatus.Returns(_forwarderSubject);

        _transportFactory = Substitute.For<ITransportFactory>();
        _relayRoomClient = Substitute.For<IRelayRoomClient>();
        _relayRoomClient.GetRelayTicket(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Succeeded(RelayTicketValue, DateTimeOffset.UtcNow.AddMinutes(5)));
        _relayPublisherFactory = Substitute.For<IPublisherFactory>();
        _logger = Substitute.For<ILogger<GameConnector>>();

        _sut = new GameConnector(
            _commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            CreateHubConfigurationProvider(),
            _forwarder);
    }

    private static IRelayHubConfigurationProvider CreateHubConfigurationProvider(string baseUrl = "http://hub.local", string apiKey = "api-key")
    {
        var provider = Substitute.For<IRelayHubConfigurationProvider>();
        provider.GetActiveOptions().Returns(Task.FromResult(new RelayClientOptions
        {
            BaseUrl = baseUrl,
            ApiKey = apiKey
        }));
        return provider;
    }

    private GameConnector CreateSutWithoutRelay() => new(
        _commandPublisher,
        _transportFactory,
        _logger,
        _onlineSessionLifetime,
        onlineStatusForwarder: _forwarder);

    private static RelayClientPublisher CreateRelayPublisher(string roomCode, string relayTicket) =>
        new("http://hub.local/hubs/relay", roomCode, relayTicket, NullLogger<RelayClientPublisher>.Instance);

    private static RelayPublisherOptions RelayOptions(string roomCode) =>
        Arg.Is<RelayPublisherOptions>(options =>
            options.HubUrl == "http://hub.local/hubs/relay"
            && options.RoomCode == roomCode
            && options.RelayTicket == RelayTicketValue
            && options.TicketRefresh != null);

    private async Task<RelayClientPublisher> JoinOnlineAsync(GameConnector sut, string roomCode = "ABCDEF")
    {
        var deviceSessionId = Guid.NewGuid();
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        await sut.JoinOnline(roomCode, sessionToken: null);

        return publisher;
    }

    // ---------- LAN connect ----------

    [Fact]
    public async Task ConnectToLanAsync_ConnectsAndAddsPublisher()
    {
        // Arrange
        var publisher = Substitute.For<ITransportPublisher>();
        _transportFactory.CreateAndStartClientPublisher("http://localhost:2439/makamekhub")
            .Returns(Task.FromResult(publisher));

        // Act
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");

        // Assert
        await _transportFactory.Received(1).CreateAndStartClientPublisher("http://localhost:2439/makamekhub");
        await _transportAdapter.DidNotReceive().ClearPublishers();
        _transportAdapter.DidNotReceive().RemovePublisher(Arg.Any<ITransportPublisher>());
        _transportAdapter.Received(1).AddPublisher(publisher);
        _sut.IsConnected.ShouldBeTrue();
        _sut.OnlineError.ShouldBeNull();
    }

    [Fact]
    public async Task Reconnect_AfterLanConnect_CreatesReplacementPublisher()
    {
        // Arrange
        const string serverAddress = "http://localhost:2439/makamekhub";
        var firstPublisher = Substitute.For<ITransportPublisher>();
        var replacementPublisher = Substitute.For<ITransportPublisher>();
        _transportFactory.CreateAndStartClientPublisher(serverAddress)
            .Returns(Task.FromResult(firstPublisher), Task.FromResult(replacementPublisher));

        await _sut.ConnectToLan(serverAddress);

        // Act
        var result = await _sut.Reconnect();

        // Assert
        result.ShouldBeTrue();
        _sut.IsConnected.ShouldBeTrue();
        _sut.CanReconnect.ShouldBeTrue();
        await _transportFactory.Received(2).CreateAndStartClientPublisher(serverAddress);
        _transportAdapter.Received(1).RemovePublisher(firstPublisher);
        _transportAdapter.Received(1).AddPublisher(replacementPublisher);
    }

    [Fact]
    public async Task Reconnect_AfterOnlineJoin_RejoinsTheSameRoomWithTheSavedSession()
    {
        // Arrange
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        await JoinOnlineAsync(_sut);

        // The retry reuses the token handed back by the first join, not a null token.
        _relayRoomClient.Join(roomCode, sessionToken, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(
                roomCode, sessionToken, "Client", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        var replacementPublisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(replacementPublisher));

        // Act
        var result = await _sut.Reconnect();

        // Assert
        result.ShouldBeTrue();
        _sut.IsConnected.ShouldBeTrue();
        _sut.CanReconnect.ShouldBeTrue();
        await _relayRoomClient.Received(1).Join(roomCode, sessionToken, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reconnect_WithNoPreviousConnection_ReturnsFalse()
    {
        // Arrange — nothing has been connected, so there is no endpoint to replay.
        _sut.CanReconnect.ShouldBeFalse();

        // Act
        var result = await _sut.Reconnect();

        // Assert
        result.ShouldBeFalse();
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task ConnectToLanAsync_Reconnect_RemovesOnlyPreviousLanPublisher()
    {
        // Arrange
        var firstPublisher = Substitute.For<ITransportPublisher>();
        var secondPublisher = Substitute.For<ITransportPublisher>();
        _transportFactory.CreateAndStartClientPublisher(Arg.Any<string>())
            .Returns(Task.FromResult(firstPublisher), Task.FromResult(secondPublisher));

        // Act
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");

        // Assert
        await _transportAdapter.DidNotReceive().ClearPublishers();
        _transportAdapter.Received(1).RemovePublisher(firstPublisher);
        _transportAdapter.DidNotReceive().RemovePublisher(secondPublisher);
        _transportAdapter.Received(1).AddPublisher(firstPublisher);
        _transportAdapter.Received(1).AddPublisher(secondPublisher);
        _sut.IsConnected.ShouldBeTrue();
    }

    [Fact]
    public async Task ConnectToLanAsync_WhenTransportFactoryThrows_StaysDisconnected()
    {
        // Arrange
        _transportFactory.CreateAndStartClientPublisher(Arg.Any<string>())
            .Returns<Task<ITransportPublisher>>(_ => throw new InvalidOperationException("boom"));

        // Act
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");

        // Assert
        _sut.IsConnected.ShouldBeFalse();
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
    }

    [Fact]
    public async Task ConnectToLanAsync_WhenPublisherIsAsyncDisposable_DisposesOnFailure()
    {
        // Arrange
        var asyncDisposablePublisher = Substitute.For<ITransportPublisher, IAsyncDisposable>();
        _transportFactory.CreateAndStartClientPublisher(Arg.Any<string>())
            .Returns(Task.FromResult(asyncDisposablePublisher));
        _transportAdapter.When(a => a.AddPublisher(Arg.Any<ITransportPublisher>()))
            .Throw(new InvalidOperationException("add failed"));

        // Act
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");

        // Assert - publisher is disposed asynchronously when adding fails
        await ((IAsyncDisposable)asyncDisposablePublisher).Received(1).DisposeAsync();
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task ConnectToLanAsync_WhenDisposeAsyncThrows_SwallowsException()
    {
        // Arrange - create a publisher that throws when disposed
        var throwingPublisher = Substitute.For<ITransportPublisher, IAsyncDisposable>();
        ((IAsyncDisposable)throwingPublisher).When(x => x.DisposeAsync())
            .Throw(new InvalidOperationException("dispose boom"));
        _transportFactory.CreateAndStartClientPublisher(Arg.Any<string>())
            .Returns(Task.FromResult(throwingPublisher));
        _transportAdapter.When(a => a.AddPublisher(Arg.Any<ITransportPublisher>()))
            .Throw(new InvalidOperationException("add failed"));

        // Act & Assert - should not throw
        await Should.NotThrowAsync(() => _sut.ConnectToLan("http://localhost:2439/makamekhub"));
        _sut.IsConnected.ShouldBeFalse();
    }

    // ---------- Online join ----------

    [Fact]
    public async Task JoinOnlineAsync_WhenRelayNotConfigured_SetsConfigurationError()
    {
        // Arrange
        var sut = CreateSutWithoutRelay();

        // Act
        await sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        sut.OnlineError.ShouldNotBeNull();
        sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.ConfigurationError);
        sut.IsConnected.ShouldBeFalse();
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenActiveBaseUrlIsBlank_SetsConfigurationError()
    {
        // Arrange
        var sut = new GameConnector(
            _commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            CreateHubConfigurationProvider(baseUrl: "   "),
            _forwarder);

        // Act
        await sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        sut.OnlineError.ShouldNotBeNull();
        sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.ConfigurationError);
        sut.IsConnected.ShouldBeFalse();
        await _relayRoomClient.DidNotReceive().Join(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenJoinFails_SetsErrorAndDoesNotConnect()
    {
        // Arrange
        var error = new RelayClientError(RelayClientErrorCode.RoomNotFound, "Room not found");
        _relayRoomClient.Join("ABCDEF", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Failed(error));

        // Act
        await _sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        _sut.OnlineError.ShouldBe(error);
        _sut.IsConnected.ShouldBeFalse();
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.Received(1).Release();
        await _relayPublisherFactory.DidNotReceive().Create(
            Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>());
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenJoinResultMissingSessionToken_SetsUnknownError()
    {
        // Arrange
        var joinResult = new RoomSessionResult(true, "ABCDEF", null, "Client", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid()), null);
        _relayRoomClient.Join("ABCDEF", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(joinResult);

        // Act
        await _sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        _sut.OnlineError.ShouldNotBeNull();
        _sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.Unknown);
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenJoinResultMissingGameInfo_SetsErrorAndDoesNotConnect()
    {
        // Arrange - a success response without the echoed game identity cannot be trusted
        var deviceSessionId = Guid.NewGuid();
        _relayRoomClient.Join("ABCDEF", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new RoomSessionResult(true, "ABCDEF", "session-token", "Client", deviceSessionId, null, null));

        // Act
        await _sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        _sut.OnlineError.ShouldNotBeNull();
        _sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.Unknown);
        _sut.IsConnected.ShouldBeFalse();
        _sut.ConnectedHostGameId.ShouldBeNull();
        await _relayPublisherFactory.DidNotReceive().Create(
            Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>());
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
        await _relayRoomClient.Received(1).RemoveMember("ABCDEF", "session-token", deviceSessionId);
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenGameInfoHostIdIsEmpty_SetsErrorAndDoesNotConnect()
    {
        // Arrange - the hub requires a non-empty host game id, so an empty one is not ours
        _relayRoomClient.Join("ABCDEF", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(
                "ABCDEF",
                "session-token",
                "Client",
                Guid.NewGuid(),
                new RoomGameInfo(Guid.Empty, RelayGameInfoFactory.GameTitle, RelayGameInfoFactory.GameVersion)));

        // Act
        await _sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        _sut.OnlineError.ShouldNotBeNull();
        _sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.Unknown);
        _sut.IsConnected.ShouldBeFalse();
        _sut.ConnectedHostGameId.ShouldBeNull();
        await _relayPublisherFactory.DidNotReceive().Create(
            Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>());
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
    }

    [Theory]
    [InlineData("makamek")]
    [InlineData("MAKAMEK")]
    [InlineData("MakaMek2")]
    [InlineData("SomeOtherGame")]
    public async Task JoinOnlineAsync_WhenGameInfoTitleIsNotMakaMek_SetsErrorAndDoesNotConnect(string gameTitle)
    {
        // Arrange - one hub serves many games, so a foreign room must be refused
        _relayRoomClient.Join("ABCDEF", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(
                "ABCDEF",
                "session-token",
                "Client",
                Guid.NewGuid(),
                new RoomGameInfo(Guid.NewGuid(), gameTitle, RelayGameInfoFactory.GameVersion)));

        // Act
        await _sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        _sut.OnlineError.ShouldNotBeNull();
        _sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.Unknown);
        _sut.IsConnected.ShouldBeFalse();
        _sut.ConnectedHostGameId.ShouldBeNull();
        await _relayPublisherFactory.DidNotReceive().Create(
            Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>());
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenRelayTicketFails_SetsErrorAndCleansUpMembership()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var ticketError = new RelayClientError(RelayClientErrorCode.Unknown, "No ticket");
        _relayRoomClient.GetRelayTicket(roomCode, sessionToken, Arg.Any<CancellationToken>(), Arg.Any<RelayClientOptions?>())
            .Returns(RelayTicketResult.Failed(ticketError));

        // Act
        await _sut.JoinOnline(roomCode, sessionToken: null);

        // Assert
        _sut.OnlineError.ShouldBe(ticketError);
        _sut.IsConnected.ShouldBeFalse();
        await _relayPublisherFactory.DidNotReceive().Create(
            Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>());
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
        await _relayRoomClient.Received(1).RemoveMember(roomCode, sessionToken, deviceSessionId);
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenJoinSucceeds_AddsPublisherAndConnects()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        // Act
        await _sut.JoinOnline(roomCode, sessionToken: null);

        // Assert
        await _relayPublisherFactory.Received(1).Create(
            RelayOptions(roomCode), Arg.Any<CancellationToken>());
        await _transportAdapter.DidNotReceive().ClearPublishers();
        _transportAdapter.Received(1).AddPublisher(publisher);
        _transportAdapter.Received(1).RegisterDisconnectHandler(Arg.Any<Action<ITransportPublisher>>());
        _sut.IsConnected.ShouldBeTrue();
        _sut.OnlineError.ShouldBeNull();
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.DidNotReceive().Release();
    }

    [Fact]
    public async Task JoinOnlineAsync_Rejoin_RemovesOnlyPreviousRelayPublisher()
    {
        // Arrange
        var firstPublisher = await JoinOnlineAsync(_sut, "AAAAAA");
        var secondPublisher = CreateRelayPublisher("BBBBBB", RelayTicketValue);
        _relayRoomClient.Join("BBBBBB", sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(
                "BBBBBB", "session-token", "Client", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        _relayPublisherFactory.Create(RelayOptions("BBBBBB"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(secondPublisher));

        // Act
        await _sut.JoinOnline("BBBBBB", sessionToken: null);

        // Assert
        await _transportAdapter.DidNotReceive().ClearPublishers();
        _transportAdapter.Received(1).RemovePublisher(firstPublisher);
        _transportAdapter.DidNotReceive().RemovePublisher(secondPublisher);
        _transportAdapter.Received(1).AddPublisher(secondPublisher);
        _sut.IsConnected.ShouldBeTrue();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenPublisherCreationFails_SetsNetworkErrorAndStaysDisconnected()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        _relayRoomClient.Join("ABCDEF", sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded("ABCDEF", "session-token", "Client", deviceSessionId, RelayGameInfoFactory.Create(Guid.NewGuid())));
        _relayPublisherFactory.Create(Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("boom"));

        // Act
        await _sut.JoinOnline("ABCDEF", sessionToken: null);

        // Assert
        _sut.OnlineError.ShouldNotBeNull();
        _sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.NetworkError);
        _sut.IsConnected.ShouldBeFalse();
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenCleanupRemovePublisherThrows_SwallowsException()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));

        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        // Make the adapter throw when adding the publisher to trigger the failure
        // path, then throw again when removing it during cleanup
        _transportAdapter.When(a => a.AddPublisher(publisher))
            .Throw(new InvalidOperationException("add boom"));
        _transportAdapter.When(a => a.RemovePublisher(publisher))
            .Throw(new InvalidOperationException("remove boom"));

        // Act & Assert - should not throw from cleanup
        await Should.NotThrowAsync(() => _sut.JoinOnline(roomCode, sessionToken: null));
        _sut.OnlineError.ShouldNotBeNull();
        _sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.NetworkError);
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task RemoveAndDisposeOnlinePublisher_WhenDisposeThrows_LogsWarningAndCompletes()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = Substitute.For<ITransportPublisher>();
        publisher.When(x => x.DisposeAsync())
            .Throw(new InvalidOperationException("dispose boom"));
        _relayPublisherFactory.Create(Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(publisher));
        // Trigger the failure path so cleanup removes and disposes the created publisher
        _transportAdapter.When(a => a.AddPublisher(Arg.Any<ITransportPublisher>()))
            .Throw(new InvalidOperationException("add boom"));

        // Act & Assert - should not throw and should log a warning about the dispose failure
        await Should.NotThrowAsync(() => _sut.JoinOnline(roomCode, sessionToken: null));
        _sut.OnlineError.ShouldNotBeNull();
        _sut.OnlineError!.Code.ShouldBe(RelayClientErrorCode.NetworkError);
        _sut.IsConnected.ShouldBeFalse();
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state => state.ToString()!.Contains(
                "Failed to dispose") && state.ToString()!.Contains("during cleanup")),
            Arg.Any<InvalidOperationException>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenJoinThrows_CleansUpAndRethrows()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _relayRoomClient.Join("ABCDEF", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(
            () => _sut.JoinOnline("ABCDEF", sessionToken: null, cts.Token));

        _sut.OnlineError.ShouldBeNull();
        _sut.IsConnected.ShouldBeFalse();
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenCancelledDuringPublisherCreation_DisposesPublisherAndRethrows()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        using var cts = new CancellationTokenSource();
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        _relayPublisherFactory.When(f => f.Create(Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>()))
            .Do(_ => cts.Cancel());

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(
            () => _sut.JoinOnline(roomCode, sessionToken: null, cts.Token));

        publisher.State.ToString().ShouldBe("Disconnected");
        _sut.OnlineError.ShouldBeNull();
        _sut.IsConnected.ShouldBeFalse();
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
        _onlineSessionLifetime.Received(1).Release();
        await _relayRoomClient.Received(1).RemoveMember(roomCode, sessionToken, deviceSessionId);
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenCancelledAfterCreateAsync_CleansUpAndRethrows()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        using var cts = new CancellationTokenSource();
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        // Cancel after CreateAsync completes
        _relayPublisherFactory.When(f => f.Create(Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>()))
            .Do(_ => cts.Cancel());

        // Act & Assert
        await Should.ThrowAsync<OperationCanceledException>(
            () => _sut.JoinOnline(roomCode, sessionToken: null, cts.Token));

        _sut.IsConnected.ShouldBeFalse();
        _transportAdapter.DidNotReceive().AddPublisher(Arg.Any<ITransportPublisher>());
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenJoinSucceeds_RegistersDisconnectHandler()
    {
        // Arrange
        var mockAdapter = Substitute.For<ICommandTransportAdapter>();
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.Returns(mockAdapter);
        var sut = new GameConnector(
            commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            CreateHubConfigurationProvider(),
            _forwarder);

        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        Action<ITransportPublisher>? disconnectHandler = null;
        mockAdapter.When(a => a.RegisterDisconnectHandler(Arg.Any<Action<ITransportPublisher>>()))
            .Do(ci => disconnectHandler = ci.Arg<Action<ITransportPublisher>>());

        // Act
        await sut.JoinOnline(roomCode, sessionToken: null);

        // Assert
        disconnectHandler.ShouldNotBeNull();
        disconnectHandler.Invoke(publisher);

        // A GameEndedCommand with HostDisconnected reason is dispatched through the local receive path
        mockAdapter.Received(1).DispatchLocalCommand(
            Arg.Is<GameEndedCommand>(c => c.Reason == GameEndReason.HostDisconnected),
            publisher);
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task JoinOnlineAsync_DisconnectHandler_IgnoresOtherPublishers()
    {
        // Arrange
        var mockAdapter = Substitute.For<ICommandTransportAdapter>();
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.Returns(mockAdapter);
        var sut = new GameConnector(
            commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            CreateHubConfigurationProvider(),
            _forwarder);

        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        Action<ITransportPublisher>? disconnectHandler = null;
        mockAdapter.When(a => a.RegisterDisconnectHandler(Arg.Any<Action<ITransportPublisher>>()))
            .Do(ci => disconnectHandler = ci.Arg<Action<ITransportPublisher>>());
        await sut.JoinOnline(roomCode, sessionToken: null);
        disconnectHandler.ShouldNotBeNull();

        // Act - a publisher that is not the active relay publisher reports a disconnect
        disconnectHandler.Invoke(Substitute.For<ITransportPublisher>());

        // Assert - no command is dispatched for unrelated publishers
        mockAdapter.DidNotReceive().DispatchLocalCommand(Arg.Any<IGameCommand>(), Arg.Any<ITransportPublisher>());
        await sut.DisposeAsync();
    }

    // ---------- Disconnect ----------

    [Fact]
    public async Task DisconnectAsync_WhenNothingConnected_DoesNotCallRelayRoomClient()
    {
        // Act
        await _sut.Disconnect();

        // Assert
        await _relayRoomClient.DidNotReceive().RemoveMember(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task DisconnectAsync_WhenOnlineRoomActive_RemovesMemberAndDisposesPublisher()
    {
        // Arrange
        var publisher = await JoinOnlineAsync(_sut);
        _sut.IsConnected.ShouldBeTrue();

        // Act
        await _sut.Disconnect();

        // Assert
        await _relayRoomClient.Received(1).RemoveMember(
            "ABCDEF", "session-token", Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _transportAdapter.Received(1).RemovePublisher(publisher);
        publisher.State.ToString().ShouldBe("Disconnected");
        _sut.IsConnected.ShouldBeFalse();
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task DisconnectAsync_WhenRemoveMemberThrows_SwallowsAndCleansUp()
    {
        // Arrange
        var publisher = await JoinOnlineAsync(_sut);
        _relayRoomClient.RemoveMember(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("relay unreachable"));

        // Act & Assert
        await Should.NotThrowAsync(() => _sut.Disconnect());

        _transportAdapter.Received(1).RemovePublisher(publisher);
        publisher.State.ToString().ShouldBe("Disconnected");
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task DisconnectAsync_AfterLanConnect_RemovesLanPublisherWithoutClearingAdapter()
    {
        // Arrange
        var publisher = Substitute.For<ITransportPublisher>();
        _transportFactory.CreateAndStartClientPublisher(Arg.Any<string>())
            .Returns(Task.FromResult(publisher));
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");
        _sut.IsConnected.ShouldBeTrue();

        // Act
        await _sut.Disconnect();

        // Assert - only the connector-owned LAN publisher is removed and disposed;
        // ClearPublishers() must never be called on the shared adapter
        await _transportAdapter.DidNotReceive().ClearPublishers();
        _transportAdapter.Received(1).RemovePublisher(publisher);
        await publisher.Received(1).DisposeAsync();
        _sut.IsConnected.ShouldBeFalse();
        _onlineSessionLifetime.DidNotReceive().Acquire(Arg.Any<OnlineSessionRole>());
        _onlineSessionLifetime.DidNotReceive().Release();
    }

    [Fact]
    public async Task DisconnectAsync_AfterOnlineJoin_DoesNotClearPublishers()
    {
        // Arrange
        var publisher = await JoinOnlineAsync(_sut);
        _sut.IsConnected.ShouldBeTrue();

        // Act
        await _sut.Disconnect();

        // Assert
        await _transportAdapter.DidNotReceive().ClearPublishers();
        _transportAdapter.Received(1).RemovePublisher(publisher);
        publisher.State.ToString().ShouldBe("Disconnected");
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task DisconnectAsync_WhenRemovePublisherThrows_LogsWarningAndCompletes()
    {
        // Arrange
        var publisher = await JoinOnlineAsync(_sut);
        _transportAdapter.When(a => a.RemovePublisher(publisher))
            .Throw(new InvalidOperationException("remove failed"));

        // Act & Assert - should not throw
        await Should.NotThrowAsync(() => _sut.Disconnect());
        _logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(state => state.ToString()!.Contains(
                "Failed to remove RelayClientPublisher during cleanup")),
            Arg.Any<InvalidOperationException>(),
            Arg.Any<Func<object, Exception?, string>>());
        _sut.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task DisconnectAsync_CalledTwice_IsIdempotent()
    {
        // Arrange
        await JoinOnlineAsync(_sut);
        await _sut.Disconnect();

        // Act
        await _sut.Disconnect();

        // Assert - the member is only removed once
        await _relayRoomClient.Received(1).RemoveMember(
            "ABCDEF", "session-token", Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _sut.IsConnected.ShouldBeFalse();
    }

    // ---------- Dispose ----------

    [Fact]
    public async Task DisposeAsync_TearsDownConnection()
    {
        // Arrange
        var publisher = await JoinOnlineAsync(_sut);

        // Act
        await _sut.DisposeAsync();

        // Assert
        await _relayRoomClient.Received(1).RemoveMember(
            "ABCDEF", "session-token", Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _transportAdapter.Received(1).RemovePublisher(publisher);
        publisher.State.ToString().ShouldBe("Disconnected");
        _sut.IsConnected.ShouldBeFalse();
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_IsIdempotent()
    {
        // Arrange
        await JoinOnlineAsync(_sut);

        // Act
        await _sut.DisposeAsync();
        await _sut.DisposeAsync();

        // Assert
        await _relayRoomClient.Received(1).RemoveMember(
            "ABCDEF", "session-token", Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenJoinSucceeds_SetsConnectedHostGameId()
    {
        // Arrange
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        // Act
        await _sut.JoinOnline(roomCode, sessionToken: null);

        // Assert
        _sut.ConnectedHostGameId.ShouldBe(hostGameId);
        _sut.IsConnected.ShouldBeTrue();
    }

    [Fact]
    public async Task DisconnectAsync_ClearsConnectedHostGameId()
    {
        // Arrange
        await JoinOnlineAsync(_sut);
        _sut.ConnectedHostGameId.ShouldNotBeNull();

        // Act
        await _sut.Disconnect();

        // Assert
        _sut.ConnectedHostGameId.ShouldBeNull();
    }

    [Fact]
    public void ConnectedHostGameId_IsNull_ByDefault()
    {
        _sut.ConnectedHostGameId.ShouldBeNull();
    }

    [Fact]
    public async Task ConnectToLanAsync_ClearsConnectedHostGameId()
    {
        // Arrange
        await JoinOnlineAsync(_sut);
        _sut.ConnectedHostGameId.ShouldNotBeNull();

        // Act
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");

        // Assert
        _sut.ConnectedHostGameId.ShouldBeNull();
    }

    [Fact]
    public async Task DisconnectHandler_ClearsConnectedHostGameId()
    {
        // Arrange
        var mockAdapter = Substitute.For<ICommandTransportAdapter>();
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.Returns(mockAdapter);
        var sut = new GameConnector(
            commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            CreateHubConfigurationProvider(),
            _forwarder);

        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        Action<ITransportPublisher>? disconnectHandler = null;
        mockAdapter.When(a => a.RegisterDisconnectHandler(Arg.Any<Action<ITransportPublisher>>()))
            .Do(ci => disconnectHandler = ci.Arg<Action<ITransportPublisher>>());
        await sut.JoinOnline(roomCode, sessionToken: null);
        sut.ConnectedHostGameId.ShouldBe(hostGameId);
        disconnectHandler.ShouldNotBeNull();

        // Act
        disconnectHandler.Invoke(publisher);

        // Assert
        sut.ConnectedHostGameId.ShouldBeNull();
        sut.IsConnected.ShouldBeFalse();
        _onlineSessionLifetime.Received(1).Release();
    }

    [Fact]
    public async Task DisconnectHandler_SetsGameOriginIdFromConnectedHostGameId()
    {
        // Arrange
        var mockAdapter = Substitute.For<ICommandTransportAdapter>();
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.Returns(mockAdapter);
        var sut = new GameConnector(
            commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            CreateHubConfigurationProvider(),
            _forwarder);

        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));

        Action<ITransportPublisher>? disconnectHandler = null;
        mockAdapter.When(a => a.RegisterDisconnectHandler(Arg.Any<Action<ITransportPublisher>>()))
            .Do(ci => disconnectHandler = ci.Arg<Action<ITransportPublisher>>());
        await sut.JoinOnline(roomCode, sessionToken: null);
        disconnectHandler.ShouldNotBeNull();

        // Act
        disconnectHandler.Invoke(publisher);

        // Assert - GameOriginId matches the host game ID so ClientGame.ShouldHandleCommand accepts it
        mockAdapter.Received(1).DispatchLocalCommand(
            Arg.Is<GameEndedCommand>(c => c.GameOriginId == hostGameId),
            publisher);
    }

    [Fact]
    public async Task Dispose_AfterConnectToLan_RemovesLanPublisherFromAdapter()
    {
        // Arrange
        var lanPublisher = Substitute.For<ITransportPublisher, IAsyncDisposable>();
        _transportFactory.CreateAndStartClientPublisher("http://localhost:2439/makamekhub")
            .Returns(Task.FromResult(lanPublisher));
        await _sut.ConnectToLan("http://localhost:2439/makamekhub");
        _transportAdapter.Received(1).AddPublisher(lanPublisher);

        // Act
        _sut.Dispose();
        _sut.Dispose(); // idempotent

        // Assert - the adapter no longer retains the LAN publisher and it is disposed
        _transportAdapter.Received(1).RemovePublisher(lanPublisher);
        await ((IAsyncDisposable)lanPublisher).Received(1).DisposeAsync();
        _sut.IsConnected.ShouldBeFalse();
        _sut.ConnectedHostGameId.ShouldBeNull();
        _onlineSessionLifetime.DidNotReceive().Acquire(Arg.Any<OnlineSessionRole>());
        _onlineSessionLifetime.DidNotReceive().Release();
    }

    // ---------- Integration: shared adapter pipeline ----------

    private static CommandTransportAdapter CreateRealAdapter(RxTransportPublisher rxPublisher)
    {
        var loggerFactory = Substitute.For<ILoggerFactory>();
        loggerFactory.CreateLogger<CommandTransportAdapter>()
            .Returns(Substitute.For<ILogger<CommandTransportAdapter>>());
        return new CommandTransportAdapter(loggerFactory, rxPublisher);
    }

    private GameConnector CreateSutWithRealAdapter(
        CommandTransportAdapter adapter,
        ITransportFactory? transportFactory = null,
        IRelayRoomClient? relayRoomClient = null,
        IPublisherFactory? relayPublisherFactory = null,
        IRelayHubConfigurationProvider? hubConfigurationProvider = null)
    {
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.Returns(adapter);
        return new GameConnector(
            commandPublisher,
            transportFactory ?? _transportFactory,
            _logger,
            _onlineSessionLifetime,
            relayRoomClient ?? _relayRoomClient,
            relayPublisherFactory ?? _relayPublisherFactory,
            hubConfigurationProvider ?? CreateHubConfigurationProvider(),
            _forwarder);
    }

    [Fact]
    public async Task LanConnectAndDisconnect_WithRealAdapter_KeepsSharedRxPublisherAndLocalDelivery()
    {
        // Arrange - mirrors the DI wiring in CoreServices.cs: a shared singleton
        // CommandTransportAdapter seeded with the local RxTransportPublisher
        var rxPublisher = new RxTransportPublisher();
        var adapter = CreateRealAdapter(rxPublisher);
        var received = new List<IGameCommand>();
        adapter.Initialize((command, _) => received.Add(command));

        var otherFlowPublisher = Substitute.For<ITransportPublisher>();
        adapter.AddPublisher(otherFlowPublisher);

        var lanPublisher = Substitute.For<ITransportPublisher, IAsyncDisposable>();
        var transportFactory = Substitute.For<ITransportFactory>();
        transportFactory.CreateAndStartClientPublisher(Arg.Any<string>())
            .Returns(Task.FromResult(lanPublisher));
        var sut = CreateSutWithRealAdapter(adapter, transportFactory);

        // Act - connect and disconnect a LAN game
        await sut.ConnectToLan("http://localhost:2439/makamekhub");

        // Assert - connector-owned LAN publisher is registered, shared/other flows' publishers survive
        adapter.TransportPublishers.ShouldContain(lanPublisher);
        adapter.TransportPublishers.ShouldContain(rxPublisher);
        adapter.TransportPublishers.ShouldContain(otherFlowPublisher);

        await sut.Disconnect();

        adapter.TransportPublishers.ShouldContain(rxPublisher);
        adapter.TransportPublishers.ShouldContain(otherFlowPublisher);
        adapter.TransportPublishers.ShouldNotContain(lanPublisher);
        await ((IAsyncDisposable)lanPublisher).Received(1).DisposeAsync();

        // Local loopback through the shared publisher still delivers commands
        var command = new GameEndedCommand
        {
            GameOriginId = Guid.NewGuid(),
            Reason = GameEndReason.Victory,
            Timestamp = DateTime.UtcNow
        };
        await rxPublisher.PublishMessage(new TransportMessage
        {
            MessageType = nameof(GameEndedCommand),
            SourceId = command.GameOriginId,
            Payload = JsonSerializer.Serialize(command, typeof(GameEndedCommand)),
            Timestamp = command.Timestamp
        });

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!received.Any(c => c is GameEndedCommand) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        received.OfType<GameEndedCommand>()
            .ShouldContain(c => c.GameOriginId == command.GameOriginId);
    }

    [Fact]
    public async Task OnlineJoinAndDisconnect_WithRealAdapter_KeepsSharedRxPublisher()
    {
        // Arrange
        var rxPublisher = new RxTransportPublisher();
        var adapter = CreateRealAdapter(rxPublisher);
        var sut = CreateSutWithRealAdapter(adapter);

        // Act
        var relayPublisher = await JoinOnlineAsync(sut);
        adapter.TransportPublishers.ShouldContain(relayPublisher);
        adapter.TransportPublishers.ShouldContain(rxPublisher);

        await sut.Disconnect();

        // Assert - the shared publisher survives the online teardown
        adapter.TransportPublishers.ShouldContain(rxPublisher);
        adapter.TransportPublishers.ShouldNotContain(relayPublisher);
        relayPublisher.State.ToString().ShouldBe("Disconnected");
    }

    [Fact]
    public async Task OnlineRejoin_WithRealAdapter_RemovesOnlyPreviousRelayPublisher()
    {
        // Arrange
        var rxPublisher = new RxTransportPublisher();
        var adapter = CreateRealAdapter(rxPublisher);
        var sut = CreateSutWithRealAdapter(adapter);

        var firstPublisher = await JoinOnlineAsync(sut, "AAAAAA");
        _relayRoomClient.Join("BBBBBB", sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(
                "BBBBBB", "session-token", "Client", Guid.NewGuid(), RelayGameInfoFactory.Create(Guid.NewGuid())));
        var secondPublisher = CreateRelayPublisher("BBBBBB", RelayTicketValue);
        _relayPublisherFactory.Create(RelayOptions("BBBBBB"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(secondPublisher));

        // Act - rejoin another room
        await sut.JoinOnline("BBBBBB", sessionToken: null);

        // Assert - only the previous relay publisher was removed;
        // the shared RxTransportPublisher stays registered throughout
        adapter.TransportPublishers.ShouldContain(secondPublisher);
        adapter.TransportPublishers.ShouldContain(rxPublisher);
        adapter.TransportPublishers.ShouldNotContain(firstPublisher);
        firstPublisher.State.ToString().ShouldBe("Disconnected");
    }

    public void Dispose()
    {
        _sut.Dispose();
    }

    // ---------- Online connection status forwarding ----------

    [Fact]
    public async Task JoinOnline_StartsStatusForwarding()
    {
        // Arrange
        var statuses = new List<ConnectionStatus>();
        _sut.OnlineConnectionStatus.Subscribe(statuses.Add);

        // Act - join, then simulate a degraded connection on the forwarder's stream
        await JoinOnlineAsync(_sut);
        _forwarderSubject.OnNext(ConnectionStatus.Reconnecting);
        _forwarderSubject.OnNext(ConnectionStatus.Closed);

        // Assert - the connector starts forwarding to the shared forwarder and its subject
        // replays the initial NotConnected on subscribe
        _forwarder.Received(1).Start(_transportAdapter);
        statuses.ShouldContain(ConnectionStatus.NotConnected);
        statuses.ShouldContain(ConnectionStatus.Reconnecting);
        statuses.ShouldContain(ConnectionStatus.Closed);
    }

    [Fact]
    public async Task Disconnect_ResetsStatusForwarding()
    {
        // Arrange
        await JoinOnlineAsync(_sut);
        _forwarderSubject.OnNext(ConnectionStatus.Disconnected);
        _forwarder.ClearReceivedCalls();

        // Act
        await _sut.Disconnect();

        // Assert - the forwarder is reset so no stale status survives the session
        _forwarder.Received(1).Reset();
    }

    // ---------- Online session lifetime ----------

    [Fact]
    public async Task JoinOnlineAsync_AcquiresGuestLifetimeBeforeFirstAsyncStep()
    {
        // Arrange
        var lifetimeStarted = false;
        var lifetimeStartedBeforeOptions = false;
        _onlineSessionLifetime.When(x => x.Acquire(OnlineSessionRole.Guest))
            .Do(_ => lifetimeStarted = true);
        var provider = Substitute.For<IRelayHubConfigurationProvider>();
        provider.GetActiveOptions().Returns(_ =>
        {
            lifetimeStartedBeforeOptions = lifetimeStarted;
            return Task.FromResult(new RelayClientOptions
            {
                BaseUrl = "http://hub.local",
                ApiKey = "api-key"
            });
        });
        var sut = new GameConnector(
            _commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            provider,
            _forwarder);

        // Act
        await JoinOnlineAsync(sut);

        // Assert
        lifetimeStartedBeforeOptions.ShouldBeTrue();
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
    }

    [Fact]
    public async Task JoinOnlineAsync_WhenRejoinFails_KeepsGuestLifetimeActive()
    {
        // Arrange
        await JoinOnlineAsync(_sut, "AAAAAA");
        _onlineSessionLifetime.ClearReceivedCalls();
        var error = new RelayClientError(RelayClientErrorCode.RoomNotFound, "Room not found");
        _relayRoomClient.Join("BBBBBB", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Failed(error));

        // Act
        await _sut.JoinOnline("BBBBBB", sessionToken: null);

        // Assert - the previous session is still connected, so the lifetime stays active
        _sut.IsConnected.ShouldBeTrue();
        _onlineSessionLifetime.DidNotReceive().Acquire(Arg.Any<OnlineSessionRole>());
        _onlineSessionLifetime.DidNotReceive().Release();
    }

    [Fact]
    public async Task Reconnect_AfterHostDisconnected_WhenJoinFails_ReleasesGuestLifetimeAgain()
    {
        // Arrange
        var mockAdapter = Substitute.For<ICommandTransportAdapter>();
        var commandPublisher = Substitute.For<ICommandPublisher>();
        commandPublisher.Adapter.Returns(mockAdapter);
        var sut = new GameConnector(
            commandPublisher,
            _transportFactory,
            _logger,
            _onlineSessionLifetime,
            _relayRoomClient,
            _relayPublisherFactory,
            CreateHubConfigurationProvider(),
            _forwarder);
        var deviceSessionId = Guid.NewGuid();
        const string roomCode = "ABCDEF";
        const string sessionToken = "session-token";
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Join(roomCode, sessionToken: null, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Succeeded(roomCode, sessionToken, "Client", deviceSessionId, RelayGameInfoFactory.Create(hostGameId)));
        var publisher = CreateRelayPublisher(roomCode, sessionToken);
        _relayPublisherFactory.Create(RelayOptions(roomCode), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<ITransportPublisher>(publisher));
        Action<ITransportPublisher>? disconnectHandler = null;
        mockAdapter.When(a => a.RegisterDisconnectHandler(Arg.Any<Action<ITransportPublisher>>()))
            .Do(ci => disconnectHandler = ci.Arg<Action<ITransportPublisher>>());
        await sut.JoinOnline(roomCode, sessionToken: null);
        disconnectHandler.ShouldNotBeNull();
        disconnectHandler.Invoke(publisher);
        _onlineSessionLifetime.Received(1).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.Received(1).Release();

        // Act - the host is gone, so a reconnect failure must not leave the lifetime active
        _relayRoomClient.Join(roomCode, sessionToken, Arg.Any<CancellationToken>())
            .Returns(RoomSessionResult.Failed(new RelayClientError(RelayClientErrorCode.RoomNotFound, "Room not found")));
        await sut.Reconnect();

        // Assert
        sut.IsConnected.ShouldBeFalse();
        _onlineSessionLifetime.Received(2).Acquire(OnlineSessionRole.Guest);
        _onlineSessionLifetime.Received(2).Release();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task Dispose_AfterOnlineJoin_ReleasesGuestLifetime()
    {
        // Arrange
        await JoinOnlineAsync(_sut);
        _onlineSessionLifetime.ClearReceivedCalls();

        // Act
        _sut.Dispose();

        // Assert - release happens synchronously without waiting for async publisher cleanup
        _onlineSessionLifetime.Received(1).Release();
    }
}

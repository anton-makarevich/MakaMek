using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.MakaMek.Core.Services.Transport.Relay;
using Sanet.Transport;
using Sanet.Transport.Relay.Contracts;
using Sanet.Transport.SignalR.Client.Factories;
using Sanet.Transport.SignalR.Client.Publishers;
using Sanet.Transport.SignalR.Client.Relay;
using Shouldly;

namespace Sanet.MakaMek.Core.Tests.Models.Game;

public class RelayHostConnectorTests
{
    private const string RoomCode = "ABCDEF";
    private const string SessionToken = "session-token";
    private const string InitialTicket = "initial-relay-ticket";
    private const string FreshTicket = "fresh-relay-ticket";
    private static readonly DateTimeOffset InitialTicketExpiry = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FreshTicketExpiry = new(2030, 1, 1, 0, 5, 0, TimeSpan.Zero);

    private readonly ICommandPublisher _commandPublisher = Substitute.For<ICommandPublisher>();
    private readonly ICommandTransportAdapter _transportAdapter = Substitute.For<ICommandTransportAdapter>();
    private readonly IRelayRoomClient _relayRoomClient = Substitute.For<IRelayRoomClient>();
    private readonly IPublisherFactory _relayPublisherFactory = Substitute.For<IPublisherFactory>();
    private readonly ITransportPublisher _publisher = Substitute.For<ITransportPublisher>();

    public RelayHostConnectorTests()
    {
        _commandPublisher.Adapter.Returns(_transportAdapter);
    }

    private RelayHostConnector CreateSut(ILogger? logger = null) =>
        new(_commandPublisher, _relayRoomClient, _relayPublisherFactory, null, null, logger ?? NullLogger.Instance);

    [Fact]
    public void Dispose_WhenCalledTwice_CompletesFallbackStatusOnceAndDoesNotThrow()
    {
        // Arrange - no forwarder, so the connector's own fallback subject backs the status stream
        var sut = new RelayHostConnector(
            _commandPublisher, null, null, null, null, NullLogger.Instance);
        var completions = 0;
        sut.ConnectionStatus.Subscribe(_ => { }, _ => { }, () => completions++);

        // Act & Assert - the IDisposable contract requires repeated calls to be no-ops
        Should.NotThrow(sut.Dispose);
        Should.NotThrow(sut.Dispose);
        completions.ShouldBe(1);
    }

    [Fact]
    public async Task HostAsync_CreatesPublisherWithTicketRefreshUsingIssuedExpiry()
    {
        var (_, relayOptions, options) = await HostRoomAsync(
            RelayTicketResult.Succeeded(FreshTicket, FreshTicketExpiry));

        options.HubUrl.ShouldBe("http://hub.local/hubs/relay");
        options.RoomCode.ShouldBe(RoomCode);
        options.RelayTicket.ShouldBe(InitialTicket);
        options.TicketRefresh.ShouldNotBeNull();

        _relayRoomClient.ClearReceivedCalls();

        var refresh = await options.TicketRefresh!(CancellationToken.None);

        refresh.ShouldNotBeNull();
        refresh.RelayTicket.ShouldBe(FreshTicket);
        refresh.ExpiresAt.ShouldBe(FreshTicketExpiry);
        await _relayRoomClient.Received(1).GetRelayTicket(
            RoomCode,
            SessionToken,
            CancellationToken.None,
            Arg.Is(relayOptions));
    }

    [Fact]
    public async Task HostAsync_TicketRefreshAfterLockClearsState_StillUsesCapturedSession()
    {
        var (sut, relayOptions, options) = await HostRoomAsync(
            RelayTicketResult.Succeeded(FreshTicket, FreshTicketExpiry));

        var locked = await sut.LockAsync();
        locked.ShouldBeTrue();
        sut.RoomCode.ShouldBeNull();

        _relayRoomClient.ClearReceivedCalls();
        using var cts = new CancellationTokenSource();

        var refresh = await options.TicketRefresh!(cts.Token);

        refresh.ShouldNotBeNull();
        refresh.RelayTicket.ShouldBe(FreshTicket);
        refresh.ExpiresAt.ShouldBe(FreshTicketExpiry);
        await _relayRoomClient.Received(1).GetRelayTicket(
            RoomCode,
            SessionToken,
            cts.Token,
            Arg.Is(relayOptions));
    }

    [Fact]
    public async Task HostAsync_TicketRefreshWhenRelayRefusesTicket_ReturnsNullAndDoesNotLogCredentials()
    {
        var logger = Substitute.For<ILogger>();
        var error = new RelayClientError(RelayClientErrorCode.RoomNotFound, "The room no longer exists.");
        var (_, _, options) = await HostRoomAsync(RelayTicketResult.Failed(error), logger);

        _relayRoomClient.ClearReceivedCalls();

        var refresh = await options.TicketRefresh!(CancellationToken.None);

        refresh.ShouldBeNull();
        await _relayRoomClient.Received(1).GetRelayTicket(
            RoomCode,
            SessionToken,
            Arg.Any<CancellationToken>(),
            Arg.Any<RelayClientOptions?>());

        var loggedText = logger.ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .Select(argument => argument?.ToString() ?? string.Empty)
            .ToList();
        loggedText.ShouldContain(text =>
            text.Contains("Failed to refresh relay ticket") && text.Contains("The room no longer exists."));
        loggedText.ShouldAllBe(text =>
            !text.Contains(SessionToken)
            && !text.Contains(InitialTicket)
            && !text.Contains(FreshTicket)
            && !text.Contains("api-key"));
    }

    private async Task<(RelayHostConnector Sut, RelayClientOptions RelayOptions, RelayPublisherOptions PublisherOptions)>
        HostRoomAsync(RelayTicketResult refreshResult, ILogger? logger = null)
    {
        var deviceSessionId = Guid.NewGuid();
        var hostGameId = Guid.NewGuid();
        _relayRoomClient.Create(
                Arg.Any<RoomGameInfo>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<RelayClientOptions?>())
            .Returns(RoomSessionResult.Succeeded(
                RoomCode,
                SessionToken,
                "Host",
                deviceSessionId,
                RelayGameInfoFactory.Create(hostGameId)));
        _relayRoomClient.Ready(
                RoomCode,
                SessionToken,
                Arg.Any<CancellationToken>(),
                Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        _relayRoomClient.Lock(
                RoomCode,
                SessionToken,
                Arg.Any<CancellationToken>(),
                Arg.Any<RelayClientOptions?>())
            .Returns(RoomOperationResult.Succeeded());
        _relayRoomClient.GetRelayTicket(
                RoomCode,
                SessionToken,
                Arg.Any<CancellationToken>(),
                Arg.Any<RelayClientOptions?>())
            .Returns(
                RelayTicketResult.Succeeded(InitialTicket, InitialTicketExpiry),
                refreshResult);

        RelayPublisherOptions? capturedOptions = null;
        _relayPublisherFactory.Create(Arg.Any<RelayPublisherOptions>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                capturedOptions = callInfo.Arg<RelayPublisherOptions>();
                return Task.FromResult(_publisher);
            });

        var relayOptions = new RelayClientOptions
        {
            BaseUrl = "http://hub.local",
            ApiKey = "api-key"
        };
        var sut = CreateSut(logger);
        var hosted = await sut.HostAsync(hostGameId, relayOptions, CancellationToken.None);

        hosted.ShouldBeTrue();
        capturedOptions.ShouldNotBeNull();
        return (sut, relayOptions, capturedOptions);
    }

}

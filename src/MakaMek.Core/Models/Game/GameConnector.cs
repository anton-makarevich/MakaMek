using System.Reactive.Subjects;
using AsyncAwaitBestPractices;
using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Logger;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.Transport;
using Sanet.Transport.SignalR.Client.Relay;

namespace Sanet.MakaMek.Core.Models.Game;

/// <summary>
/// Client-side counterpart of <see cref="GameManager"/>: owns the transport publishers used to
/// connect to a LAN server or join an online relay room and exposes connection state to the UI.
/// </summary>
public class GameConnector : IGameConnector
{
    private readonly ICommandPublisher _commandPublisher;
    private readonly ITransportFactory _transportFactory;
    private readonly IRelayRoomClient? _relayRoomClient;
    private readonly IPublisherFactory? _relayPublisherFactory;
    private readonly IRelayHubConfigurationProvider? _relayHubConfigurationProvider;
    private readonly ILogger<GameConnector> _logger;
    private readonly IOnlineSessionLifetime _onlineSessionLifetime;
    private readonly Lock _onlineSessionGate = new();

    private ITransportPublisher? _relayPublisher;
    private ITransportPublisher? _lanPublisher;
    private string? _lanServerAddress;
    private string? _roomCode;
    private string? _sessionToken;
    private Guid? _deviceSessionId;
    private bool _isDisposed;
    private int _pendingOnlineJoins;
    private bool _isOnlineSessionLifetimeAcquired;
    private readonly IOnlineStatusForwarder? _forwarder;
    private readonly BehaviorSubject<ConnectionStatus> _fallbackOnlineStatus = new(ConnectionStatus.NotConnected);

    public GameConnector(
        ICommandPublisher commandPublisher,
        ITransportFactory transportFactory,
        ILogger<GameConnector> logger,
        IOnlineSessionLifetime onlineSessionLifetime,
        IRelayRoomClient? relayRoomClient = null,
        IPublisherFactory? relayPublisherFactory = null,
        IRelayHubConfigurationProvider? relayHubConfigurationProvider = null,
        IOnlineStatusForwarder? onlineStatusForwarder = null)
    {
        _commandPublisher = commandPublisher;
        _transportFactory = transportFactory;
        _logger = logger;
        _onlineSessionLifetime = onlineSessionLifetime;
        _relayRoomClient = relayRoomClient;
        _relayPublisherFactory = relayPublisherFactory;
        _relayHubConfigurationProvider = relayHubConfigurationProvider;
        _forwarder = onlineStatusForwarder;
    }

    public bool IsConnected { get; private set; }

    /// <inheritdoc />
    public bool CanReconnect => _roomCode != null || _lanServerAddress != null;

    public Guid? ConnectedHostGameId { get; private set; }

    public RelayClientError? OnlineError { get; private set; }

    /// <summary>
    /// Gets the connection status of the online join session. Remains
    /// <see cref="ConnectionStatus.NotConnected"/> while no online room has been joined.
    /// </summary>
    public IObservable<ConnectionStatus> OnlineConnectionStatus => _forwarder?.OnlineConnectionStatus ?? _fallbackOnlineStatus;

    public async Task ConnectToLan(string serverAddress)
    {
        OnlineError = null;

        ITransportPublisher? publisher = null;
        try
        {
            publisher = await _transportFactory.CreateAndStartClientPublisher(serverAddress);

            var adapter = _commandPublisher.Adapter;
            // Remove only the previously owned LAN publisher; other flows' publishers
            // (e.g. the shared local RxTransportPublisher) must stay registered.
            await _lanPublisher.RemoveAndDisposeAsync(adapter, _logger);
            _lanPublisher = null;
            adapter.AddPublisher(publisher);
            _lanPublisher = publisher;
            _lanServerAddress = serverAddress;

            ConnectedHostGameId = null;
            IsConnected = true;
            _logger.LogConnectedToLanServer(serverAddress);
        }
        catch (Exception ex)
        {
            _logger.LogFailedToConnectToLanServer(serverAddress, ex);
            if (publisher is IAsyncDisposable asyncDisposable)
            {
                try
                {
                    await asyncDisposable.DisposeAsync();
                }
                catch
                {
                    // Swallow to avoid masking the original failure
                }
            }
            IsConnected = false;
        }
    }

    public async Task JoinOnline(
        string roomCode,
        string? sessionToken,
        CancellationToken cancellationToken = default)
    {
        OnlineError = null;
        // Reset any status carried over from a previous join session before rejoining
        _forwarder?.Reset();

        AcquireOnlineSessionLifetime();
        try
        {
            // Wait for persisted hub configuration before reading the active values below
            var relayOptions = _relayHubConfigurationProvider is null
                ? null
                : await _relayHubConfigurationProvider.GetActiveOptions();

            // Online joining requires the relay room client, publisher factory, and an active hub configuration
            if (_relayRoomClient is null
                || _relayPublisherFactory is null
                || relayOptions is null
                || string.IsNullOrWhiteSpace(relayOptions.BaseUrl))
            {
                OnlineError = new RelayClientError(
                    RelayClientErrorCode.ConfigurationError,
                    "Relay joining is not configured on this platform.");
                return;
            }

            ITransportPublisher? publisher = null;
            RelayConnectionResult? connection = null;
            try
            {
                var relayConnector = new RelayRoomConnector(
                    _relayRoomClient, _relayPublisherFactory, _commandPublisher.Adapter, _logger);
                connection = await relayConnector.ConnectAsync(
                    roomCode, sessionToken, relayOptions, cancellationToken);

                if (connection.Error is { } joinError)
                {
                    OnlineError = joinError;
                    return;
                }

                publisher = connection.Publisher;
                await InstallRelayPublisher(publisher!, roomCode, connection);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await publisher.RemoveAndDisposeAsync(_commandPublisher.Adapter, _logger);
                await RemoveRelayMembershipIfJoined(roomCode, connection?.SessionToken, connection?.DeviceSessionId);
                throw;
            }
            catch (Exception)
            {
                OnlineError = new RelayClientError(
                    RelayClientErrorCode.NetworkError,
                    "Failed to connect the client to the relay.");
                await publisher.RemoveAndDisposeAsync(_commandPublisher.Adapter, _logger);
                await RemoveRelayMembershipIfJoined(roomCode, connection?.SessionToken, connection?.DeviceSessionId);
            }
        }
        finally
        {
            CompleteOnlineJoin();
        }
    }

    private void AcquireOnlineSessionLifetime()
    {
        lock (_onlineSessionGate)
        {
            _pendingOnlineJoins++;
            if (_isOnlineSessionLifetimeAcquired) return;

            _isOnlineSessionLifetimeAcquired = true;
            _onlineSessionLifetime.Acquire(OnlineSessionRole.Guest);
        }
    }

    private void CompleteOnlineJoin()
    {
        lock (_onlineSessionGate)
        {
            _pendingOnlineJoins--;
            ReleaseOnlineSessionLifetimeIfInactiveCore();
        }
    }

    private void ReleaseOnlineSessionLifetimeIfInactiveCore()
    {
        if (_pendingOnlineJoins > 0 || IsConnected || !_isOnlineSessionLifetimeAcquired) return;

        _isOnlineSessionLifetimeAcquired = false;
        _onlineSessionLifetime.Release();
    }

    private void ReleaseOnlineSessionLifetime()
    {
        lock (_onlineSessionGate)
        {
            if (!_isOnlineSessionLifetimeAcquired) return;

            _isOnlineSessionLifetimeAcquired = false;
            _onlineSessionLifetime.Release();
        }
    }

    private async Task InstallRelayPublisher(
        ITransportPublisher publisher,
        string roomCode,
        RelayConnectionResult connection)
    {
        var adapter = _commandPublisher.Adapter;
        // Remove only the previously owned relay publisher; other flows' publishers
        // (e.g. the shared local RxTransportPublisher) must stay registered.
        await _relayPublisher.RemoveAndDisposeAsync(adapter, _logger);
        _relayPublisher = null;
        adapter.AddPublisher(publisher);
        adapter.RegisterDisconnectHandler(OnRelayHostDisconnected);

        _relayPublisher = publisher;
        _roomCode = roomCode;
        _sessionToken = connection.SessionToken;
        _deviceSessionId = connection.DeviceSessionId;

        ConnectedHostGameId = connection.HostGameId;
        IsConnected = true;
        _forwarder?.Start(adapter);
        _logger.LogJoinedRelayRoom(roomCode, connection.GameId, connection.Version, connection.HostGameId);
    }

    private async Task RemoveRelayMembershipIfJoined(
        string roomCode,
        string? sessionToken,
        Guid? deviceSessionId)
    {
        if (sessionToken is null || deviceSessionId is not { } deviceId) return;
        await RemoveRelayMembership(roomCode, sessionToken, deviceId);
    }

    /// <summary>
    /// Invoked when the relay publisher reports that the host has disconnected from the room.
    /// Synthesizes a local <see cref="GameEndedCommand"/> delivered through the shared command
    /// pipeline so the client reacts the same way it would if the server had sent the command,
    /// without requiring further network traffic. The command is dispatched through the local
    /// receive path rather than published to the (now disconnected) relay publisher.
    /// </summary>
    /// <param name="publisher">The publisher that lost its connection to the host.</param>
    private void OnRelayHostDisconnected(ITransportPublisher publisher)
    {
        if (publisher != _relayPublisher) return;
        if (!IsConnected) return;

        IsConnected = false;
        ReleaseOnlineSessionLifetime();

        var hostGameId = ConnectedHostGameId;
        ConnectedHostGameId = null;

        var command = new GameEndedCommand
        {
            GameOriginId = hostGameId ?? Guid.NewGuid(),
            Reason = GameEndReason.HostDisconnected,
            Timestamp = DateTime.UtcNow
        };
        _commandPublisher.Adapter.DispatchLocalCommand(command, publisher);
    }

    public Task Disconnect(CancellationToken cancellationToken = default) =>
        Teardown();

    /// <summary>
    /// Reuses the last successful LAN endpoint or online room session to establish a new publisher.
    /// </summary>
    public async Task<bool> Reconnect(CancellationToken cancellationToken = default)
    {
        if (_roomCode != null)
        {
            await JoinOnline(_roomCode, _sessionToken, cancellationToken);
            return IsConnected;
        }

        if (_lanServerAddress != null)
        {
            await ConnectToLan(_lanServerAddress);
            return IsConnected;
        }

        return false;
    }

    private async Task RemoveRelayMembership(string roomCode, string sessionToken, Guid deviceSessionId)
    {
        if (_relayRoomClient == null) return;
        try
        {
            await _relayRoomClient.RemoveMember(roomCode, sessionToken, deviceSessionId);
        }
        catch (Exception ex)
        {
            _logger.LogFailedToRemoveDeviceSessionFromRelayRoom(roomCode, ex);
        }
    }

    private void StartPublisherCleanup(out Task relayCleanupTask, out Task lanCleanupTask)
    {
        // Start both cleanups synchronously so their synchronous part (removing the
        // publishers from the adapter) runs before any await; only connector-owned
        // publishers are touched — other flows' publishers (e.g. the shared local
        // RxTransportPublisher) must stay registered on the adapter.
        relayCleanupTask = _relayPublisher.RemoveAndDisposeAsync(_commandPublisher.Adapter, _logger);
        _relayPublisher = null;
        lanCleanupTask = _lanPublisher.RemoveAndDisposeAsync(_commandPublisher.Adapter, _logger);
        _lanPublisher = null;
    }

    private async Task Teardown()
    {
        StartPublisherCleanup(out var relayCleanupTask, out var lanCleanupTask);

        // Stop forwarding online status
        _forwarder?.Reset();

        // Best-effort guest leave of the online room, if one is active
        if (_relayRoomClient != null && _roomCode != null && _sessionToken != null && _deviceSessionId != null)
        {
            await RemoveRelayMembership(_roomCode, _sessionToken, _deviceSessionId.Value);
        }
        _roomCode = null;
        _sessionToken = null;
        _deviceSessionId = null;
        _lanServerAddress = null;
        ReleaseOnlineSessionLifetime();

        await relayCleanupTask;
        await lanCleanupTask;

        ConnectedHostGameId = null;
        IsConnected = false;
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        // Stop forwarding online status
        _forwarder?.Reset();

        IsConnected = false;
        ConnectedHostGameId = null;

        // Start both publisher cleanups synchronously (their synchronous part removes
        // them from the adapter) and clear the fields before awaiting membership removal,
        // so a subsequent DisposeAsync() never needs to perform publisher cleanup.
        StartPublisherCleanup(out var relayCleanupTask, out var lanCleanupTask);

        // Best-effort guest leave of the online room, if one is active
        var membershipRemovalTask =
            _relayRoomClient != null && _roomCode != null && _sessionToken != null && _deviceSessionId != null
                ? RemoveRelayMembership(_roomCode, _sessionToken, _deviceSessionId.Value)
                : Task.CompletedTask;
        _roomCode = null;
        _sessionToken = null;
        _deviceSessionId = null;
        ReleaseOnlineSessionLifetime();

        async Task AwaitCleanupAfterMembershipRemoval()
        {
            await membershipRemovalTask;
            await relayCleanupTask;
            await lanCleanupTask;
        }

        AwaitCleanupAfterMembershipRemoval().SafeFireAndForget(ex =>
            _logger.LogErrorDuringGameConnectorTeardown(ex));

        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        await Teardown();

        GC.SuppressFinalize(this);
    }
}

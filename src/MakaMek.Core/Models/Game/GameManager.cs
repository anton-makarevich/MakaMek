using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Models.Logger;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Services.Logging.Factories;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;
using Sanet.Transport;
using Sanet.Transport.SignalR.Client.Relay;

namespace Sanet.MakaMek.Core.Models.Game;

/// <summary>
/// Orchestrates the lobby lifecycle. The transport bootstrap lives in
/// <see cref="RelayHostConnector"/> (relay) and <see cref="LanHostController"/> (LAN), and the
/// server game itself is owned by <see cref="ServerGameHost"/>; this class only sequences them and
/// exposes the lobby state.
/// </summary>
public class GameManager : IGameManager
{
    private readonly RelayHostConnector _relay;
    private readonly LanHostController _lan;
    private readonly ServerGameHost _server;
    private readonly IOnlineSessionLifetime _onlineSessionLifetime;
    private readonly SemaphoreSlim _hostingLifecycleGate = new(1, 1);
    private readonly Lock _hostingStateGate = new();
    private int _pendingOnlineInitializations;
    private bool _isDisposed;
    private readonly ILogger<GameManager> _logger;

    public GameManager(ICommandPublisher commandPublisher,
        IGameFactory gameFactory,
        ILocalizationService localizationService,
        ICommandLoggerFactory commandLoggerFactory,
        ILogger<GameManager> logger,
        IOnlineSessionLifetime onlineSessionLifetime,
        INetworkHostService? networkHostService = null,
        IRelayRoomClient? relayRoomClient = null,
        IPublisherFactory? relayPublisherFactory = null,
        IRelayHubConfigurationProvider? relayHubConfigurationProvider = null,
        IOnlineStatusForwarder? onlineStatusForwarder = null)
        : this(
            new RelayHostConnector(
                commandPublisher,
                relayRoomClient,
                relayPublisherFactory,
                relayHubConfigurationProvider,
                onlineStatusForwarder,
                logger),
            new LanHostController(commandPublisher, networkHostService, logger),
            new ServerGameHost(commandPublisher, gameFactory, localizationService, commandLoggerFactory),
            logger,
            onlineSessionLifetime)
    {
    }

    /// <summary>
    /// Wires the lifecycle collaborators directly so they can be supplied by tests or a factory
    /// instead of being built from the manager's own dependencies.
    /// </summary>
    private GameManager(
        RelayHostConnector relay,
        LanHostController lan,
        ServerGameHost server,
        ILogger<GameManager> logger,
        IOnlineSessionLifetime onlineSessionLifetime)
    {
        _logger = logger;
        _relay = relay;
        _lan = lan;
        _server = server;
        _onlineSessionLifetime = onlineSessionLifetime;
    }

    public async Task ResetForNewGame()
    {
        // Stop forwarding online status before tearing down any publishers
        _relay.ResetForwarding();

        // Remove and dispose any stale relay publisher before re-hosting
        await _relay.RemovePublisherAsync();

        // Remove LAN publisher and stop host service
        await _lan.StopAsync();

        // Dispose current server game if exists
        await _server.DisposeGameAsync();
    }

    public async Task<bool> InitializeLocalLobby(CancellationToken cancellationToken = default)
    {
        try
        {
            await _hostingLifecycleGate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        try
        {
            // Lock an active relay room before resetting, so the room stops accepting
            // joins. On failure keep the publisher and session state intact so a
            // subsequent cleanup attempt can retry the lock.
            if (!await LockOnlineRoom(cancellationToken))
            {
                _logger.LogDeferredLocalLobbyInitialization(RoomCode);
                return false;
            }

            await ResetForNewGame();
            ReleaseHostingLifetimeIfInactive();
            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }
            _server.Create();
            return true;
        }
        finally
        {
            _hostingLifecycleGate.Release();
        }
    }

    public async Task InitializeLobby(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _hostingLifecycleGate.WaitAsync(cancellationToken);
        try
        {
            // Reset before initializing new lobby
            await ResetForNewGame();
            ReleaseHostingLifetimeIfInactive();
            cancellationToken.ThrowIfCancellationRequested();

            await _lan.StartAsync(cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            _server.Create();
        }
        finally
        {
            _hostingLifecycleGate.Release();
        }
    }

    public async Task InitializeLobbyOnline(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_hostingStateGate)
        {
            _pendingOnlineInitializations++;
            _onlineSessionLifetime.Acquire(OnlineSessionRole.Host);
        }

        try
        {
            await _hostingLifecycleGate.WaitAsync(cancellationToken);
        }
        catch
        {
            lock (_hostingStateGate)
            {
                _pendingOnlineInitializations--;
            }
            ReleaseHostingLifetimeIfInactive();
            throw;
        }

        try
        {
            await InitializeLobbyOnlineCore(cancellationToken);
        }
        finally
        {
            lock (_hostingStateGate)
            {
                _pendingOnlineInitializations--;
            }
            ReleaseHostingLifetimeIfInactive();
            _hostingLifecycleGate.Release();
        }
    }

    private async Task InitializeLobbyOnlineCore(CancellationToken cancellationToken)
    {
        _relay.ClearError();

        // Lock the currently active relay room before resetting state
        if (!await TryLockActiveRelayRoom(cancellationToken)) return;

        _relay.ClearRoomState();

        // Reset before initializing new lobby (also clears any stale relay publisher)
        await ResetForNewGame();

        var relayOptions = await _relay.GetOptionsForHostingAsync();
        if (relayOptions is null) return;

        // The server game must exist before the relay room is created so the host
        // game id can be reported to the Hub and shared with joiners.
        _server.Create();

        bool hosted;
        try
        {
            hosted = await _relay.HostAsync(_server.GameId!.Value, relayOptions, cancellationToken);
        }
        catch
        {
            // The connector already cleaned up the partial relay session; dispose the
            // server game and its command logging before letting the cancellation escape.
            await _server.DisposeGameAsync();
            throw;
        }

        if (hosted) return;

        // The relay publisher is already cleaned up by the connector; dispose the
        // server game and its command logging the same way the failure path does.
        await _relay.CleanupAsync();
        await _server.DisposeGameAsync();
    }

    /// <summary>
    /// Locks the room of a previous hosting session so it stops accepting joins. A failed lock
    /// keeps the publisher and session state intact so a later cleanup can retry it.
    /// </summary>
    private async Task<bool> TryLockActiveRelayRoom(CancellationToken cancellationToken)
    {
        if (await LockOnlineRoom(cancellationToken)) return true;

        _relay.FailToLockActiveRoom();
        return false;
    }

    /// <summary>
    /// Releases the hosting lifetime when no relay publisher remains and no online
    /// initialization is still pending. A retryable relay session (for example after a
    /// failed room lock) keeps the publisher and stays active.
    /// </summary>
    private void ReleaseHostingLifetimeIfInactive()
    {
        lock (_hostingStateGate)
        {
            if (!_relay.IsActive && _pendingOnlineInitializations == 0)
            {
                _onlineSessionLifetime.Release();
            }
        }
    }

    public Task<bool> LockOnlineRoom(CancellationToken cancellationToken = default) =>
        _relay.LockAsync(cancellationToken);

    public async Task StopHosting()
    {
        await _hostingLifecycleGate.WaitAsync();
        try
        {
            if (!await LockOnlineRoom())
            {
                // Keep the retryable relay state (publisher, room code, session token)
                // intact so a subsequent cleanup attempt can retry locking the room.
                _logger.LogDeferredHostingShutdown(RoomCode);
                return;
            }

            await _relay.RemovePublisherAsync();

            // Reset the session-scoped status stream once hosting is torn down
            _relay.ResetForwarding();

            await _lan.StopAsync();

            // The hosted game no longer has a transport; dispose its state so no
            // server game or command logger outlives the hosting session.
            await _server.DisposeGameAsync();

            ReleaseHostingLifetimeIfInactive();
        }
        finally
        {
            _hostingLifecycleGate.Release();
        }
    }

    public void SetBattleMap(IBattleMap battleMap) => _server.SetBattleMap(battleMap);

    public void SetServerConfig(GameServerConfig config) => _server.SetServerConfig(config);

    public void TryStartGame() => _server.TryStartGame();

    /// <inheritdoc />
    public bool IsGameStarted => _server.IsStarted;

    public string? GetLanServerAddress()
    {
        // Return address only if the host service is actually running
        return !IsLanServerRunning ? null : _lan.HubUrl;
    }
    
    public bool IsLanServerRunning => _lan.IsRunning;
    public bool CanStartLanServer => _lan.CanStart;
    public Guid? ServerGameId => _server.GameId;

    public string? RoomCode => _relay.RoomCode;
    public bool IsOnlineServerRunning => _relay.IsActive && _server.HasGame;
    public RelayClientError? OnlineError => _relay.Error;

    /// <inheritdoc />
    public IObservable<ConnectionStatus> OnlineConnectionStatus => _relay.ConnectionStatus;

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        // Stop forwarding online status
        _relay.ResetForwarding();

        // Dispose server game if it exists
        _server.DisposeGameOnly();

        // Remove LAN publisher from the adapter
        _lan.RemovePublisher();

        // Dispose network host
        _lan.DisposeHost();

        _server.DisposeLogging();

        // Release the relay connector's own fallback status subject
        _relay.Dispose();

        _onlineSessionLifetime.Release();

        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed) return;
        _isDisposed = true;

        // Stop forwarding online status
        _relay.ResetForwarding();

        // Dispose server game if it exists
        _server.DisposeGameOnly();

        // Dispose network host
        await _lan.DisposeHostAsync();

        // Lock the online relay room, if any, before tearing down the publisher
        await LockOnlineRoom();

        // Remove LAN publisher from the adapter
        _lan.RemovePublisher();

        // Remove and dispose online relay publisher if it exists
        await _relay.RemovePublisherAsync();

        _server.DisposeLogging();

        // Release the relay connector's own fallback status subject
        _relay.Dispose();

        _onlineSessionLifetime.Release();

        GC.SuppressFinalize(this);
    }
}

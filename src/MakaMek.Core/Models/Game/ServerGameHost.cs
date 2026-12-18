using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Models.Game.Factories;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Services.Logging.Factories;
using Sanet.MakaMek.Core.Services.Transport;
using Sanet.Localization;
using Sanet.MakaMek.Map.Models;

namespace Sanet.MakaMek.Core.Models.Game;

/// <summary>
/// Owns the server game of a hosted lobby: creation, background start, command logging, battle
/// map/reset/try-start forwarding and disposal. Extracted from <see cref="GameManager"/> so the
/// manager only orchestrates the lobby lifecycle and never touches the game instance itself.
/// </summary>
internal sealed class ServerGameHost
{
    private readonly ICommandPublisher _commandPublisher;
    private readonly IGameFactory _gameFactory;
    private readonly CommandLoggingSession _logging;
    private ServerGame? _serverGame;
    private GameServerConfig _hostConfig = GameServerConfig.Unlimited;

    public ServerGameHost(
        ICommandPublisher commandPublisher,
        IGameFactory gameFactory,
        ILocalizationService localizationService,
        ICommandLoggerFactory commandLoggerFactory)
        : this(
            commandPublisher,
            gameFactory,
            new CommandLoggingSession(commandPublisher, commandLoggerFactory, localizationService))
    {
    }

    /// <summary>
    /// Receives the command logging session directly so it can be supplied by tests or a factory.
    /// </summary>
    internal ServerGameHost(
        ICommandPublisher commandPublisher,
        IGameFactory gameFactory,
        CommandLoggingSession logging)
    {
        _commandPublisher = commandPublisher;
        _gameFactory = gameFactory;
        _logging = logging;
    }

    public Guid? GameId => _serverGame?.Id;

    public bool HasGame => _serverGame != null;

    public bool IsStarted => _serverGame != null && _serverGame.TurnPhase != PhaseNames.Start;

    /// <summary>
    /// Creates the server game, starts its listening loop in the background and attaches the
    /// command logger.
    /// </summary>
    public void Create()
    {
        // Create the game server instance with the host configuration installed before it
        // subscribes to commands, so no join can be admitted under a default configuration.
        _serverGame = _gameFactory.CreateServerGame(_commandPublisher, _hostConfig);
        // Start server listening loop in background
        _ = Task.Run(() => _serverGame?.Start());

        _logging.Attach(_serverGame);
    }

    public void SetBattleMap(BattleMap battleMap) => _serverGame?.SetBattleMap(battleMap);

    /// <summary>
    /// Records the host's configuration for every server game created from now on and applies it
    /// to the current one while its lobby is empty.
    /// </summary>
    /// <returns><see langword="false"/> when the current server game refused the update.</returns>
    public bool TryUpdateServerConfig(GameServerConfig config)
    {
        if (_serverGame is not null)
        {
            if (!_serverGame.TryUpdateServerConfig(config)) return false;
        }

        _hostConfig = config;
        return true;
    }

    public void TryStartGame() => _serverGame?.TryStartGame();

    /// <summary>
    /// Disposes the current server game, waiting briefly for disposal to complete, and detaches
    /// the command logger.
    /// </summary>
    public async Task DisposeGameAsync()
    {
        if (_serverGame != null)
        {
            _serverGame.Dispose();

            // Wait a bit for disposal to complete
            await Task.Delay(200);

            _serverGame = null;
        }

        _logging.Detach();
    }

    /// <summary>
    /// Disposes the current server game without waiting and detaches the command logger.
    /// </summary>
    public void DisposeGame()
    {
        _serverGame?.Dispose();
        _serverGame = null;
        _logging.Detach();
    }

    /// <summary>
    /// Disposes the current server game without waiting and without touching the command logger.
    /// </summary>
    public void DisposeGameOnly()
    {
        _serverGame?.Dispose();
        _serverGame = null;
    }

    /// <summary>
    /// Disposes the command logger without unsubscribing its handler.
    /// </summary>
    public void DisposeLogging() => _logging.DisposeLogger();
}

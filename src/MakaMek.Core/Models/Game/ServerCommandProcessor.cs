using System.Collections.Concurrent;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Logger;
using Sanet.MakaMek.Core.Utils;

namespace Sanet.MakaMek.Core.Models.Game;

/// <summary>
/// Validates and dispatches incoming client commands for a server game, including the
/// idempotency check that drops duplicate commands. Extracted from <see cref="ServerGame"/>
/// so the game class only exposes the authoritative state and phase transitions.
/// </summary>
internal sealed class ServerCommandProcessor
{
    private readonly ServerGame _game;
    private readonly IMechFactory _mechFactory;
    private readonly ConcurrentDictionary<Guid, byte> _processedCommandKeys = new();
    private readonly Lock _lobbyLock = new();

    public ServerCommandProcessor(ServerGame game, IMechFactory mechFactory, GameServerConfig serverConfig)
    {
        _game = game;
        _mechFactory = mechFactory;
        ServerConfig = serverConfig;
    }

    public GameServerConfig ServerConfig { get; private set; }

    public void ResetDuplicateTracking()
    {
        _processedCommandKeys.Clear();
    }

    public bool TryUpdateServerConfig(GameServerConfig config)
    {
        lock (_lobbyLock)
        {
            if (_game.Players.Count > 0) return false;
            ServerConfig = config;
            return true;
        }
    }

    public void Process(IGameCommand command)
    {
        if (command is not IClientCommand and not RequestGameLobbyStatusCommand) return;
        if (!_game.ShouldHandleCommand(command)) return;

        if (command is JoinGameCommand or RequestGameLobbyStatusCommand)
        {
            lock (_lobbyLock)
            {
                ProcessCommand(command);
            }
            return;
        }

        ProcessCommand(command);
    }

    private void ProcessCommand(IGameCommand command)
    {
        // Check for duplicate commands using an idempotency key
        if (command is IClientCommand { IdempotencyKey: not null } clientCommand)
        {
            if (!_processedCommandKeys.TryAdd(clientCommand.IdempotencyKey.Value, 0))
            {
                // Duplicate command detected - send error response
                _game.Logger.LogCommandRejectedAsDuplicate(command.GetType().Name, clientCommand.IdempotencyKey.Value);
                _game.CommandPublisher.PublishCommand(new ErrorCommand
                {
                    GameOriginId = _game.Id,
                    IdempotencyKey = clientCommand.IdempotencyKey.Value,
                    ErrorCode = ErrorCode.DuplicateCommand,
                    Timestamp = DateTime.UtcNow
                });
                return;
            }
        }

        var validationResult = Validate(command);
        if (!validationResult.IsValid)
        {
            Reject(command, validationResult.ErrorCode ?? ErrorCode.UnknownError);
            return;
        }

        // Handle PlayerLeftCommand before delegating to phase
        if (command is PlayerLeftCommand playerLeftCommand)
        {
            _game.HandlePlayerLeft(playerLeftCommand);
            _game.RecordCommand(command);
            return;
        }

        _game.DispatchToPhase(command);
        _game.RecordCommand(command);
    }

    private CommandValidationResult Validate(IGameCommand command)
    {
        var validationResult = _game.ValidateCommand(command);
        if (!validationResult.IsValid || command is not JoinGameCommand joinCommand) return validationResult;
        return ValidateForceBattleValue(joinCommand);
    }

    private CommandValidationResult ValidateForceBattleValue(JoinGameCommand joinCommand)
    {
        if (ServerConfig.MaxBattleValuePerPlayer is not { } maxBattleValue)
            return CommandValidationResult.Valid();

        var totalBattleValue = 0;
        foreach (var unitData in joinCommand.Units)
        {
            try
            {
                var unit = _mechFactory.Create(unitData);
                totalBattleValue += _game.BattleValueCalculator.CalculateBattleValue(unit).Total;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException)
            {
                _game.Logger.LogCommandValidationException(
                    nameof(JoinGameCommand),
                    joinCommand.IdempotencyKey?.ToString() ?? "none",
                    ex.Message,
                    ex);
                return CommandValidationResult.Invalid(ErrorCode.ValidationFailed);
            }
        }

        return totalBattleValue > maxBattleValue
            ? CommandValidationResult.Invalid(ErrorCode.BattleValueLimitExceeded)
            : CommandValidationResult.Valid();
    }

    /// <summary>
    /// Reports a phase-level rejection and releases its idempotency key because the command had
    /// no effect and may be retried after the game state changes.
    /// </summary>
    public void RejectPhaseCommand(IGameCommand command, ErrorCode errorCode)
    {
        var idempotencyKey = ReleaseIdempotencyKey(command);
        LogRejection(command, idempotencyKey, errorCode);
        PublishRejection(idempotencyKey, errorCode);
    }

    /// <summary>
    /// Reports a rejected command to its requester. The idempotency key is released because a
    /// rejected command had no effect, so a corrected retry with the same key must be processed.
    /// </summary>
    private void Reject(IGameCommand command, ErrorCode errorCode)
    {
        var idempotencyKey = ReleaseIdempotencyKey(command);
        LogRejection(command, idempotencyKey, errorCode);
        PublishRejection(idempotencyKey, errorCode);
    }

    private void LogRejection(IGameCommand command, Guid? idempotencyKey, ErrorCode errorCode)
    {
        _game.Logger.LogCommandRejectedByValidationFailure(
            command.GetType().Name,
            idempotencyKey?.ToString() ?? "none",
            errorCode);
    }

    private Guid? ReleaseIdempotencyKey(IGameCommand command)
    {
        Guid? idempotencyKey = command is IClientCommand { IdempotencyKey: { } key } ? key : null;
        if (idempotencyKey is { } processedKey) _processedCommandKeys.TryRemove(processedKey, out _);
        return idempotencyKey;
    }

    private void PublishRejection(Guid? idempotencyKey, ErrorCode errorCode)
    {
        _game.CommandPublisher.PublishCommand(new ErrorCommand
        {
            GameOriginId = _game.Id,
            IdempotencyKey = idempotencyKey,
            ErrorCode = errorCode,
            Timestamp = DateTime.UtcNow
        });
    }
}

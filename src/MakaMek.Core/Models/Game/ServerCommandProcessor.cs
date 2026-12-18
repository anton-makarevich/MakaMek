using System.Collections.Concurrent;
using Sanet.MakaMek.Core.Models.Logger;
using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;

namespace Sanet.MakaMek.Core.Models.Game;

/// <summary>
/// Validates and dispatches incoming client commands for a server game, including the
/// idempotency check that drops duplicate commands. Extracted from <see cref="ServerGame"/>
/// so the game class only exposes the authoritative state and phase transitions.
/// </summary>
internal sealed class ServerCommandProcessor
{
    private readonly ServerGame _game;
    private readonly ConcurrentDictionary<Guid, byte> _processedCommandKeys = new();
    private readonly AsyncLocal<DispatchContext?> _currentDispatch = new();

    public ServerCommandProcessor(ServerGame game)
    {
        _game = game;
    }

    public void ResetDuplicateTracking()
    {
        _processedCommandKeys.Clear();
    }

    public void Process(IGameCommand command)
    {
        if (command is not IClientCommand and not RequestGameLobbyStatusCommand) return;
        if (!_game.ShouldHandleCommand(command)) return;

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

        var validationResult = _game.ValidateCommand(command);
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

        var context = new DispatchContext();
        var previousDispatch = _currentDispatch.Value;
        _currentDispatch.Value = context;
        try
        {
            _game.DispatchToPhase(command);
        }
        finally
        {
            _currentDispatch.Value = previousDispatch;
        }

        if (context.Rejected) return;
        _game.RecordCommand(command);
    }

    /// <summary>
    /// Rejects a command that passed preliminary validation but was refused by the phase while
    /// dispatching it, so the requester gets the reason and the command is not recorded.
    /// </summary>
    public void RejectDuringDispatch(IGameCommand command, ErrorCode errorCode)
    {
        if (_currentDispatch.Value is { } context) context.Rejected = true;
        Reject(command, errorCode);
    }

    /// <summary>
    /// Reports a rejected command to its requester. The idempotency key is released because a
    /// rejected command had no effect, so a corrected retry with the same key must be processed.
    /// </summary>
    private void Reject(IGameCommand command, ErrorCode errorCode)
    {
        var idempotencyKey = GetIdempotencyKey(command);
        if (idempotencyKey is { } key) _processedCommandKeys.TryRemove(key, out _);
        _game.Logger.LogCommandRejectedByValidationFailure(
            command.GetType().Name,
            idempotencyKey?.ToString() ?? "none",
            errorCode);
        _game.CommandPublisher.PublishCommand(new ErrorCommand
        {
            GameOriginId = _game.Id,
            IdempotencyKey = idempotencyKey,
            ErrorCode = errorCode,
            Timestamp = DateTime.UtcNow
        });
    }

    private static Guid? GetIdempotencyKey(IGameCommand command) =>
        command is IClientCommand { IdempotencyKey: { } key } ? key : null;

    private sealed class DispatchContext
    {
        public bool Rejected { get; set; }
    }
}

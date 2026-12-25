using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Core.Models.Game.Phases;

public abstract class MainGamePhase : GamePhase
{
    private readonly TurnOrder _turnOrder;
    private int _remainingUnits;

    protected MainGamePhase(ServerGame game) : base(game)
    {
        _turnOrder = new TurnOrder();
    }

    public override void Enter()
    {
        CalculateTurnOrder(_turnOrder);
        SetNextPlayerActive();
    }

    /// <summary>
    /// Every alive unit acts by default. A phase in which only some units act overrides this.
    /// </summary>
    protected virtual void CalculateTurnOrder(TurnOrder turnOrder) =>
        turnOrder.CalculateOrder(Game.InitiativeOrder);

    private void SetNextPlayerActive()
    {
        while (_turnOrder.GetNextStep() is { } nextStep)
        {
            _remainingUnits = Math.Min(nextStep.UnitsToMove, CountUnitsStillToAct(nextStep.Player));
            if (_remainingUnits <= 0) continue;

            Game.SetActivePlayer(nextStep.Player, _remainingUnits);
            return;
        }

        Game.TransitionToNextPhase(Name);
    }

    protected void HandleUnitAction(IGameCommand command, Guid playerId)
    {
        if (playerId != Game.PhaseStepState?.ActivePlayer.Id
            || (command is IClientUnitCommand unitCommand && !IsActivePlayersUnit(unitCommand.UnitId)))
        {
            RejectCommand(command);
            return;
        }

        ProcessCommand(command);

        if (ShouldFinalizeUnitsTurn(command))
            CompleteUnitAction(playerId);
    }

    protected void CompleteUnitAction(Guid playerId)
    {
        var activePlayer = Game.PhaseStepState?.ActivePlayer;
        if (activePlayer?.Id != playerId) return;

        _remainingUnits = Math.Min(_remainingUnits - 1, CountUnitsStillToAct(activePlayer));
        if (_remainingUnits <= 0)
        {
            SetNextPlayerActive();
            return;
        }
        Game.SetActivePlayer(activePlayer, _remainingUnits);
    }

    /// <summary>
    /// Whether the unit still has to act in this phase. A unit put out of action mid-phase never does.
    /// </summary>
    protected virtual bool IsStillToAct(IUnit unit) => unit.IsStillToActIn(Name);

    private int CountUnitsStillToAct(IPlayer? player) =>
        player?.Units.Count(IsStillToAct) ?? 0;

    /// <summary>
    /// When false, the phase does not advance the per-step unit counter or republish the active player
    /// after this command (e.g. walk into water fall with standup still pending).
    /// </summary>
    protected virtual bool ShouldFinalizeUnitsTurn(IGameCommand command) => true;

    /// <summary>
    /// Tells the sender its command was not applied, so it does not wait for the acknowledgement
    /// timeout before it can act again.
    /// </summary>
    protected void RejectCommand(IGameCommand command, ErrorCode errorCode = ErrorCode.InvalidGameState)
    {
        Game.CommandPublisher.PublishCommand(new ErrorCommand
        {
            GameOriginId = Game.Id,
            IdempotencyKey = (command as IClientCommand)?.IdempotencyKey,
            ErrorCode = errorCode,
            Timestamp = DateTime.UtcNow
        });
    }

    private bool IsActivePlayersUnit(Guid unitId) =>
        Game.PhaseStepState?.ActivePlayer.Units.Any(unit => unit.Id == unitId) == true;

    protected abstract void ProcessCommand(IGameCommand command);
}

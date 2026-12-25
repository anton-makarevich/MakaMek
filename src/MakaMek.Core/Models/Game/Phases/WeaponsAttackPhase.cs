using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Logger;

namespace Sanet.MakaMek.Core.Models.Game.Phases;

public class WeaponsAttackPhase(ServerGame game) : MainGamePhase(game)
{
    private readonly HashSet<Guid> _declaredUnits = [];

    public override void Enter()
    {
        _declaredUnits.Clear();
        base.Enter();
    }

    public override void HandleCommand(IGameCommand command)
    {
        if (command is not IClientCommand clientCommand) return;

        switch (clientCommand)
        {
            case WeaponConfigurationCommand configCommand:
                ProcessWeaponConfiguration(configCommand);
                break;
            case WeaponAttackDeclarationCommand attackCommand:
                if (HasAlreadyDeclared(attackCommand))
                {
                    RejectWeaponDeclaration(attackCommand);
                    return;
                }

                if (IsBlockedByMovementAttack(attackCommand))
                {
                    Game.Logger.LogRejectingWeaponAttackDeclarationWithPendingMovementAttack(attackCommand.UnitId);
                    RejectWeaponDeclaration(attackCommand);
                    return;
                }

                HandleUnitAction(command, attackCommand.PlayerId);
                break;
        }
    }

    private bool HasAlreadyDeclared(WeaponAttackDeclarationCommand attackCommand) =>
        Game.Players.FirstOrDefault(player => player.Id == attackCommand.PlayerId)?
            .Units.FirstOrDefault(unit => unit.Id == attackCommand.UnitId)?.HasDeclaredWeaponAttack == true;

    private void RejectWeaponDeclaration(WeaponAttackDeclarationCommand attackCommand) =>
        Game.CommandPublisher.PublishCommand(new ErrorCommand
        {
            GameOriginId = Game.Id,
            IdempotencyKey = attackCommand.IdempotencyKey,
            ErrorCode = ErrorCode.InvalidGameState,
            Timestamp = DateTime.UtcNow
        });

    /// <summary>
    /// A charging or DFA'ing unit cannot fire this turn. An empty declaration is the unit's skip
    /// and is still accepted, so it can complete its weapons step.
    /// </summary>
    private bool IsBlockedByMovementAttack(WeaponAttackDeclarationCommand attackCommand)
    {
        if (attackCommand.WeaponTargets is not { Count: > 0 }) return false;

        var attacker = Game.Players
            .FirstOrDefault(player => player.Id == attackCommand.PlayerId)?
            .Units.FirstOrDefault(unit => unit.Id == attackCommand.UnitId);
        return attacker?.HasPendingMovementAttack == true;
    }

    /// <summary>
    /// A unit completes its weapons step once. A second declaration, for example from two senders
    /// acting for the same unit, must not consume the step of another unit.
    /// </summary>
    private bool HasAlreadyDeclared(WeaponAttackDeclarationCommand attackCommand) =>
        _declaredUnits.Contains(attackCommand.UnitId);

    private void ProcessWeaponConfiguration(WeaponConfigurationCommand configCommand)
    {
        Game.OnWeaponConfiguration(configCommand);
        var broadcastConfig = configCommand;
        broadcastConfig.GameOriginId = Game.Id;
        Game.CommandPublisher.PublishCommand(broadcastConfig);
    }

    protected override void ProcessCommand(IGameCommand command)
    {
        var attackCommand = (WeaponAttackDeclarationCommand)command;
        _declaredUnits.Add(attackCommand.UnitId);
        var broadcastAttack = attackCommand;
        broadcastAttack.GameOriginId = Game.Id;
        Game.OnWeaponsAttack(attackCommand);
        Game.CommandPublisher.PublishCommand(broadcastAttack);
    }

    public override PhaseNames Name => PhaseNames.WeaponsAttack;
}

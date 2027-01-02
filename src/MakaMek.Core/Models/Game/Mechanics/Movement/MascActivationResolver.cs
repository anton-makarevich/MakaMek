using Sanet.MakaMek.Core.Data.Game.Commands;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Data.Game.Commands.Server;
using Sanet.MakaMek.Core.Models.Units.Components;
using Sanet.MakaMek.Core.Models.Units.Mechs;

namespace Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;

internal enum MascActivationOutcome
{
    Rejected,
    Activated,
    MovementEnded
}

/// <summary>
/// Processes a MASC activation request: validates it, rolls the failure check, applies the turn
/// state, and delegates failed activations to <see cref="MascFailureResolver"/>.
/// </summary>
internal sealed class MascActivationResolver(ServerGame game)
{
    private readonly MascFailureResolver _failureResolver = new(game);

    public MascActivationOutcome Process(MascActivationCommand command)
    {
        if (!TryGetCandidate(command, out var mech, out var masc))
        {
            game.CommandProcessor.RejectPhaseCommand(command, ErrorCode.InvalidGameState);
            return MascActivationOutcome.Rejected;
        }

        var tier = masc.NextActivationTier;
        var threshold = game.RulesProvider.GetMascFailureThreshold(tier);
        var roll = game.DiceRoller.Roll2D6().Sum(dice => dice.Result);
        var isSuccessful = roll > threshold;

        var resolved = new MascActivationResolvedCommand
        {
            GameOriginId = game.Id,
            Timestamp = DateTime.UtcNow,
            UnitId = mech.Id,
            Roll = roll,
            ConsecutiveUseTier = tier,
            Threshold = threshold,
            IsSuccessful = isSuccessful,
            WasAutomaticFailure = tier >= Masc.MaxConsecutiveUseTier
        };
        game.OnMascActivationResolved(resolved);
        game.CommandPublisher.PublishCommand(resolved);

        if (isSuccessful) return MascActivationOutcome.Activated;

        return _failureResolver.Resolve(mech, command.PlayerId)
            ? MascActivationOutcome.MovementEnded
            : MascActivationOutcome.Activated;
    }

    private bool TryGetCandidate(
        MascActivationCommand command,
        out Mech mech,
        out Masc masc)
    {
        mech = null!;
        masc = null!;
        if (game.PhaseStepState?.ActivePlayer.Id != command.PlayerId) return false;

        var player = game.Players.FirstOrDefault(p => p.Id == command.PlayerId);
        if (player?.Units.FirstOrDefault(u => u.Id == command.UnitId) is not Mech candidate) return false;
        if (!candidate.CanActivateMasc) return false;

        var component = candidate.GetAllComponents<Masc>().FirstOrDefault(m => m.IsFunctional);
        if (component == null) return false;

        mech = candidate;
        masc = component;
        return true;
    }
}

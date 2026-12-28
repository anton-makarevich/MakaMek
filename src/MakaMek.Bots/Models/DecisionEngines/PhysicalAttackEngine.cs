using Sanet.MakaMek.Bots.Data;
using Sanet.MakaMek.Bots.Models.Logger;
using Sanet.MakaMek.Core.Data.Game.Commands.Client;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Units;

namespace Sanet.MakaMek.Bots.Models.DecisionEngines;

/// <summary>
/// Decision engine for the physical attack declaration phase.
/// <para>
/// Physical attack tactics are not implemented yet (M2/M3), so the unit the server expects to
/// declare sends a null declaration, which means "no attack". The server only advances the turn
/// order when it receives a <see cref="PhysicalAttackCommand"/>, so without this the phase would
/// stall forever.
/// </para>
/// <para>
/// Declarations alternate one unit at a time: each decision declares a single unit, and the server
/// activates the player again for its next unit. A unit that already declared, or skipped, has
/// finished its step and is never sent again.
/// </para>
/// </summary>
public class PhysicalAttackEngine : IBotDecisionEngine
{
    private readonly IClientGame _clientGame;

    public PhysicalAttackEngine(IClientGame clientGame)
    {
        _clientGame = clientGame;
    }

    public async Task MakeDecision(IPlayer player, ITurnState? turnState = null, BotSettings settings = default)
    {
        if (_clientGame.TurnPhase != PhaseNames.PhysicalAttack) return;

        var map = _clientGame.BattleMap;
        if (map == null) return;

        var allUnits = _clientGame.Players.SelectMany(p => p.Units).ToList();
        var unit = player.AliveUnits.FirstOrDefault(candidate =>
            candidate.IsStillToActIn(PhaseNames.PhysicalAttack)
            && _clientGame.PhysicalAttackEligibility.HasAnyOption(candidate, allUnits, map));
        if (unit == null) return;

        var command = new PhysicalAttackCommand
        {
            GameOriginId = _clientGame.Id,
            PlayerId = player.Id,
            UnitId = unit.Id,
            Declaration = null
        };

        if (!await _clientGame.DeclarePhysicalAttack(command))
            _clientGame.Logger.LogBotCouldNotDeclarePhysicalAttackPhaseEnd(player.Name, unit.Id);
    }
}

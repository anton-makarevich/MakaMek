using Microsoft.Extensions.Logging;
using Sanet.MakaMek.Core.Data.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics;
using Sanet.MakaMek.Core.Models.Game.Phases;
using Sanet.MakaMek.Core.Models.Game.Players;
using Sanet.MakaMek.Core.Models.Game.Rules;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Core.Models.Game.Mechanics.PhysicalAttack;
using Sanet.MakaMek.Core.Models.Game.Mechanics.BattleValue;

namespace Sanet.MakaMek.Core.Models.Game;

public interface IGame
{
    ILogger Logger { get; }
    IReadOnlyList<IPlayer> Players { get; }
    int Turn { get; }
    PhaseNames TurnPhase { get; }
    PhaseStepState? PhaseStepState { get; }
    IObservable<int> TurnChanges { get; }
    IObservable<PhaseNames> PhaseChanges { get; }
    IObservable<PhaseStepState?> PhaseStepChanges { get; }

    IBattleMap? BattleMap { get; }
    void SetBattleMap(IBattleMap map);

    Guid Id { get; }

    /// <summary>
    /// The effective server configuration, or null until a client has received a snapshot.
    /// </summary>
    GameServerConfig? ServerConfig { get; }

    IToHitCalculator ToHitCalculator { get; }
    IBattleValueCalculator BattleValueCalculator { get; }
    IPhysicalAttackEligibility PhysicalAttackEligibility { get; }
    IPhysicalAttackCalculator PhysicalAttackCalculator { get; }
    IMovementAttackValidator MovementAttackValidator { get; }
    IRulesProvider RulesProvider { get; }
}
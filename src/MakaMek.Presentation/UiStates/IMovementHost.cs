using Sanet.MakaMek.Core.Data.Game.Commands.Client.Builders;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Data;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// The movement state's mutable view, handed to the controllers so they can drive the state machine
/// without the state exposing its fields. The members are explicit interface implementations on
/// <see cref="MovementState"/>: they are collaborators-only, not public API.
/// </summary>
internal interface IMovementHost
{
    BattleMapViewModel ViewModel { get; }

    IClientGame? Game { get; }

    MovementBoard Board { get; }

    MoveUnitCommandBuilder Builder { get; }

    MovementStep Step { get; }

    IUnit? SelectedUnit { get; set; }

    MovementPath? SelectedPath { get; set; }

    Guid? DeferredUnitId { get; set; }

    bool IsPostStandupMovement { get; set; }

    HexCoordinates? TargetHex { get; set; }

    ReachableArea? Reachability { get; set; }

    IReadOnlyList<HexReachabilityData> AvailableSurfaces { get; set; }

    IReadOnlyDictionary<HexDirection, MovementPath> PossibleDirections { get; set; }

    IReadOnlyDictionary<IUnit, MovementAttackCandidate> AttackCandidates { get; set; }

    MovementAttackDeclaration? PendingAttack { get; set; }

    bool CanPlayerAct { get; }

    void TransitionTo(MovementStep step);

    void CompleteMovement();

    void HighlightReachableHexes();

    void ClearHighlighting();
}

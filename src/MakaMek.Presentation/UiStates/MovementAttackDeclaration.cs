using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.ViewModels.Wrappers;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// An open charge/DFA declaration: the target, the full path including the attack leg, the declared
/// attack and the preview options shown while the player confirms it.
/// </summary>
public sealed record MovementAttackDeclaration(
    IUnit Target,
    MovementPath Path,
    PhysicalAttackDeclarationData Declaration,
    IReadOnlyList<PhysicalAttackOptionViewModel> Options);
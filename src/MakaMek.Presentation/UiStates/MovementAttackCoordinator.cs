using System.Globalization;
using Sanet.MakaMek.Core.Data.Game.Mechanics.PhysicalAttacks;
using Sanet.MakaMek.Core.Models.Game;
using Sanet.MakaMek.Core.Models.Game.Mechanics.Movement;
using Sanet.MakaMek.Core.Models.Map;
using Sanet.MakaMek.Core.Models.Units;
using Sanet.MakaMek.Map.Models;
using Sanet.MakaMek.Presentation.Models.Highlights;
using Sanet.MakaMek.Presentation.ViewModels;

namespace Sanet.MakaMek.Presentation.UiStates;

/// <summary>
/// Charge/DFA support for <see cref="MovementState"/>: which enemies are legal targets with the
/// cheapest validated path to each, their map highlights, and the declaration preview the
/// confirmation step shows. Kept out of the state so the state only orchestrates the steps.
/// </summary>
public sealed class MovementAttackCoordinator(BattleMapViewModel viewModel)
{
    public static IReadOnlyDictionary<IUnit, MovementAttackCandidate> FindCandidates(
        IClientGame game,
        IUnit? unit,
        MovementPath? path,
        MovementBoard board,
        MovementType movementType,
        int remainingMp,
        IReadOnlyDictionary<IUnit, MovementAttackCandidate>? resolvedTargets = null)
    {
        var candidates = new Dictionary<IUnit, MovementAttackCandidate>();

        if (unit is null
            || path is null
            || game.BattleMap is not { } map
            || game.PhaseStepState?.ActivePlayer is null
            || movementType.GetMovementAttackType() is not { } attackType)
            return candidates;

        var allUnits = AllUnits(game);
        // The target rule belongs to the movement attack validator; this class only adds the UI
        // concern of picking the cheapest legal path to each target it reports.
        var potentialTargets = game.MovementAttackValidator.GetPotentialTargets(unit, movementType, allUnits);
        var startPosition = path.Destination;
        var canMoveBackward = unit.CanMoveBackward(movementType);

        foreach (var target in potentialTargets)
        {
            if (resolvedTargets?.ContainsKey(target) == true) continue;
            // Every hex entered costs at least one MP, so a farther target needs no path search.
            if (startPosition.Coordinates.DistanceTo(target.Position!.Coordinates) > remainingMp) continue;

            var cheapest = FindCheapestAttackPath(
                game, unit, path, board, target, attackType, movementType, remainingMp,
                allUnits, map, startPosition, canMoveBackward);
            if (cheapest != null) candidates[target] = cheapest;
        }

        return candidates;
    }

    public void Highlight(
        IReadOnlyDictionary<IUnit, MovementAttackCandidate> candidates,
        MovementType movementType)
    {
        if (candidates.Count == 0) return;
        if (movementType.GetMovementAttackType() is not { } attackType) return;

        var coordinates = candidates.Keys
            .Where(unit => unit.Position != null)
            .Select(unit => unit.Position!.Coordinates)
            .ToHashSet();
        if (coordinates.Count == 0) return;

        var label = viewModel.LocalizationService.GetString($"PhysicalAttackType_{attackType}");
        viewModel.HighlightCoordinates(coordinates, new AttackReachableHighlight([label]));
    }

    public void ClearHighlights(IReadOnlyDictionary<IUnit, MovementAttackCandidate> candidates)
    {
        ClearHighlights(viewModel, candidates);
    }

    public static void ClearHighlights(
        BattleMapViewModel viewModel,
        IReadOnlyDictionary<IUnit, MovementAttackCandidate> candidates)
    {
        if (candidates.Count == 0) return;

        var coordinates = candidates.Keys
            .Where(unit => unit.Position != null)
            .Select(unit => unit.Position!.Coordinates)
            .ToHashSet();
        viewModel.RemoveHighlight<AttackReachableHighlight>(coordinates);
    }

    /// <summary>
    /// The cheapest path from the current position into the target's hex that the shared
    /// declaration validator accepts, or null when no such path exists.
    /// </summary>
    private static MovementAttackCandidate? FindCheapestAttackPath(
        IClientGame game,
        IUnit selectedUnit,
        MovementPath selectedPath,
        MovementBoard board,
        IUnit target,
        PhysicalAttackType attackType,
        MovementType movementType,
        int remainingMp,
        IReadOnlyList<IUnit> allUnits,
        IBattleMap map,
        HexPosition startPosition,
        bool canMoveBackward)
    {
        var targetCoordinates = target.Position!.Coordinates;
        var prohibited = board.ProhibitedHexes
            .Where(coordinates => coordinates != targetCoordinates)
            .ToHashSet();

        var reachability = map.GetReachableHexesForPosition(
            startPosition,
            remainingMp,
            canMoveBackward,
            movementType,
            prohibited,
            board.FriendlyUnitHexes,
            selectedUnit.Height,
            selectedUnit.MaxLevelChangeForward,
            selectedUnit.MaxLevelChangeBackward);

        var paths = map.GetPathsToHexWithAllFacings(
            startPosition,
            targetCoordinates,
            movementType,
            remainingMp,
            reachability,
            selectedUnit.Height,
            selectedUnit.MaxLevelChangeForward,
            selectedUnit.MaxLevelChangeBackward,
            prohibited,
            targetSurface: target.Position.Surface,
            approachWaypointOffset: game.RulesProvider.GetDfaAirborneBaseOffset());

        MovementAttackCandidate? cheapest = null;
        foreach (var path in paths.Values)
        {
            var declaration = new PhysicalAttackDeclarationData
            {
                AttackType = attackType,
                AttackerLimbs = [],
                TargetId = target.Id
            };

            var validation = game.MovementAttackValidator.Validate(
                selectedUnit,
                selectedPath.Append(path).ToData(),
                movementType,
                declaration,
                allUnits,
                map);
            if (!validation.IsValid || validation.Declaration is not { } validated) continue;

            if (cheapest == null || path.TotalCost < cheapest.Path.TotalCost)
                cheapest = new MovementAttackCandidate(target, path, validated);
        }

        return cheapest;
    }

    public IReadOnlyList<string> BuildDescription(
        IClientGame game,
        IUnit attacker,
        IUnit target,
        PhysicalAttackDeclarationData declaration)
    {
        var lines = new List<string>();
        var hexesMoved = declaration.HexesMoved ?? 0;
        lines.Add(string.Format(CultureInfo.InvariantCulture,
            GetString("PhysicalAttackDeclaration_MovementHexesMoved"), hexesMoved));

        var rules = game.RulesProvider;
        if (declaration.AttackType == PhysicalAttackType.Charge)
        {
            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                GetString("PhysicalAttackDeclaration_MovementDamage_Target"),
                rules.GetChargeDamage(attacker.Tonnage, hexesMoved)));
            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                GetString("PhysicalAttackDeclaration_MovementDamage_Attacker"),
                rules.GetChargeCollisionDamage(target.Tonnage)));
            lines.Add(GetString("PhysicalAttackDeclaration_ChargePsr"));
            lines.Add(GetString("PhysicalAttackDeclaration_ChargeMiss"));
        }
        else
        {
            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                GetString("PhysicalAttackDeclaration_MovementDamage_Target"),
                rules.GetDfaDamage(attacker.Tonnage)));
            lines.Add(string.Format(
                CultureInfo.InvariantCulture,
                GetString("PhysicalAttackDeclaration_MovementDamage_Attacker"),
                rules.GetDfaAttackerDamage(attacker.Tonnage)));
            lines.Add(GetString("PhysicalAttackDeclaration_DfaPsr"));
            lines.Add(GetString("PhysicalAttackDeclaration_DfaMiss"));
        }

        lines.Add(GetString("PhysicalAttackDeclaration_MovementFacing"));
        lines.Add(GetString("PhysicalAttackDeclaration_NoWeaponOrPhysicalAttacks"));
        return lines;
    }

    public string GetActionLabel(PhysicalAttackType? attackType) =>
        attackType switch
        {
            PhysicalAttackType.Charge => GetString("Action_DeclareCharge"),
            PhysicalAttackType.DFA => GetString("Action_DeclareDfa"),
            _ => GetString("Action_ConfirmMovementAttack")
        };

    private static List<IUnit> AllUnits(IClientGame game) =>
        [.. game.Players.SelectMany(player => player.Units)];

    private string GetString(string key) => viewModel.LocalizationService.GetString(key);
}

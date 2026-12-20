# Reachability API Analysis

## Implementation Status

| Issue | Status |
|-------|--------|
| 1.1 — Walk/jump return type mismatch | ✅ Fixed — both return `IReadOnlyList<HexReachabilityData>` with a unified contract (§1.5) |
| 1.2 — `cost` computed but unused | ✅ Resolved — kept: the surface selector displays it (§1.2) |
| 1.3 — API split across assemblies | ❌ Open |
| 1.4 — Hardcoded `maxLevelChange` | ✅ Fixed — moved to `IUnit` model properties |
| 2.1 — `FindShortestPath`/`FindLongestPath` duplication | ✅ Fixed — unified into `HexPathfinder.Find(PathRequest, MovementPathCache)` |
| 2.2 — Two separate cache instances | ✅ Fixed — single `MovementPathCache` keyed by `PathFindingMode` and complete request inputs |
| 2.3 — Consumer pattern repetition | ❌ Open |
| 3.1 — O(n) `Any()` lookups in `ReachableArea` | ✅ Fixed — now `HashSet`-backed |
| 3.2 — `AllReachableCoordinates` allocates on every access | ✅ Fixed — now `Lazy<HashSet>` cached |
| 4.3 — Extract level-change rules | ✅ Fixed — as `IUnit` properties (better than const) |
| 4.5 — Remove `cost` from return type | ✅ Resolved — kept: the surface selector displays it (§4.5) |

---

## Overview

The reachability API spans three layers:

| Layer | File | Purpose |
|-------|------|---------|
| **Low-level** | [BattleMap.cs](../../src/MakaMek.Map/Models/BattleMap.cs) façade delegating to [HexPathfinder.cs](../../src/MakaMek.Map/Pathfinding/HexPathfinder.cs), [JumpPathfinder.cs](../../src/MakaMek.Map/Pathfinding/JumpPathfinder.cs) and [HexReachabilityCalculator.cs](../../src/MakaMek.Map/Pathfinding/HexReachabilityCalculator.cs) | `GetReachableHexes`, `GetJumpReachableHexes`, `FindPath` |
| **Mid-level** | [BattleMapExtensions.cs](../../src/MakaMek.Core/Models/Map/BattleMapExtensions.cs) | `GetReachableHexesForUnit`, `GetReachableHexesForPosition`, `GetPathsToHexWithAllFacings` |
| **Models** | [ReachableArea.cs](../../src/MakaMek.Map/Models/ReachableArea.cs), [HexReachabilityData.cs](../../src/MakaMek.Map/Models/HexReachabilityData.cs) | Forward/backward reachable hex storage and landing-state entries |

```mermaid
graph TD
    subgraph Consumers
        MS["MovementState (UI)"]
        ME["MovementEngine (Bot)"]
        MT["MovementTools (MCP)"]
    end

    subgraph "Mid-level (MakaMek.Core)"
        GRHU["GetReachableHexesForUnit"]
        GRHP["GetReachableHexesForPosition"]
        GPHF["GetPathsToHexWithAllFacings"]
    end

    subgraph "Low-level (MakaMek.Map)"
        GRH["GetReachableHexes"]
        GJRH["GetJumpReachableHexes"]
        FP["FindPath"]
    end

    subgraph Data
        RD["ReachableArea"]
    end

    MS --> GRHP --> GRH
    MS --> GPHF --> FP
    ME --> GRHU --> GRHP
    ME --> GPHF
    MT --> GRHU
    MT --> GPHF
    GRHP --> GJRH
    GRHU --> GRHP
    GPHF --> FP
    GRHP --> RD
    GPHF -.-> RD
```

---

## 1. Inconsistencies

### 1.1 Return type mismatch between walk/run and jump reachability ✅ Fixed

> [!NOTE]
> Both methods now return `IReadOnlyList<HexReachabilityData>`, a unified record struct with `Coordinates`, `Surface`, and `Cost`. Issue #2040 aligned the result contract in §1.5.

Both low-level methods return the **same materialized result type** — [`IReadOnlyList<HexReachabilityData>`](../../src/MakaMek.Map/Models/HexReachabilityData.cs) — with the same start-hex and surface-policy rules.

### 1.2 `cost` field is computed but unused ✅ Resolved (kept)

`HexReachabilityData` keeps `int Cost`. The earlier claim that no consumer reads it was stale: [`HexReachabilityViewModel`](../../src/MakaMek.Presentation/ViewModels/Wrappers/HexReachabilityViewModel.cs) formats the surface selector option with `Surface_Option_WithCost` (`{0} — {1} MP`) from `Cost`, and the surface selector is shown when a walk/run destination has more than one reachable surface. The movement and reachability golden tests also assert the reported minimum cost. Removing the field would drop user-visible MP information from the surface picker and lose that regression signal, so it stays.

### 1.3 `IBattleMap` interface vs extension methods — split API surface ❌ Open

The `IBattleMap` interface exposes low-level methods (`GetReachableHexes`, `GetJumpReachableHexes`, `FindPath`), but the *actually useful* methods (`GetReachableHexesForUnit`, `GetReachableHexesForPosition`, `GetPathsToHexWithAllFacings`) live as extension methods in a different assembly (`MakaMek.Core`).

This means:
- The interface declares methods nobody calls directly except the extensions
- The extensions are in `Core` but the result models (`ReachableArea` / `HexReachabilityData`) live in `Map.Models` — a dependency inversion oddity
- You cannot mock the high-level API for testing without also mocking the low-level methods

### 1.4 Hardcoded BattleMech-specific rules in generic code ✅ Fixed

> [!NOTE]
> Values moved to `IUnit.MaxLevelChangeForward` / `MaxLevelChangeBackward` model properties, eliminating the 4-place duplication.

The hardcoded `maxLevelChange: 2` / `maxLevelChange: 0` have been removed from the generic extension code. The values are now declared as virtual properties on `Unit` (defaults `0`/`0`) with overrides on `Mech` (`2`/`0`). The extension methods accept parameters threaded from `unit.MaxLevelChangeForward` / `unit.MaxLevelChangeBackward`.

### 1.5 Walk/jump result contract split (issue #2040) ✅ Fixed

`GetReachableHexes` (walk/run) and `GetJumpReachableHexes` (jump) now share one explicit contract:

- **Materialized result:** both return an `IReadOnlyList<HexReachabilityData>` snapshot. Ordering is not part of the contract.
- **Start hex included for both:** when the start hex exists on the map and the movement budget is positive, both include the start coordinate at cost 0 on the supplied start surface (walk uses `HexPosition.Surface`; jump uses its `startSurface` argument). The start hex is never excluded by `prohibitedHexes`. A non-positive budget or an off-map start returns an empty list for both.
- **Surface policy:** walking reports every independently reachable surface per coordinate at its minimum cost (for example both Ground and Bridge on a bridge hex), because walking is surface-aware and the surface selector chooses between those landing states. Jumping reports one entry per reachable coordinate on the hex's highest surface (`GetHighestSurface`), because jumping ignores surface transitions, bridge clearance and road access and only checks the jump-height ceiling; its start entry still reports the actual supplied start surface. Both rules guarantee no duplicate `(Coordinates, Surface)` pairs.
- **Prohibited hexes:** walking cannot enter or pass through them; jumping passes over them and only excludes them as destinations.
- **Mid-level filtering:** `BattleMapExtensions.GetReachableHexesForPosition` filters out friendly-occupied stopping hexes for every movement type, but always keeps the unit's own start hex. The old walk-only start re-add workaround has been removed.

---

## 2. Redundancies

### 2.1 Massive code duplication between `FindShortestPath` and `FindLongestPath` ✅ Fixed

`FindShortestPath` and `FindLongestPath` have been unified into a single [`HexPathfinder.Find(PathRequest, MovementPathCache)`](../../src/MakaMek.Map/Pathfinding/HexPathfinder.cs) search (originally `BattleMap.FindPathCore`, now extracted from the map façade). The `PathFindingMode` enum (`Shortest`/`Longest`) controls the differing behaviors via branching inside the single search body, and `BattleMap.FindPath` builds the `PathRequest` and delegates to it.

### 2.2 Two separate `MovementPathCache` instances ✅ Fixed

`BattleMapFactory` assembles and injects a single per-map `MovementPathCache`, and the cache key includes `PathFindingMode`, `MovementType`, `MaxMovementPoints`, positions, height and level constraints so shortest and longest entries cannot collide.

### 2.3 Reachability is recomputed in `GetPathsToHexWithAllFacings` callers ❌ Open

All three consumers follow the exact same pattern:

`GetPathsToHexWithAllFacings` uses `ReachableArea` only to check `IsForwardReachable` / `IsBackwardReachable`. This is O(n) per call on an uncached list.

---

## 3. Performance Issues in `ReachableArea`

### 3.1 O(n) lookups on every query ✅ Fixed

```csharp
// Old: O(n) linear scans
public bool IsHexReachable(HexCoordinates hex) =>
    ForwardReachableHexes.Any(x => x.coordinates == hex) || 
    BackwardReachableHexes.Any(x => x.coordinates == hex);

// Fixed: O(1) HashSet lookup
public bool IsHexReachable(HexCoordinates hex) => _allReachableCoordinates.Value.Contains(hex);
```

Lookups are now `HashSet`-backed via `Lazy<HashSet<HexCoordinates>>` — O(1) instead of O(n).

### 3.2 `AllReachableCoordinates` recomputed on every access ✅ Fixed

```csharp
// Old: new HashSet allocated on every access
public IReadOnlySet<HexCoordinates> AllReachableCoordinates => 
    AllReachableHexes.Select(x => x.coordinates).ToHashSet();

// Fixed: Lazy<HashSet> — computed once, cached
public IReadOnlySet<HexCoordinates> AllReachableCoordinates => _allReachableCoordinates.Value;
```

Now backed by `Lazy<HashSet<HexCoordinates>>`, computed once and reused.

---

## 4. Simplification Opportunities

### 4.1 Unify `FindShortestPath` / `FindLongestPath` ✅ Done

Extract shared logic into a single method with a strategy parameter or delegate for the differing behaviors (priority, visit-check, result selection). This would eliminate ~100 lines of duplication.

### 4.2 Unify `GetReachableHexes` and `GetJumpReachableHexes` return types ✅ Done

Both methods now return `IReadOnlyList<HexReachabilityData>` with the shared contract in §1.5. The walk-only start re-add and surface patching in `GetReachableHexesForPosition` are gone; the remaining jump branch only picks the jump reachability entry point and leaves backward reachability empty.

### 4.3 Extract hardcoded level-change rules ✅ Done

Extracted as `IUnit.MaxLevelChangeForward` / `MaxLevelChangeBackward` model properties — better than standalone constants since it allows per-unit-type customization.

### 4.4 Cache lookup structures in `ReachableArea` ✅ Done

Add `Lazy<HashSet>` backing for `IsForwardReachable` / `IsBackwardReachable` / `AllReachableCoordinates` to avoid linear scans and repeated allocations.

### 4.5 Consider removing `cost` from `GetReachableHexes` return type ✅ Resolved (kept)

`Cost` stays because the surface selector UI consumes it to show each option's MP cost (`HexReachabilityViewModel` / `Surface_Option_WithCost`), and reachability golden tests assert it. See §1.2.

---

## Summary Table

| # | Category | Issue | Severity | Status |
|---|----------|-------|----------|--------|
| 1.1 | Inconsistency | Walk vs jump return types (surface info) | Medium | ✅ Fixed |
| 1.2 | Inconsistency | `cost` computed but never used | Low | ✅ Resolved — kept for surface selector UI |
| 1.3 | Inconsistency | API split across interface + extensions in different assemblies | Medium | ❌ Open |
| 1.4 | Inconsistency | Hardcoded BattleMech rules in generic code (4 places) | Medium | ✅ Fixed |
| 2.1 | Redundancy | ~90% duplicate code in shortest vs longest pathfinding | High | ✅ Fixed |
| 2.2 | Redundancy | Two identical cache instances | Low | ✅ Fixed |
| 2.3 | Redundancy | Same consumer pattern repeated 3 times | Low | ❌ Open |
| 3.1 | Performance | O(n) linear scans in `ReachableArea` lookups | Medium | ✅ Fixed |
| 3.2 | Performance | `AllReachableCoordinates` allocates on every access | Medium | ✅ Fixed |

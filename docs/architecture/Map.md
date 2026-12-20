# Map Module Architecture (MakaMek.Map)

## Overview
The Map module implements the core logic for the game's hex-based battle map. It encapsulates the structure, manipulation, and querying of map tiles (hexes), terrain, movement/pathfinding, line-of-sight (LOS), and firing arcs. The design supports extensibility (e.g., new terrain types, custom map generation) and efficient spatial calculations critical for gameplay.

`BattleMap` is a thin hex-store façade with an unchanged public API. Movement and visibility algorithms live in dedicated collaborators under `Pathfinding/`; map serialization lives in `Data/`. The split keeps the public surface stable while allowing each algorithm to be understood, tested, and changed on its own.

The façade also carries a coupling budget: it stays below the `CA1506` threshold (40 coupled types), and `MapArchitectureTests` guards the two edges that matter — the Map assembly must not depend on Core, Presentation, Bots or the Avalonia/UI layers, must not contain highlight state/types or depend on the Presentation highlight contracts, and `BattleMap` must not depend on `Generators`. New traversal or query behaviour belongs in a collaborator rather than back on `BattleMap`.

---

## Main Components

### 1. BattleMap
- **Purpose:** Public façade for the game map, holding all hexes and delegating traversal work.
- **Responsibilities:**
  - Stores map dimensions and a dictionary of hexes (by coordinates) in `HexGrid`.
  - Adds, retrieves, and iterates over hexes; validates map boundaries.
  - Delegates pathfinding to `HexPathfinder`, jump pathfinding to `JumpPathfinder`, reachability to `HexReachabilityCalculator` and LOS to `LineOfSightCalculator` (see sections 5 and 6).
  - Owns the movement and LOS caches, invalidates both when a hex is added or its terrain changes, and exposes matching clear APIs (`ClearMovementCache` / `ClearLosCache`). Also converts the map to data objects for serialization.

### 1.1 HexGrid / IHexGrid
- **Purpose:** Owns hex storage; exposes the narrow read model the traversal algorithms consume.
- **Responsibilities:**
  - `HexGrid` (internal) stores hexes by `HexCoordinates`, enforces 1-based map bounds through the shared `HexCoordinates.IsWithinBounds(width, height)` predicate, and stamps the biome onto added hexes.
  - `IHexGrid` (internal) exposes only `GetHex` and `IsOnMap`; `Width` and `Height` stay on `HexGrid` itself, so algorithms never depend on the full `BattleMap` façade.

### 1.2 IHexMapReader
- **Purpose:** Narrow public read surface for callers that only need hex lookup and edge data.
- **Responsibilities:**
  - Exposes `GetHex` and `GetHexEdges`; `IBattleMap` extends it so a full map satisfies the narrower contract.
  - `TerrainBitmaskService` consumes `IHexMapReader` instead of the full map façade. Its raw, boundary and road connectivity masks share one 6-direction bit loop, with road connectivity built in a single pass over road/bridge neighbours.
  - `HexCoordinatesPixelExtensions.IsIntersectedBy` builds its flat-top outline from `HexagonGeometry.GetCorners()`.

### 2. Hex
- **Purpose:** Models a single hex tile on the map.
- **Responsibilities:**
  - Stores position (`HexCoordinates`), level (height), biome (stamped by the map), and a set of terrain objects supporting addition, removal, and queries.
  - Calculates movement cost (highest terrain cost), ceiling (level plus max terrain height), and terrain types present.
  - Converts itself to a serializable data object.
- **Presentation separation:** `Hex` is a gameplay/terrain model only. It carries no per-hex highlights, highlight observables, or highlight-rendering logic. Highlight contracts (`IHexHighlightType`, `MovementReachableHighlight`, `AttackReachableHighlight`, `LosBlockingHighlight`, including their localized `Render` text) and the `HexHighlightStore` overlay live in `MakaMek.Presentation` (`Sanet.MakaMek.Presentation.Models.Highlights`), owned by `BattleMapViewModel` and keyed by `HexCoordinates`. Map must not reference those presentation highlight types.

### 3. HexCoordinates
- **Purpose:** Represents a position in the hex grid using axial and cube coordinates.
- **Responsibilities:**
  - Stores Q (column), R (row), and derived S/X/Y/Z cube coordinates for advanced math.
  - Provides pixel positions for rendering.
  - Supplies methods for adjacency, neighbor lookup, direction calculation, and distance measurement.
  - Implements algorithms for lines between hexes (for LOS), firing arc calculations, and range queries.
  - Supports conversion to/from data objects and string representations.

### 4. HexDirection & HexPosition
- **HexDirection:** Enum representing the six possible directions in a hex grid (Top, TopRight, BottomRight, Bottom, BottomLeft, TopLeft). `SignedRotationTo` is the single turn-distance primitive (positive clockwise, negative counter-clockwise); `ShortestRotationTo`, `HexPosition.GetTurningCost` and `HexPosition.GetTurningSteps` all derive from it, and `Rotate` normalizes any integer step count.
- **HexPosition:** Combines a coordinate and facing direction, used for pathfinding and movement logic.

### 5. Pathfinding & Reachability
- **Collaborators:**
  - `HexPathfinder` — ground-movement search over the hex graph with caching and turning-segment construction. `PathFindingMode.Shortest` is A*, with the frontier ordered by path cost plus distance to target. `PathFindingMode.Longest` orders the frontier by hexes traveled (most first), then by distance to target; path cost is only a pruning guard, never a priority. It knows no terrain rules. `BattleMap` owns a single `MovementPathCache` whose key includes both positions (coordinates, facing, surface and airborne level), `MovementType`, `MaxMovementPoints`, `UnitHeight`, `MaxLevelChange`, `PathFindingMode`, and the jump-specific fields, so entries are only reused for the exact request that produced them. Adding a hex clears both caches; a hex terrain change invalidates movement and LOS entries that touch that coordinate.
  - `JumpPathfinder` — jump shortest-route search, deterministic first-legal-shortest-route selection, vertical profile and path construction. Each crossed hex costs one MP and must clear the jump ceiling supplied by `IHexJumpRules`.
  - `IHexMovementRules` / `HexMovementRules` — supplies the legal surface transitions into adjacent hexes and their entry/elevation cost (`HexTransition`), including bridge clearance, road/pavement access and elevation limits.
  - `IHexJumpRules` / `HexJumpRules` — supplies the jump ceiling (the unit's standing level in its start hex plus its jumping MP) and the reference-level crossing legality; shared by `JumpPathfinder` and `HexReachabilityCalculator`.
  - `HexPositionExtensions.ExpandTraversals` — shared ground-traversal expansion used by both `HexPathfinder` and `HexReachabilityCalculator`: neighbour and prohibited-hex lookup, required facing, turning cost and overflow-safe accumulated movement cost against the budget.
  - `PathRequest` — immutable inputs for one ground-movement search; `HexTransition` — one legal destination surface with its cost.
  - `HexReachabilityCalculator` — walk and jump reachability, both built on `HexBreadthFirstSearch` (cheapest cost per discovered node, re-visiting only when a cheaper route arrives); jump expansion uses the injected `IHexJumpRules` ceiling and crossing predicate.
- **Pathfinding:**
  - The map supports both standard (terrain/facing-aware) and jump (distance-only) movement.
  - Standard pathfinding accounts for turning costs, movement costs per terrain, and optionally prohibited hexes.
  - Returns a sequence of `PathSegment` objects representing each step (move/turn) with associated cost.
  - **Enhanced Parameters:** Both `FindPath` and reachability methods now support `prohibitedHexes` parameter for avoiding specific areas.
- **Jump profile:** Jump paths carry a single vertical profile on `HexPosition.AirborneLevel`. The destination is grounded (`null`); the start is grounded except for an adjacent jump, whose start carries the approach waypoint. The last translation's `From` (the approach position, `destination - 1`) is a hard waypoint at `max(referenceLevel(approach), referenceLevel(destination)) + offset`, where the offset is supplied by the rules layer (`IRulesProvider.GetDfaAirborneBaseOffset()`, currently 2 for the DFA mid-air base); the map itself defaults to 0. Line of sight adds the unit height on top. An adjacent jump therefore stores it on the start position. Other intermediate levels are linearly interpolated, rounded up, and clamped between the hex reference level and the jump ceiling. The same values feed path validity and DFA LOS; presentation is flat top-down 2D and does not render a vertical arc. A completed DFA leaves that approach waypoint on the attacker's `Position` (airborne for LOS) until the attack resolves.
- **Reachability contract:** `GetReachableHexes` and `GetJumpReachableHexes` both return a materialized `IReadOnlyList<HexReachabilityData>` covering every reachable landing state. Both include the start coordinate at cost 0 on the supplied start surface when the start hex exists and the budget is positive; a non-positive budget or off-map start returns empty, and the start hex is never excluded by prohibited or friendly-occupancy rules. Walking reports each independently reachable surface per coordinate at its minimum cost (e.g., both Ground and Bridge), while jumping reports one entry per reachable destination on the hex's highest surface because its terrain-agnostic rules have no surface transitions; the jump start entry still uses the supplied start surface. Prohibited hexes exclude only jump destinations (jumps pass over them). `BattleMapExtensions.GetReachableHexesForPosition` filters friendly-occupied stopping hexes for every movement type while always keeping the unit's own start hex, with no movement-type-specific start workaround.
- **Reachability:** Efficiently computes all hexes reachable within a movement budget, considering facing, terrain, and prohibited areas.
- **Jump movement:** Ignores terrain/facing for cost; each crossed hex costs 1 MP. The path must be a shortest route and every crossed hex (destination included) must satisfy `referenceLevel(hex) <= startLevel + availableJumpingMP`, where `startLevel` is the unit's standing level in the start hex (bridge deck when on a bridge, riverbed when in water). Both jump pathfinding and jump reachability take that ceiling and crossing predicate from the shared `IHexJumpRules`/`HexJumpRules` seam. `JumpPathfinder` picks the first legal shortest route deterministically rather than enumerating every route. `GetJumpReachableHexes` runs one breadth-first search through clear hexes and includes a destination only when its legal search distance equals the geometric distance. Prohibited hexes only exclude destinations: a jump passes over them. The jump cache key includes the jump MP budget because the ceiling depends on it.

### 6. Line-of-Sight (LOS)
- **LOS Calculation (`LineOfSightCalculator`):**
  - Determines if two hexes are mutually visible using the Total Warfare intervening-terrain predicate (p. 100) plus intervening-factor accumulation.
  - Walks the segments produced by `HexCoordinates.LineTo` and evaluates each intervening hex; it never re-implements line interpolation.
  - Uses a line-drawing algorithm on the hex grid, with special handling for ambiguous (divided) segments.
  - Intervening terrain/feature at `level` intervenes when it reaches the interpolated LOS line, is at/above both unit LOS levels, is adjacent to the attacker and at/above the attacker's LOS level, or is adjacent to the target and at/above the target's LOS level. Intervening hills (hex base level) block LOS with `Elevation`; intervening terrain features add their factor and block at total factor >= 3 with `InterveningTerrain`. Heightless empty-hex queries use only the interpolated LOS line.
  - `InterpolatedLosHeight` is recorded on each path entry as the geometric LOS line; the intervening predicate combines it with the TW both-units and endpoint-adjacency clauses. Heightless empty-hex queries carry an explicit query mode (for example from `WeaponRangeAnalyzer`).
  - Optional attacker and target base levels let an airborne position (a pending DFA approach) supply its absolute endpoint level instead of the surface standing level; such an endpoint is never treated as submerged. The path cache keys on coordinates plus endpoint LOS levels and query mode, so divided-line choices are reused only in the same endpoint context.
  - LOS paths are cached in `LineOfSightCache`, owned by `BattleMap` alongside the movement cache. The LOS cache stays concurrent for parallel queries; the movement cache remains single-threaded like the rest of the map state. Both are invalidated on map mutation and can be cleared explicitly.
  - Overload defaults match: both the `HexPosition` overload and the coordinate overload default endpoint surfaces to `Ground` and run in unit-query mode. Passing `null` for a coordinate endpoint surface keeps the optimistic Bridge inference for empty-hex queries, and passing `isHeightlessQuery: true` explicitly selects the legacy heightless query mode.
- **LOS Hex Listing:** every `LineOfSightResult` carries `HexPath`, the resolved hexes from the attacker toward the target with their individual intervening factors. Full evaluations never contain the attacker: an unblocked result ends with the target hex, while a blocked result stops at and includes the blocking hex. For adjacent or same-hex pairs there are no intervening hexes, so `HexPath` holds only the target. Early failures — an endpoint off the map or missing from the grid, and a partial water submersion — return an empty `HexPath` even for adjacent endpoints, so their `BlockingHexCoordinates` has no matching path entry. Entries are traversal context, not a list of intervening terrain only. `TotalInterveningFactor` sums only the intervening hexes on the path and never includes the target entry, including when a result is built through the `Unblocked`/`Blocked` factories.
- **Boundary Validation:** the shared `HexCoordinates.IsWithinBounds(width, height)` predicate backs `HexGrid.IsOnMap` and generator bounds checks, using 1-based coordinates.

### 7. Firing Arcs
- **FiringArc:** Enum representing forward, left, right, and rear arcs.
- **Arc Calculation:**
  - HexCoordinates provides methods to determine if a target is within a given arc (using vector math and angles).
  - Used for attack/defense logic and UI highlighting.

### 8. Terrain System
- **Terrains:**
  - Each hex may have multiple terrain objects (e.g., woods, clear), each with movement cost, height, and intervening (LOS) factor.
  - Terrain types are extensible via the `Terrains` subdirectory.
  - Terrain affects both movement and LOS calculations.
  - Road, pavement, and bridge travel surfaces and their surface-specific movement costs are classified in `TerrainExtensions`; `Hex`, `HexExtensions`, and `TerrainBitmaskService` share that classification for movement, water-entry handling, and road rendering bitmasks.

### 9. Factories & Generators
- **BattleMapFactory/IBattleMapFactory:**
  - Abstract map creation logic, enabling custom map generation for different scenarios or tests.
  - Factory methods return the `IBattleMap` abstraction, not the concrete `BattleMap`.
- **Terrain generation (`Generators/`):**
  - `MapGeneratorBuilder` is the single procedural map-generation API. It composes a base terrain plus ordered overlays (`WithTerrain`, `WithForestPatches`, `WithAlternatingRows`, `WithLakes`, `WithRivers`, `WithRoads`) and levels (`WithHills`) into an `ITerrainGenerator` returned by `Build()`. `WithSeed` makes generation reproducible; overlays are materialized at build time with independent RNG streams.
  - Every `Build()` creates a fresh per-build overlay context and level provider, so building is deterministic for a seed and side-effect free with respect to builder configuration. Lake, river and road overlays exchange generated water hexes through that context instead of shared builder fields; non-additive terrain overlays remove water they cover so roads place bridges only where water survives, and the documented order for bridges is `WithLakes` -> `WithRivers` -> `WithRoads`.
  - The builder's output is the internal `CompositeGenerator`, which applies the base terrain, ordered overlays (last matching overlay wins; additive overlays stack) and the level provider for each generated hex.
  - Building blocks are `PatchGenerator` (organic patches), `RiverPathGenerator`, `RoadPathGenerator`, `PathWalker`, `PathGeneratorBase` and `ILevelProvider` implementations (`FlatLevelProvider`, `HillLevelProvider`). Forest patches and alternating rows are builder options (`WithForestPatches`, `WithAlternatingRows`) rather than standalone generators.
  - `SingleTerrainGenerator` is a deliberately minimal uniform-terrain `ITerrainGenerator` retained for test fixtures and trivial maps. It performs no random generation or overlays.
  - `MapGenerationService` builds gameplay maps through `MapGeneratorBuilder`.
- **PathWalker (`Generators/`):**
  - Shared traversal primitive for the terrain path generators: a 1-based bounds check (`IsOnMap`) plus a breadth-first `Flood` that grows a set of hexes from a start hex.
  - `IsOnMap` delegates to the shared `HexCoordinates.IsWithinBounds(width, height)` predicate, so `HexGrid`, `PathWalker`, and the terrain generators share one bounds definition.
  - `PatchGenerator` and `RoadPathGenerator` use `Flood`, each supplying its own per-hex legality predicate, so that walk shape lives here once.
  - `RiverPathGenerator` only reuses the `IsOnMap` bounds check: its `RiverWalk.Run` selects one directed next hex per step and never calls `Flood`.
  - Every generator constructor validates its dimensions through `MapDimensionValidator` (width and height must be at least 1, throwing `ArgumentOutOfRangeException` with consistent messages).
- **PathGeneratorBase (`Generators/`):**
  - Shared setup for edge-to-center generators (`RoadPathGenerator`, `RiverPathGenerator`): map dimension validation via `MapDimensionValidator`, random/water/elevation inputs, path result merging, center calculation and edge-start selection that excludes existing water hexes.

---

## Relationships & Data Flow
- `BattleMap` owns a `HexGrid` and delegates pathfinding, jump pathfinding, reachability and LOS to `HexPathfinder`, `JumpPathfinder`, `HexReachabilityCalculator` and `LineOfSightCalculator`.
- The traversal collaborators depend on `IHexGrid` (storage) and, for movement, `IHexMovementRules` (ground terrain and elevation rules) or `IHexJumpRules` (jump ceiling and crossing rules); both are injectable for tests.
- Each `Hex` references its `HexCoordinates`, level/biome and a set of `Terrain` objects; it does not own highlight state.
- Per-coordinate highlights are presentation overlay state held by `HexHighlightStore` in `MakaMek.Presentation`, separate from the gameplay map model.
- Pathfinding, LOS, and firing arc logic operate on coordinates and hex data.
- Factories encapsulate map construction logic, supporting extensibility.

---

## Extensibility Points
- **Terrains:** Add new terrain types by extending the base `Terrain` class.
- **Map Generation:** Implement custom factories for scenario-specific maps.
- **LOS/Pathfinding:** The algorithms are isolated in `LineOfSightCalculator`, `HexPathfinder`, `JumpPathfinder` and `HexReachabilityCalculator`, with ground movement legality behind `IHexMovementRules` and jump ceiling/crossing legality behind `IHexJumpRules`, so they can be understood and tested independently of the `BattleMap` façade. These calculators are concrete, sealed implementations that `BattleMap` constructs and keeps in concrete fields; swapping one is a new implementation plus an explicit façade change, not runtime selection. New terrain behaviour is the intended extension point and needs no façade change.

---

## Summary
The Map module offers a robust, extensible foundation for hex-based spatial logic in MakaMek. It supports complex movement, terrain, and visibility rules while remaining performant and maintainable. All core responsibilities (map structure, pathfinding, LOS, terrain, and arcs) are encapsulated and decoupled for easy evolution.

# Map Module Architecture (MakaMek.Map)

## Overview
The Map module implements the core logic for the game's hex-based battle map. It encapsulates the structure, manipulation, and querying of map tiles (hexes), terrain, movement/pathfinding, line-of-sight (LOS), and firing arcs. The design supports extensibility (e.g., new terrain types, custom map generation) and efficient spatial calculations critical for gameplay.

`BattleMap` is a thin hex-store façade that delegates all movement and visibility algorithms to dedicated collaborators under `Pathfinding/`. The public map contract is the single slim `IBattleMap` gameplay/read/traversal surface (with `IHexMapReader` as its narrow read view); map serialization is available through the Map-owned `BattleMapDataExtensions.ToData()` extension seam instead of the interface, and DTOs live in `Data/`.

Map construction goes through `IBattleMapFactory` only. `BattleMap` has an internal constructor that receives its complete collaborator graph, and `BattleMapFactory` is the composition root that assembles the default graph (grid, caches, change tracker, pathfinders, reachability and LOS calculator) per map. The façade also carries a coupling budget: it stays below the `CA1506` threshold (40 coupled types), and `MapArchitectureTests` guards the edges that matter — the Map assembly must not depend on Core, Presentation, Bots or the Avalonia/UI layers, must not contain highlight state/types or depend on the Presentation highlight contracts, `BattleMap` must not depend on `Generators`, `IBattleMap` must not regain serialization/cache-control/dead members, and `BattleMap` must not instantiate its collaborators directly. New traversal or query behaviour belongs in a collaborator rather than back on `BattleMap`.

---

## Main Components

### 1. BattleMap
- **Purpose:** Public façade for the game map, holding all hexes and delegating traversal work.
- **Responsibilities:**
  - Stores map dimensions and a dictionary of hexes (by coordinates) in an injected `HexGrid`; the constructor is internal so `IBattleMapFactory` is the only public map-construction path.
  - Receives the complete collaborator graph (grid, movement/LOS caches, change tracker, `HexPathfinder`, `JumpPathfinder`, `HexReachabilityCalculator`, `LineOfSightCalculator`) through constructor injection and contains no construction wiring of its own.
  - Exposes the slim `IBattleMap` surface: dimensions/biome, `GetHexes`, `IsOnMap`, inherited `GetHex`/`GetHexEdges`, pathfinding, walk/jump reachability and both LOS overloads. `AddHex` remains a concrete construction/mutation path used by the factory and tests, not part of `IBattleMap`.
  - Adds, retrieves, and iterates over hexes; validates map boundaries.
  - Delegates pathfinding to `HexPathfinder`, jump pathfinding to `JumpPathfinder`, reachability to `HexReachabilityCalculator` and LOS to `LineOfSightCalculator` (see sections 5 and 6).
  - Keeps cache invalidation automatic: adding/replacing a hex clears both caches, and a tracked hex terrain change invalidates affected entries. `IBattleMap` exposes no cache-clear APIs (`ClearMovementCache` / `ClearLosCache` were removed).
  - Serialization is a separate Map-owned extension seam, `BattleMapDataExtensions.ToData(this IBattleMap map)`, producing `BattleMapData` from the map's biome and hexes. `ToData()` is not an `IBattleMap` member.
  - Dead helper `GetAffectedCoordinates` was removed from the map surface.

### 1.1 HexGrid / IHexGrid
- **Purpose:** Owns hex storage; exposes the narrow read model the traversal algorithms consume.
- **Responsibilities:**
  - `HexGrid` (internal) stores hexes by `HexCoordinates`, enforces 1-based map bounds through the shared `HexCoordinates.IsWithinBounds(width, height)` predicate, and stamps the biome onto added hexes.
  - `IHexGrid` (public implementation seam) exposes only `GetHex` and `IsOnMap`; `Width` and `Height` stay on `HexGrid` itself, so algorithms never depend on the full `BattleMap` façade. It is a collaborator injection seam for traversal tests/alternatives, not a parallel map API.

### 1.2 IHexMapReader
- **Purpose:** Narrow public read surface for callers that only need hex lookup and edge data.
- **Responsibilities:**
  - Exposes `GetHex` and `GetHexEdges`; `IBattleMap` extends it so a full map satisfies the narrower contract.
  - `TerrainBitmaskService` consumes `IHexMapReader` instead of the full map façade. Its raw, boundary and road connectivity masks share one 6-direction bit loop, with road connectivity built in a single pass over road, pavement and bridge neighbours.
  - `HexCoordinatesPixelExtensions.IsIntersectedBy` builds its flat-top outline from `HexagonGeometry.GetCorners()`.

### 2. Hex
- **Purpose:** Models a single hex tile on the map.
- **Responsibilities:**
  - Stores position (`HexCoordinates`), level (height), biome (stamped by the map), and a set of terrain objects supporting addition, removal, and queries.
  - Raises `TerrainsChanged` when its terrain collection changes and `LevelChanged` when its level changes; `WithLevel` routes through the level setter so tracked map hexes notify cache invalidation.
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
  - `HexPathfinder` — ground-movement search over the hex graph with caching and turning-segment construction. `PathFindingMode.Shortest` is A*, with the frontier ordered by path cost plus distance to target. `PathFindingMode.Longest` orders the frontier by hexes traveled (most first), then by distance to target; path cost is only a pruning guard, never a priority. It knows no terrain rules. Each map receives a single per-map `MovementPathCache` from the factory whose key includes both positions (coordinates, facing, surface and airborne level), `MovementType`, `MaxMovementPoints`, `UnitHeight`, `MaxLevelChange`, `PathFindingMode`, and the jump-specific fields, so entries are only reused for the exact request that produced them; same-hex turning paths carry the request's `MaxLevelChange` into the key as well. Adding a hex clears both caches; a tracked hex terrain or level change invalidates movement and LOS entries that touch that coordinate.
  - `JumpPathfinder` — jump shortest-route search, deterministic first-legal-shortest-route selection, vertical profile and path construction. Each crossed hex costs one MP and must clear the jump ceiling supplied by `IHexJumpRules`.
  - `IHexMovementRules` / `HexMovementRules` — supplies the legal surface transitions into adjacent hexes and their entry/elevation cost (`HexTransition`), including bridge clearance, road/pavement access and elevation limits.
  - `IHexJumpRules` / `HexJumpRules` — supplies the jump ceiling (the unit's standing level in its start hex plus its jumping MP), reference-level crossing legality, path surface choice and ground elevation change; shared by `JumpPathfinder` and `HexReachabilityCalculator` so path construction uses the same seam as crossing rules.
  - `HexPositionExtensions.ExpandTraversals` — shared ground-traversal expansion used by both `HexPathfinder` and `HexReachabilityCalculator`: neighbour and prohibited-hex lookup, required facing, turning cost and overflow-safe accumulated movement cost against the budget. `HexTransition.MovementCost` widens entry-cost and level-cost accumulation to `long` so rule-supplied near-`int.MaxValue` costs cannot wrap before that guard.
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
  - LOS paths are cached in a per-map `LineOfSightCache`, injected by the factory alongside the movement cache. The LOS cache stays concurrent for parallel queries; the movement cache remains single-threaded like the rest of the map state. Both are invalidated automatically on map mutation; `IBattleMap` exposes no explicit clear APIs.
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

### 9. Factories, Generators & Type Placement
- **BattleMapFactory/IBattleMapFactory:**
  - `IBattleMapFactory` is the single public map-construction path; `BattleMap` has no public constructor.
  - Factory methods return the `IBattleMap` abstraction, not the concrete `BattleMap`: `GenerateMap` (terrain generator), `CreateFromData` (deserialises `BattleMapData`), `CreateWithBiome` (copy with biome override) and `CreateEmpty` (basic/test/benchmark maps populated through the concrete mutation path).
  - `BattleMapFactory` is the composition root. Its constructor accepts injectable `IHexMovementRules`, `IHexJumpRules` and `BattleMapCollaboratorFactories`; defaults are assembled inside the factory for basic use. The Avalonia (`CoreServices`) and BotContainer (`BotContainerServices`) composition roots register the default rule implementations, `BattleMapCollaboratorFactories` and `BattleMapFactory` so DI can supply alternatives.
  - Per-map collaborator lifetimes: stateless rule implementations (`HexMovementRules`, `HexJumpRules`) are shared singletons; grid, movement/LOS caches, `HexTerrainChangeTracker`, pathfinders, reachability and LOS calculator are created fresh for every map through the injected `BattleMapCollaboratorFactories` delegates and never registered as shared singletons.
  - Collaborator seams: `IHexMovementRules`/`IHexJumpRules` are public interfaces, `BattleMapCollaboratorFactories` exposes per-map factory delegates, and the pathfinding/reachability/LOS/cache classes are public with virtual entry points so composition roots can supply alternative implementations. These are implementation collaborator seams, not alternate map capability APIs.
- **Biome terrain compatibility:** `BiomeTerrainCompatibilityPolicy` (Map-owned) is the single rule for whether a loaded biome can represent a map's terrain, checking every terrain entry on every hex including depth-zero water and mixed layers while treating elevation/depth/bridge height as properties rather than capability flags. It reads only already loaded manifests through the synchronous `IBiomeTerrainSupportLookup` (backed by the terrain cache snapshot): no biome is assumed available, known, or restricted by default. An omitted manifest declaration means universal legacy support. `BattleMapFactory.CreateWithBiome` rejects unknown/incompatible explicit targets before copying; `CreateFromData` normalizes a known incompatible declared biome to the default Grasslands ID only when that fallback is also loaded, otherwise preserving the declared ID and sparse hex data; `NormalizeBiome` gives `ServerGame.SetBattleMap` the same policy without copying compatible or unloaded maps.
- **Terrain generation (`Generators/`):**
  - `MapGeneratorBuilder` is the single procedural map-generation API. It composes a base terrain plus ordered overlays (`WithTerrain`, `WithForestPatches`, `WithAlternatingRows`, `WithLakes`, `WithRivers`, `WithRoads`) and levels (`WithHills`) into an `ITerrainGenerator` returned by `Build()`. `WithSeed` makes generation reproducible; overlays are materialized at build time with independent RNG streams.
  - Every `Build()` creates a fresh per-build overlay context and level provider, so building is deterministic for a seed and side-effect free with respect to builder configuration. Water-producing overlays register their covered coordinates in that context consistently: `WithLakes` records lake hexes, `WithRivers` records river hexes, and generic `WithTerrain<WaterTerrain>` plus water rows in `WithAlternatingRows` record water hexes. Non-additive terrain overlays remove water they cover so roads place bridges only where water survives; rivers receive the surviving tracked water set (lakes, earlier rivers and generic water) and terminate before it, and the documented order for bridges is `WithLakes` -> `WithRivers` -> `WithRoads`.
  - The builder's output is the internal `CompositeGenerator`, which applies the base terrain, ordered overlays (last matching overlay wins; additive overlays stack) and the level provider for each generated hex.
  - Building blocks are `PatchGenerator` (organic patches), `RiverPathGenerator`, `RoadPathGenerator`, `PathWalker`, `PathGeneratorBase` and `ILevelProvider` implementations (`FlatLevelProvider`, `HillLevelProvider`). Forest patches and alternating rows are builder options (`WithForestPatches`, `WithAlternatingRows`) rather than standalone generators.
  - `SingleTerrainGenerator` is a deliberately minimal uniform-terrain `ITerrainGenerator` retained for test fixtures and trivial maps. It performs no random generation or overlays.
  - `MapGenerationService` builds gameplay maps through `MapGeneratorBuilder`.
- **PathWalker (`Generators/`):**
  - Shared traversal primitive for the terrain path generators: a 1-based bounds check (`IsOnMap`) plus a breadth-first `Flood` that grows a set of hexes from a start hex.
  - `IsOnMap` delegates to the shared `HexCoordinates.IsWithinBounds(width, height)` predicate, so `HexGrid`, `PathWalker`, and the terrain generators share one bounds definition.
  - `PatchGenerator` and `RoadPathGenerator` use `Flood`, each supplying its own per-hex legality predicate, so that walk shape lives here once.
  - `RiverPathGenerator` only reuses the `IsOnMap` bounds check: its `RiverWalk.Run` selects one directed next hex per step and never calls `Flood`.
  - Every generator constructor validates its dimensions through `MapDimensionValidator` before any early-return branch (width and height must be at least 1, throwing `ArgumentOutOfRangeException` with consistent messages). `HillLevelProvider` validates even when coverage is zero or full or max elevation is non-positive.
- **PathGeneratorBase (`Generators/`):**
  - Shared setup for edge-to-center generators (`RoadPathGenerator`, `RiverPathGenerator`): map dimension validation via `MapDimensionValidator`, random/water/elevation inputs, path result merging, center calculation and edge-start selection that excludes existing water hexes and previously generated path hexes, so later rivers or roads in one batch cannot start on an existing generated path.

- **Map catalogue metadata (`BattleMapData.Source` / `JoinColumn`):**
  - `Source` is optional catalogue/file provenance, not gameplay state: omitted/blank values normalize to `"custom"` (user-created, imported or unknown provenance), trimmed values preserve their canonical package name (for example `"Map Set 2"`, `"Map Set 5"`, `"BattlePack: Fourth Succession War"`), and grouping/filtering is case-insensitive.
  - `JoinColumn` is optional MegaMek-style right-edge column metadata (board column 16, explicit `HexData` entries with `Q = width + 1`) kept for future tiling/joining; it is omitted from JSON when null and ignored by `BattleMapFactory.CreateFromData`, so previews, gameplay and map dimensions use only `HexData`.
  - `BattleMapDataExtensions.ToData(source, joinColumn)` carries the metadata through export; generated maps default to `"custom"` / no join column. `MapPreviewItem` exposes the metadata to the Select Map screen, which filters cards by source and keeps the metadata on import/export.
  - Bundled maps live in `src/MakaMek.Avalonia/MakaMek.Avalonia/Resources/Maps/` and are registered explicitly as `<EmbeddedResource>` in `MakaMek.Avalonia.csproj`. MegaMek `.board` conversion keeps columns 1–15/rows 1–17 as `HexData` and board column 16 as `JoinColumn`: `woods:1/2` → Light/Heavy Woods, `rough` → Rough, `water:N` → Water with `Height = -N`, `road` → Road, `pavement` → Pavement, `rubble` → Rubble, `bridge_elev`/`bridge_cf` → Bridge `Height`/`ConstructionFactor`; visual-only tokens (`foliage_elev`, `*_fluff`, `cliff_top`) are ignored and unsupported terrain tokens reject the board. `Pavement` is not yet fully supported, so maps containing pavement are excluded from the bundled catalogue for now. `MapsResourceTests` validates every embedded map's schema, coordinates, supported terrain values (currently excluding Pavement) and 15×17 runtime dimensions.
- **Type placement (`Data/` vs `Models/` vs `Generators/`):**
  - `Sanet.MakaMek.Map.Data` holds only serialization/wire DTOs: `BattleMapData`, `HexData`, `HexCoordinateData`, `HexPositionData`, `PathSegmentData` and `TerrainData`. `MapArchitectureTests` enforces this allowlist so new non-DTO types cannot land in the Data namespace.
  - Runtime domain/result models such as `HexReachabilityData` and `HexRenderData` live in `Sanet.MakaMek.Map.Models`.
  - Generator configuration such as `LevelConfiguration` lives in `Sanet.MakaMek.Map.Generators`.
  - Presentation rendering configuration (`HexRenderConfiguration`) lives in `Sanet.MakaMek.Presentation`; Map does not depend on it.

---

## Relationships & Data Flow
- `BattleMap` receives an injected `HexGrid` and delegates pathfinding, jump pathfinding, reachability and LOS to injected `HexPathfinder`, `JumpPathfinder`, `HexReachabilityCalculator` and `LineOfSightCalculator`.
- `BattleMapFactory` assembles the graph per map, wiring the traversal collaborators to the map's `IHexGrid` (storage), `IHexMovementRules` (ground terrain and elevation rules) and `IHexJumpRules` (jump ceiling and crossing rules); all seams are injectable for DI and tests.
- `IBattleMap` serialization goes through the Map-owned `BattleMapDataExtensions.ToData()` extension seam, while map construction remains on `IBattleMapFactory`.
- Each `Hex` references its `HexCoordinates`, level/biome and a set of `Terrain` objects; it does not own highlight state.
- Per-coordinate highlights are presentation overlay state held by `HexHighlightStore` in `MakaMek.Presentation`, separate from the gameplay map model.
- Pathfinding, LOS, and firing arc logic operate on coordinates and hex data.
- Factories encapsulate map construction logic, supporting extensibility.

---

## Extensibility Points
- **Terrains:** Add new terrain types by extending the base `Terrain` class.
- **Map Generation:** Implement custom factories for scenario-specific maps.
- **LOS/Pathfinding:** The algorithms are isolated in `LineOfSightCalculator`, `HexPathfinder`, `JumpPathfinder` and `HexReachabilityCalculator`, with ground movement legality behind `IHexMovementRules` and jump ceiling/crossing legality behind `IHexJumpRules`, so they can be understood and tested independently of the `BattleMap` façade. The factory injects the collaborators into `BattleMap` per map, and `BattleMapCollaboratorFactories` lets composition roots replace pathfinders, reachability or LOS via subclasses or replace rules through their interfaces. New terrain behaviour remains the intended extension point and needs no façade change.

---

## Summary
The Map module offers a robust, extensible foundation for hex-based spatial logic in MakaMek. It supports complex movement, terrain, and visibility rules while remaining performant and maintainable. All core responsibilities (map structure, pathfinding, LOS, terrain, and arcs) are encapsulated and decoupled for easy evolution.

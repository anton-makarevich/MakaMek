# AGENTS.md

This file provides guidance to AI coding agents when working with code in this repository.

## Overview

MakaMek is a cross-platform, turn-based tactical BattleTech implementation built with **.NET 11** and **AvaloniaUI**. It is inspired by [MegaMek](https://megamek.org/) but prioritizes simplicity and a mobile-/web-first UX. Runs on Windows, Linux, macOS, Web (WASM), Android, and iOS.

## Build & Test Commands

- **Build the whole solution:** `dotnet build MakaMek.slnx`
- **Run all tests:** `dotnet test MakaMek.slnx`
- **Run one test project:** `dotnet test tests/MakaMek.Core.Tests/MakaMek.Core.Tests.csproj`
- **Run a single test / filter:** `dotnet test tests/MakaMek.Core.Tests/MakaMek.Core.Tests.csproj --filter "FullyQualifiedName~SomeTestClass"`
- **Coverage (mirrors CI):**
  ```bash
  dotnet test tests/MakaMek.Core.Tests/MakaMek.Core.Tests.csproj \
    /p:CollectCoverage=true /p:CoverletOutputFormat=opencover \
    /p:ExcludeByAttribute=GeneratedCodeAttribute /p:Include=[Sanet.MakaMek.Core]*
  ```
  The coverage filter uses the source assembly name (test assembly name minus `.Tests`). See `skills/coverage-check`.
- **Diff-coverage (PR pipeline):** Each coverage workflow (`core`, `presentation`, `bots`, `avalonia`, `assets`, `localization`, `map`) uploads its raw coverlet `coverage.opencover.xml` as the `coverage-<module>` artifact on PRs. `.github/workflows/coverage-comment.yml` is triggered by `workflow_run`, waits until every module run for the PR head SHA is `completed`, downloads all artifacts, reads the PR's changed files and unified diff from the GitHub API (it deliberately does **not** check out PR code, so the privileged comment job is not a pwn-request target), and runs [Cocodif](https://github.com/sanet/Cocodif) **once** over the merged XML, so a PR gets a single sticky comment (`header: cocodif-coverage`) with one table. Cocodif is informational only — no `fail-under` gate — and reports line-level patch coverage of the added/modified lines; if the API diff is unavailable, empty, stale, truncated or oversized it falls back to whole-file coverage of the touched files; files without hunk data, such as pure renames, also use whole-file coverage. The module workflows intentionally check out the PR head rather than the merge commit so coverage matches the API diff; they do not validate the prospective merge result. The comment job invokes the CLI with repeated `-c`, `-f`, `--diff`, `--format auto`, `--include`, `--exclude`, `--title`, `--root`, `--output-format markdown`, and `-o`, and smoke-checks the installed CLI before reporting. For local diff-coverage, install or upgrade the pinned CLI with `mise run install-cocodif`.
- **Run the desktop app:** `dotnet run --project src/MakaMek.Avalonia/MakaMek.Avalonia.Desktop`
- **Run board-refresh benchmarks if working on that feature (BenchmarkDotNet, Release):** `mise run benchmarks` runs the real headless-app board refresh; add `-- --scene` for the UI-free `HexTerrainScene` benchmarks, `-- --render` for per-layer `HexRenderControl` benchmarks, `-- --preview` for the circle-vs-hex map preview benchmark, or `-- --unitstates` for the idle `UnitControl` state snapshots benchmark. Before/after baselines and workloads are recorded in `docs/analysis/battle-map-render-map-analysis.md` §10 and `docs/analysis/map-preview-renderer-benchmark.md`.
- **Analyzer gate (new/changed files only):** `mise run analyzer-gate`
  Analyzes changed C# files against `origin/main` (override with `ANALYZER_BASE`, or pass explicit files: `mise run analyzer-gate -- src/MakaMek.Core/SomeFile.cs`). CI calls this same task. The analyzer suite is enabled only for the reusable libraries (`Core`, `Presentation`, `Map`, `Services`, `Assets`, `Localization`, `Bots`); the shared Avalonia projects (`MakaMek.Avalonia`, `.Controls`, `.Desktop`, `MakaMek.Services.Avalonia`) get only the style pass, and tests, mobile/wasm heads, tools, source generators and infra are excluded. Rules and thresholds: root `.editorconfig` (analyzers `CA1501`/`CA1502`/`CA1505`/`CA1506`, Sonar `S3776`; style `IDE0005` unused usings, `IDE0028`/`IDE0300`/`IDE0301`/`IDE0302`/`IDE0303`/`IDE0304`/`IDE0305`/`IDE0306` collection expressions, `IDE0161` file-scoped namespaces, `IDE0078` pattern matching), `.globalconfig` (`CA1509`), and `CodeMetricsConfig.txt` (`CA1502: 15`, `CA1506: 40`). When `CodeMetricsConfig.txt` changes, the gate validates it via `dotnet build -warnaserror:CA1509`.
  The gate is **zero-tolerance for changed code**: it runs `dotnet format analyzers` and `dotnet format style` on the changed files (shared Avalonia projects run only the style pass) and fails on every finding that is not allowlisted in `tools/analyzer-gate/exclusions.txt`. The style pass covers the `.editorconfig` code-style rules: `IDE0005` (unused usings), the collection-expression family (`IDE0028`, `IDE0300`–`IDE0306`, matched with `when_types_exactly_match`), `IDE0161` (file-scoped namespaces; `IDE0160` stays off) and `IDE0078` (pattern matching). `IDE0005` is not reported on build without `GenerateDocumentationFile`, while `dotnet format style` does not need that property. The allowlist stays tiny: each entry is `path:RULE[:symbol]` (the symbol limits the exemption to the declaration the analyzer names) and must carry a comment naming the measured value and why the finding cannot be fixed here. An entry that matches no finding fails the gate, so remove entries once the debt is paid. The gate also fails when a changed file introduces a `#pragma warning disable`/`[SuppressMessage]` for a gated rule (including `IDE0005`) that the base ref did not have: fix the finding instead of suppressing it, and do not extend the allowlist for new debt. A custom source rule `AG0001` rejects record members whose type is an array or collection with reference-based equality (for example `record BattleMapData { List<HexData> HexData { get; init; } }`), matching Rider's "Type with suspicious equality is used as a member of a record type" warning; use a `class` for DTOs carrying collections or define explicit equality. The implementation is the .NET file-based app `tools/analyzer-gate/AnalyzerGate.cs` (identical behaviour on Ubuntu CI and Windows).
- **Architecture rules:** `mise run test-architecture` — ArchUnitNET checks for the Avalonia → Presentation → Core direction, UiState/command/mechanics placement, and ViewModel base types.

Assembly/root namespaces are prefixed `Sanet.` (e.g. `MakaMek.Core` → `Sanet.MakaMek.Core`), even though project/folder names omit it.

## Testing Conventions

Tests use **xUnit** + **Shouldly** (assertions) + **NSubstitute** (mocking). UI (Avalonia) is intentionally excluded from coverage; presentation logic lives in `MakaMek.Presentation` (ViewModels/UiStates) specifically so it *can* be unit-tested without the UI. Prefer adding logic there over the Avalonia layer.

## Dependency injection

- Do not instantiate shared services, resolvers, calculators, or other collaborators inside a
  class. Inject them through the constructor so the dependency graph is explicit, testable, and
  replaceable.
- Composition roots and factories and the DI registrations
  are the only places that wire the object graph. A service that needs another service must
  receive it, not create it.
- Collections, locks, value objects, and stateless internal policy objects may still be created
  inline. If an internal handler needs a service, inject that service into the handler and pass it
  from the composition root.

## Code style: extensions over static helpers

- Do not add free-standing static helper classes whose methods take a domain type as their first
  parameter. Expose type-specific behavior as extension methods on that type in a
  `<Type>Extensions` class.
- Use the C# 14 extension-block form already used across the codebase
  (`public static class FooExtensions { extension(Foo foo) { ... } }`) and place the extension in
  the layer that owns the added behavior.
- **Exception — source-generated logging:** `[LoggerMessage]` partial methods are declared in the
  traditional `this ILogger` form.
- `static` classes remain appropriate for genuine services, factories, and calculators that are
  injected or operate across several unrelated types. The rule targets helpers that only exist to
  graft methods onto one type.
- Example: `MovementPath.GetStopPosition(...)` and `PhysicalAttackDeclarationData.IsMovementAttack()`
  live in `MovementPathExtensions` / `PhysicalAttackDeclarationExtensions`, not in a
  `MovementStopRule` static helper.

## Code style: one public type per file

- Every public type (class, record, struct, interface, enum, delegate) lives in its own file named
  after that type (`UnitPreview.cs`, `UnitPreviewMetadata.cs`). Do not stack several public types in
  one file.
- Group closely related types in a folder that matches the namespace
  (`src/MakaMek.Services/Models/UnitPreviews/` → `Sanet.MakaMek.Services.Models.UnitPreviews`).
- Nested private/internal helper types may stay with their owner; the rule is about types consumed
  from outside their file.

## Code style: comments

- Keep comments to a minimum; code should explain itself through clear names and structure.
- XML documentation comments on methods are fine (docs are allowed).
- Inline comments should be rare. If code needs an inline comment to be understood, prefer
  renaming, extracting, or restructuring it instead.

## Versioning (required for PRs)

`Directory.Build.props` holds a single `<VersionPrefix>` for all packages. **Every PR that modifies files under `src/` must bump this version** — `pr-version-check.yml` fails the PR if the version is not greater than `main`. Bump it as part of your change.
- The version should only be incremented once per PR
- Test-only, docs-only, or infra-only PRs do not require a version bump.
- Agents may only bump the **patch** segment (e.g. `0.63.10` → `0.63.11`). Never change Major or Minor without explicit human approval.
- Commit messages follow Conventional Commits] (`feat`/`fix`/`docs`/`refactor`/`chore`/`build`, imperative subject).

## Architecture

The codebase is a layered set of projects; dependencies flow **Avalonia → Presentation → Core** (Core has no UI dependencies).

### Layers (`src/`)
- **MakaMek.Core** — Engine and all domain logic: game loop, state machine, phases, commands, units/components, combat & piloting mechanics, dice. No UI. This is where game rules live.
- **MakaMek.Map** — Hex-grid map representation, coordinates, terrain, map generation.
- **MakaMek.Presentation** — ViewModels and **UiStates** (per-phase interaction logic). The testable bridge between Core and the UI. Uses the `Sanet.MVVM` framework (see the `sanet-mvvm` skill before touching ViewModels/navigation/DI).
- **MakaMek.Avalonia** — AvaloniaUI views + per-platform heads (`.Desktop`, `.Android`, `.iOS`, `.Browser`) and shared `.Controls`.
- **MakaMek.Bots** — AI bot framework: per-phase decision engines, plus an experimental LLM-powered bot (agents/tools). Ships as a Docker BotAgent.
- **MakaMek.Services** — Platform-abstraction interfaces (files, images, dispatcher, PDF export) with Avalonia implementations in `MakaMek.Services.Avalonia`.
- **MakaMek.Assets** — 2D asset management (unit/terrain images).
- **MakaMek.Localization** — Localized strings.
- **MakaMek.SourceGenerators** — Roslyn generators that build type registries at compile time (command types, component providers, movement-cost / roll-modifier / PSR-context resolvers). If you add a new command/component/modifier type, the registry is generated — don't hand-maintain a switch.

### Core game model (the "big picture")

Client-server architecture even for local play (RX-based transport locally, SignalR for LAN):
- **`BaseGame`** is the abstract root. **`ServerGame`** owns authoritative state, drives phase transitions, validates and applies commands, and broadcasts updates. **`ClientGame`** submits commands and mirrors state. `GameManager` handles lifecycle/lobby/network/DI wiring.
- **Commands** (`IGameCommand`, split into Client/Server) are the *only* way state changes — they are serialized and sent over the transport (`Services/Transport`) via `CommandPublisher`. State changes propagate through observables + commands.
- **Phases** implement `IGamePhase`, coordinated by `PhaseManager`, in order: Start → Deployment → Initiative → Movement → WeaponsAttack → WeaponAttackResolution → Heat → End. Each transition calls `ResetPhaseState()` on units. `PhysicalAttackPhase` exists but is not yet wired into the flow.
- **Mechanics** (`Models/Game/Mechanics`) are calculator services (`IToHitCalculator`, `IPilotingSkillCalculator`, `IFallProcessor`, critical hits, damage transfer, heat effects, etc.), performed server-side and broadcast for client display.

Two key patterns documented in `docs/architecture/` worth reading before touching those areas:
- **Movement-Phase-Interrupt-Pattern** — chain-of-handlers + game-action for movement hazards (skid, bridge collapse, water, jump landing).
- **Weapon-Attack-Resolution-Pattern** — phase-as-orchestrator + resolver pipeline + optional pre-attack gates (`BuildAttackQueue()`).

### UI interaction model
`MakaMek.Presentation/UiStates` mirrors the game phases: each `IUiState` (DeploymentState, MovementState, WeaponsAttackState, EndState, IdleState) encapsulates that phase's input handling, available actions, and multi-step sub-workflows (e.g. `MovementStep`, `WeaponsAttackStep` enums). This is where phase-specific UX logic belongs.

## Documentation

`docs/INDEX.md` is the single entry point to all docs (architecture, analysis, project, rules, design, archive), each category with its own `INDEX.md`. Game-rule implementations are documented under `docs/rules/`. Load only the specific document you need rather than scanning — see the `navigate-docs` skill. Docs are synced to the GitHub Wiki.

## Assets & Data

Unit/terrain art in `data/` comes from the MegaMek Data Repository (CC BY-NC-SA 4.0), used as-is and distributed separately as downloadable content — do not modify or commit derivatives into the source tree. Mechs are imported from MegaMek's **MTF** format (Level 1 equipment).

Binary packages (`data/**/*.mmux`, `data/**/*.mmtx`) are tracked with Git LFS via the root `.gitattributes`. Install Git LFS and run `git lfs install` before cloning; if `data/` files are still LFS pointer files, run `git lfs pull`.

## Skills

Repo-local skills in `skills/` (installed to `.agents/skills` via `mise run install-skills`): `sanet-mvvm` (MVVM framework patterns — consult even for small ViewModel/navigation changes), `style-avalonia-app`, `avalonia-screenshot-evidence` (required for any Avalonia UI task — render AppTests screenshots and publish them on the PR), `coverage-check`, `generate-unit-tests`, `navigate-docs` (efficient documentation discovery — read before searching docs).

OpenCode-native skills live under `.opencode/skills/` and are discovered without an install step. The vendored `code-review` skill is the checklist used by the `PR Review` workflow; keep it in sync with its upstream source deliberately, in its own change.

## MCP Tools

Prefer Serena (`serena_initial_instructions`) and Rider tools when available.

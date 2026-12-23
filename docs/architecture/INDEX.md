# Architecture Documentation Index

Architectural designs for core game modules, network protocol, AI bot subsystems, and game lifecycle management.

## Core Modules

| Document | Summary |
|----------|---------|
| [Game.md](Game.md) | Core game loop, state machine, and GameManager responsibilities |
| [Map.md](Map.md) | Hex-grid map representation, pathfinding/LOS collaborators, coordinate systems, and terrain integration |
| [Units.md](Units.md) | Unit model, component structure, equipment, and damage tracking |
| [Components.md](Components.md) | Unit part/component system, slot management, and critical hit allocation |
| [UiStates.md](UiStates.md) | UI state machine, phase-driven screen transitions, and input handling |
| [Movement-Phase-Interrupt-Pattern.md](Movement-Phase-Interrupt-Pattern.md) | Chain-of-handlers + game-action pattern for movement hazards (bridge collapse, skid, water, jump landing) |
| [Physical-Attack-Level-And-Water-Rules.md](Physical-Attack-Level-And-Water-Rules.md) | Shared endpoint facts and attack-specific level/water rules for Punch, Kick, Push, Charge and DFA (decision for #1685) |
| [Weapon-Attack-Resolution-Pattern.md](Weapon-Attack-Resolution-Pattern.md) | Three-layer pattern: phase-as-orchestrator, mandatory resolver pipeline, optional pre-attack gates — flattens recursive iteration with BuildAttackQueue() |

## Systems

| Document | Summary |
|----------|---------|
| [Content-Download.md](Content-Download.md) | Content download pipeline, asset management, R2 release workflow (data assets to Cloudflare R2), and update distribution |
| [asset-pipeline.md](asset-pipeline.md) | Two-stage asset pipeline: any 3D source → canonical glTF model (+clip vocabulary) → sprites/spritesheets; C# CLI + MCP, headless |
| [blender-render-driver.md](blender-render-driver.md) | Stage-2 renderer contract: headless Blender invocation, scene/preset mapping, determinism rules, engine policy, MCP split |
| [Game-(Protocol)-High-Level-Architecture.md](Game-(Protocol)-High-Level-Architecture.md) | High-level network protocol design for client-server game communication |
| [MMTX-Terrain-Format.md](MMTX-Terrain-Format.md) | MMTX binary/text terrain file format specification and parser design |
| [Terrain-Generator.md](Terrain-Generator.md) | Reusable style/config-driven terrain generator: snow biome package, determinism, validation, previews and adding a new biome |
| [hub-deployment.md](hub-deployment.md) | Hub deployment (OCI Always Free + Pulumi), container configuration reference, TLS, and secret-safety guidance |

## Bot Architecture

| Document | Summary |
|----------|---------|
| [llm-bot-system-design.md](llm-bot-system-design.md) | Full system design for the LLM-powered AI bot player |
| [llm-deployment-agent-design.md](llm-deployment-agent-design.md) | Design of the LLM deployment agent responsible for unit placement decisions |
| [bot-player-system-implementation-roadmap.md](bot-player-system-implementation-roadmap.md) | Phased implementation roadmap for delivering the bot player system |
| [bot-decision-engines-design-megamek-analysis.md](bot-decision-engines-design-megamek-analysis.md) | Analysis of MegaMek's bot decision engine architectures as design reference |

## Lifecycle

| Document | Summary |
|----------|---------|
| [game-shutdown-lifecycle.md](game-shutdown-lifecycle.md) | Designed shutdown sequence for graceful game session teardown |
| [game-shutdown-edge-cases.md](game-shutdown-edge-cases.md) | Edge cases and failure modes in the game shutdown process |
| [android-background-online-sessions.md](android-background-online-sessions.md) | Android host/guest online session lifetime while the app is backgrounded (foreground service, chosen behavior) |

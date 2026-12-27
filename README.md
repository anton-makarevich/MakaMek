# MakaMek

A cross-platform implementation of turn-based tabletop tactics BattleTech, built with .NET 11 and AvaloniaUI.

## Overview

MakaMek is an open-source tactical combat game featuring giant walking war machines. The game is inspired by another computer implementation of BattleTech called [MegaMek](https://megamek.org/) but focusing on simplicity and accessibility for all players. We aim to keep gameplay simple and prioritize a mobile-first and web-first user experience.

<img src="docs/screenshots/preview-Walk.gif" alt="MakaMek">

## Implementation Phases
<details>
  <summary>Phase 0. Game foundation ✅</summary>
Complete as of v0.46.5. Allows completing games locally and over the LAN.
- [MVP Product Requirements Document (PRD)](docs/MakaMek-MVP-PRD.md) - Detailed requirements and specifications for the Minimum Viable Product
- [MVP Gap Analysis](docs/MakaMek-MVP-Gap-Analysis(0.42.27).md) - Current implementation status against MVP requirements (as of v0.42.27)

#### Implemented
- [Client-Server app architecture](https://github.com/anton-makarevich/MakaMek/wiki/Game-(Protocol)-High-Level-Architecture) with RX communication for local play
- LAN multiplayer with SignalR (only Desktop app can host the game, mobile clients could connect, WEB can neither host nor connect)
- Single-player combat with up to 4 players on a single device
- Complete Turn flow implementation with all major phases including initiative, movement, attack declaration and resolution, heat and end phase
- Critical hits, aimed shots, destruction of units, locations and components
- Optional rule where flamers apply both damage and heat to the targets  
- Basic pilots implementation, unconsciousness, piloting skill rolls and falling
- Heat effects, shutdown, ammo explosion, restart, pilot damage and to hit modifiers
- Hex map generator (and previewer) with the simplest terrain types (clear, light and heavy wood) ([MegaMek](https://megamek.org/)'s assets) without levels 
- Cross-platform support (Windows, Linux, macOS, Web, Android, iOS)
- Prototype UI built with AvaloniaUI
- Importing mechs defined in MegaMek's MTF format (Level 1 equipment only), 199 mech variants are supported at the moment
</details>

<details>
  <summary>Phase 1. Bot framework ✅</summary>
Complete as of v0.50.7. Combat against AI opponents
- [Bot Player System - Product Requirements Document (PRD)](docs/architecture/bot-player-system-prd.md) - Detailed requirements and specifications for the Bot Player System
- [Bot Player System - Implementation Roadmap](docs/architecture/bot-player-system-implementation-roadmap.md) - High-level plan for implementing the bot player system

#### Implemented
- Bot player framework with a decision engine for each game phase
- Basic movement and weapon targeting decisions
- Tactical evaluation of available positions, including torso turns, for movement and weapon decisions
- Basic end phase decisions (shutdown/restart decisions, etc.)
- Considering heat and ammo rounds for weapon selection

#### Experimental
An [LLM-powered bot system](docs/architecture/llm-bot-system-design.md), with dedicated decision engines, multiple agents and tools.

</details>

<details>
  <summary>Phase 2. Support of map Levels and extended terrain types ✅</summary>

#### Implemented
- Support of map Levels and detailed LOS highlighting
- Support for rough terrain
- [Map Editor](https://github.com/anton-makarevich/MakaMek.MapEditor) (separate project)
- Support of water (lakes, rivers and water effects) with bespoke textures (thanks to [@JoMarker](https://github.com/JoMarker))
- Support of roads and bridges (including bridge collision and skidding)
</details>

<details>
  <summary>Phase 3. Internet multiplayer ✅</summary>
- [Network Multiplayer PRD](docs/project/network-prd.md) - Relay-hub architecture for internet play

#### Implemented
- Online Hub (separate project): a thin, WebSockets-only SignalR game relay.
- Shareable room codes and room lifecycle management.
- Every supported client, including WASM, can host an online game.
- Host loss handled gracefully by returning peers to a safe menu state.
- Public deployment of the hub at https://demohub.makamek.nl/ (West EU).
- Ability to configure custom hub URL in settings.
</details>

<details>
  <summary>Phase 4. Physical attacks ✅</summary>
- [Physical Attacks PRD](docs/project/physical-attacks-prd.md) - Requirements and milestones for 'Mech melee combat
- [Physical Attacks Rules](docs/rules/physical-attacks.md) - BattleTech rules summary used by the implementation

#### Implemented (thanks [@Caleb68864](https://github.com/Caleb68864) for contributing)
- Punch, kick, push, charge and Death From Above (DFA) attacks
- Physical attack declaration phase with eligibility checks (arcs, elevation, water, actuator and weapon-firing restrictions)
- Piloting-based to-hit rolls, dedicated punch/kick hit location tables and tonnage-derived damage
- Charge and DFA declared during the movement phase, resolved in the physical attack phase
- Push, charge and DFA displacement, including domino effects and fall handling
- Piloting skill rolls and falling for attackers and targets
- Physical attack UI state with to-hit preview, target highlighting and limb selection

#### Deferred
- Clubs (improvised objects, including pickup and carry mechanics)
- Melee weapons (hatchet/sword)
</details>

### Future (possible) phases
- Support of paved areas and buildings
- Support of clubs and melee weapons (hatchet/sword)
- Support of advanced tech rules (Clan, LosTech equipment and more)
- Support for vehicles, battle armor and infantry
- Tools for creating and managing custom units and maps, compatible with common community data formats
- MonoGame version with 3D graphics and possible VR/AR support

## Technology Stack

- .NET 11
- AvaloniaUI for cross-platform UI
- xUnit for testing

## Project Structure

```
MakaMek/
├── src/
│   ├── MakaMek.Core/           # Core game engine and logic
│   ├── MakaMek.Map/            # Map generation and management
│   ├── MakaMek.Presentation/   # Presentation layer (ViewModels and UI states)
│   ├── MakaMek.Avalonia/       # UI implementation with AvaloniaUI
│   ├── MakaMek.Assets/         # 2D Assets management
│   ├── MakaMek.Bots/           # Bot framework
│   ├── MakaMek.Services/       # Platform-abstraction interfaces
│   ├── MakaMek.Localization/   # Localized strings
│   └── MakaMek.Tools/          # Tools and utilities
├── tests/                      # Unit tests
├── data/                       # Data files (e.g., unit definitions)
└── docs/                       # Documentation (also synced to GitHub Wiki)
```

### Project Status

| Component                  | Build Status                                                                                                                                                                                                     | Package/Download                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                       |
|----------------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| **Test Coverage (non-ui)** | [![codecov](https://codecov.io/github/anton-makarevich/MakaMek/graph/badge.svg?token=SAQTXWFA21)](https://codecov.io/github/anton-makarevich/MakaMek)                                                            |                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        |
| **MakaMek.Core**           | [![build](https://github.com/anton-makarevich/MakaMek/actions/workflows/core.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/core.yml)                                             | [![NuGet Version](https://img.shields.io/nuget/vpre/Sanet.MakaMek.Core?logo=nuget)](https://www.nuget.org/packages/Sanet.MakaMek.Core)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| **MakaMek.Map**            | [![build](https://github.com/anton-makarevich/MakaMek/actions/workflows/map.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/map.yml)                                               | [![NuGet Version](https://img.shields.io/nuget/vpre/Sanet.MakaMek.Map?logo=nuget)](https://www.nuget.org/packages/Sanet.MakaMek.Map)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| **MakaMek.Presentation**   | [![build](https://github.com/anton-makarevich/MakaMek/actions/workflows/presentation.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/presentation.yml)                             | [![NuGet Version](https://img.shields.io/nuget/vpre/Sanet.MakaMek.Presentation?logo=nuget)](https://www.nuget.org/packages/Sanet.MakaMek.Presentation)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| **MakaMek.Avalonia**       | [![build](https://github.com/anton-makarevich/MakaMek/actions/workflows/avalonia.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/avalonia.yml)                                     | [![NuGet Version](https://img.shields.io/nuget/vpre/Sanet.MakaMek.Avalonia?logo=nuget)](https://www.nuget.org/packages/Sanet.MakaMek.Avalonia)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                         |
| **MakaMek.Bots**           | [![build](https://github.com/anton-makarevich/MakaMek/actions/workflows/bots.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/bots.yml)                                             | [![NuGet Version](https://img.shields.io/nuget/vpre/Sanet.MakaMek.Bots?logo=nuget)](https://www.nuget.org/packages/Sanet.MakaMek.Bots)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| **Web Version (WASM)**     | [![Deploy WASM to GitHub Pages](https://github.com/anton-makarevich/MakaMek/actions/workflows/deploy-wasm.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/deploy-wasm.yml)         | [![Play in Browser](https://img.shields.io/badge/Play-in%20Browser-blue?logo=github)](https://anton-makarevich.github.io/MakaMek/)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| **Android Version**        | [![Build Android APK](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-android.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-android.yml)               | [![Download Android APK](https://img.shields.io/badge/Download-Android%20APK-green?logo=android)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-android.yml)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| **macOS Version**          | [![Build and Package macOS App](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-mac.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-mac.yml)             | [![Download Mac Package](https://img.shields.io/badge/Download-macOS%20Installer-orange?logo=apple)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-mac.yml)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                      |
| **Windows Version**        | [![Build Windows App](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-windows.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-windows.yml)               | [![Download Windows Installer](https://img.shields.io/badge/Download-Windows%20Installer-orange?logo=data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAADIAAAAyCAYAAAAeP4ixAAAACXBIWXMAAAsTAAALEwEAmpwYAAABE0lEQVR4nO3aMUrEYBDF8R/Y2W1hoa29CF7BwgvoEWw9gI2lF9ADWNraiTarWwhewcJKOytL/UTIQhrjsolk17w/pBnCzDd88xjICyGEZWUV2zjAMS7wgDeMLSAb2MUhTnGFJ3ygNDy9MMIO9nGCSzzi/ZfDlj4a+R6FLazXYufVKMx72PJXjaxgE3s4qg56g2d8VgVea+9PY701Mmo5ClNKn41cd1ik10ZKGpEbKRmtBqIR0YhopIloRDQiGmnivqVOxh3mKjPUCEvDpOW133WYq8xQ40eyR2SPyB5pIhoRjYhGmohGRCOikUF8xP43tkJbo+dlkYyeNi7sWi12tqjW2yDM0EHY013/MHA7V8YQBswXmfZIX4+AWlMAAAAASUVORK5CYII=)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-windows.yml) |
| **Linux Version**          | [![Build Linux App](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-linux.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-linux.yml)                     | [![Download Linux AppImage](https://img.shields.io/badge/Download-Linux%20AppImage-orange?logo=linux)](https://github.com/anton-makarevich/MakaMek/actions/workflows/build-linux.yml)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| **BotAgent Docker**        | [![BotAgent Docker](https://github.com/anton-makarevich/MakaMek/actions/workflows/botagent-docker.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/botagent-docker.yml)             | [![Docker Image](https://img.shields.io/badge/Docker-Container-blue?logo=docker)](https://github.com/anton-makarevich/MakaMek/pkgs/container/botagent)                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| **BotContainer Docker**    | [![BotContainer Docker](https://github.com/anton-makarevich/MakaMek/actions/workflows/botcontainer-docker.yml/badge.svg)](https://github.com/anton-makarevich/MakaMek/actions/workflows/botcontainer-docker.yml) | [![Docker Image](https://img.shields.io/badge/Docker-Container-blue?logo=docker)](https://github.com/anton-makarevich/MakaMek/pkgs/container/botcontainer) |

> **Note:** iOS build requires a complex distribution process (App Store is not possible because of the licensing). While the platform is supported by the codebase, ipa is not available (yet?).
> Users can build and deploy to iOS devices from the source code.

## Development Setup
### Prerequisites

- .NET 11 SDK
- Git LFS installed and initialized (`git lfs install`) **before cloning** — the binary packages under `data/` are tracked with Git LFS. If you already cloned without it, run `git lfs pull` in the repository.
- Your favorite IDE (Visual Studio, Rider or VS Code) and/or your agent (Claude Code, OpenCode etc) of choice

### Building

1. Clone the repository (with Git LFS installed, the packages under `data/` are checked out automatically)
2. Open `MakaMek.slnx` in your IDE
3. Build the solution

## License

The source code for this project is licensed under the GNU General Public License v3.0 - see the [LICENSE](LICENSE) file for details.

### Art and Assets

Some art and assets used in this project—specifically unit and terrain images—are taken from the ([MegaMek Data Repository](https://github.com/MegaMek/mm-data/)). These materials are used as-is without any modifications and are distributed under the Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International License ([https://creativecommons.org/licenses/by-nc-sa/4.0/](https://creativecommons.org/licenses/by-nc-sa/4.0/)).
Other assets are self-rendered based on the visual style of designs by [Piranha Games](https://piranhagames.com/).
The assets are located in the `data` folder and are supposed to be distributed separately as downloadable content.

If you have any concerns regarding the usage of these assets, please reach out to me at: anton.makarevich@gmail.com

Or message me here [![Discord](https://img.shields.io/badge/Discord-Join%20us-5865F2?logo=discord&logoColor=white)](https://discord.gg/tsJFnpjhd4)

## Acknowledgments

- Inspired by [MegaMek](https://megamek.org/)
- Thanks to the BattleTech community for their continued passion.

## Name Origin

The name MakaMek contains references to MegaMek, but also to my surname and the very first 'Mech ever created—the Mackie.

## Disclaimer

This is a fan-made project and is not affiliated with or endorsed by any commercial mech combat game properties. All trademarks belong to their respective owners.
This project is primarily a learning experience and a labor of love—developed for the enjoyment of the development process itself.

This game follows Microsoft's [Game Content Usage Rules](https://www.xbox.com/en-US/developers/rules), which allow it to exist as a non-commercial fan project.

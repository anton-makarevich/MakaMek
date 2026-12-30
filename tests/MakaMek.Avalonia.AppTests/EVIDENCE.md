# Harness evidence log

This project is a large, dull chunk of test infrastructure. The case for carrying it has to be made
with evidence, not assertion, so every use of it gets a row below, including the uses that found
nothing, because a harness that only ever agrees with the existing tests is not worth its weight.

**Keep this file updated in the same commit as the test that produced the entry.** A log written
later is a log nobody trusts.

## What this harness does that the existing Avalonia tests cannot

`tests/MakaMek.Avalonia.Tests` constructs views directly: `new BattleMapView()`, `new
TurnNotificationBanner()`. Nothing there boots `App`, builds the real service graph, or navigates.
So no test in that project can see a defect that only appears once the application is assembled.

It has to be a separate project: `AvaloniaTestApplication` is assembly-wide, the existing project
claims it for a stub `TestApp`, and only one headless platform may exist per assembly.

## Columns

| Date | Feature under test | What the existing tests said | What the harness showed | Would a human have caught it first? |
|---|---|---|---|---|
| 2026-09-29 | *(motivating case, not a harness catch)* initiative winner banner, PR #1534 | 10 tests green; mutation showed **1 of 14** could detect the defect | n/a. The harness did not exist yet. The maintainer found it by playing the game: *"I don't see Initiative results banners, the movement phase one comes right after the initiative phase announcement, nothing in between"* | Yes, and he did. That is the cost this harness is meant to remove |
| 2026-09-29 | harness itself, boot and render | n/a | Real `App` boots headlessly, builds its `ServiceProvider`, and `MainWindow` renders a frame with varying pixels. No blockers in `RegisterDesktopServices` | n/a |
| 2026-09-29 | banner binding chain, `BattleMapView` to `TurnNotificationBanner` | control tests build the banner standalone; view model tests never render. Nothing covered the join | Binding resolves and the queue reaches the control inside the real view, with a view model from the real service graph | No. This is a gap neither side's tests reach |
| 2026-09-29 | *(negative result, recorded deliberately)* can the harness catch a broken binding path? | n/a | **No, and it does not need to.** Typing `TurnNotificationsTypo` into `BattleMapView.axaml` fails the **build**: this project sets `AvaloniaUseCompiledBindingsByDefault` and the view declares `x:DataType`, so a bad path is a compile error, not a silent runtime failure | The compiler catches it first |
| 2026-09-29 | bundled units load with no network, via `LocalFolderResourceStreamProvider` over the repo's `data/` folder | nothing covered this; the app's configured source is remote | 199 `.mmux` units load in-process, so a harness game needs no network | n/a |
| 2026-09-29 | **the harness's own async helper** | the test was green | **The helper was vacuous.** An impossible assertion inside `Run(Func<Task>)` passed. Fixed by wrapping the body to return a value, which forces the `Func<Task<T>>` overload. Mutation now fails as it should | No. Only a mutation check found it |
| 2026-09-29 | **initiative winner banner, PR #1534, in a real two bot game** | 14 unit tests green after the ordering fix; the maintainer still saw no banner | **Second defect, and the one he reported.** The winner is never announced at all. `BattleMapViewModel` subscribes with `Game.Commands.ObserveOn(_dispatcherService.Scheduler)`, so `ProcessCommand` runs after the command arrives. The server's auto roll publishes the whole initiative burst synchronously, so by the time the deferred `DiceRolledCommand` handler runs, `TurnPhase` is already `Movement` and the `when TurnPhase == Initiative` guard is false | **No.** He found the symptom by playing; the cause was only visible with a real game running |
| 2026-12-19 | **map config biome override preview colors, PR #2019** | 121 Presentation tests green with mocked manifests without palette data and fake preview objects; nothing loaded the shipped `data/hexes/biomes/snow.mmtx` or inspected Skia output | **The shipped snow package had no `previewColors` manifest field**, so selecting snow in the override dropdown kept rendering the fallback palette and looked identical to grasslands. The harness test drives the real controls and real local terrain pack, checks rendered pixels for the snow palette on the selected map and generated map, and verifies parameter regenerations keep the override; screenshots are written to `artifacts/app-tests/map-config-preview/` | Yes — the maintainer reported it: *"I don't see any changes when I select a snow biome in the override dropbox."* |
| 2026-12-20 | **map preview hex rendering, #2032** | Existing AppTests checked road connectivity through pixel equality but only against circle-rendered pixels; Presentation tests use fake preview objects, so nothing rendered the assembled MapConfig screen with the production hex renderer | The assembled-app test drives the real `MapConfigFragment` with the bundled terrain pack, asserts the selected preview bitmap is 300 px wide with multiple drawn colors over the background, and saves the window frame plus native preview PNG under `artifacts/app-tests/map-preview-hexes/`; the focused renderer tests verify six-sided cells, stagger, bounds, elevation outlines, rubble containment and road lines against real Skia output | Yes — hex-vs-circle shape and clipped outer cells are only visible when rendered |
| 2026-12-20 | **highlight store rendering, #2067** | Presentation tests asserted per-coordinate highlight state through the map hex model; Avalonia tests checked boundary outline pen resources and layer order, but none rendered highlights supplied by the new Presentation-owned store or proved store changes repaint the board | The assembled `BattleMapView` test adds movement, attack, LOS-blocking and overlapping highlights to the bound `HexHighlightStore`, saves the rendered window frame, clears the store and verifies rendered map pixels change, saving both frames under `artifacts/app-tests/highlight-store/`; focused renderer tests prove store changes invalidate cached highlight lists and RenderOrder, not insertion order, drives draw order | Yes — a missing Highlights binding or broken store subscription leaves gameplay highlights invisible while unit-level assertions stay green |
| 2026-12-20 | **random force fill, #2063** | Presentation tests prove the selector policy, remaining-budget gating and pilot/id preservation with substituted catalogues and BV calculators; no test rendered the shared `PlayersFragment` or proved the new button is bound to the real player command in host and join layouts | The assembled-app test loads the local unit pack, adds a player through the real `AddPlayerCommand`, verifies the add-unit card keeps its 120 px card / 84 px button without a BV limit, then enables the limit and proves the add card collapses and shares the 150 px action grid with the random-fill card in one column (equal card and button heights, same FontAwesome font and font size on both icons); it finds the rendered random-fill button by its bound command, executes that command directly, and asserts the force grows without exceeding the budget; three rendered frames are saved under `artifacts/app-tests/random-force-fill/` (add-only, random-fill-available, random-fill-applied) | Yes — a missing `IsVisible`/`Command` binding, wrong stacking, or a button hidden by the narrow/wide layout would leave the feature unreachable or awkward while view-model tests stay green |
| 2026-12-21 | **BV limit layout, #2081** | Presentation tests cover BV clamping, stepping, budget summaries and edit locks; no test measured the rendered host configuration row at mobile widths | The assembled `PlayersFragment` test enables the limit through the real checkbox, moves the real slider through 2500, 100 (min) and 10000 (max), verifies the two-way view-model, session and displayed-value updates plus persistence across 320/360/900 px resizes, asserts the checkbox stacks above a 260 px-capped row whose slider caps at 200 px and that every control stays inside the viewport with no horizontal scrolling, and checks the disabled (row hidden) and joined-player-locked (controls disabled, values rejected) states; seven rendered frames are saved under `artifacts/app-tests/bv-limit-layout/` | Yes — the maintainer reported the mobile overflow: *"BV progress bar is out of view on mobile"* |
| 2026-12-21 | **unified directional indicators, #2085** | Avalonia tests checked indicator local geometry, dash styles, disposal and reduced motion in isolation, and Presentation tests checked adding/removing weapon indicator models; no AppTest rendered movement and weapon indicators together on the assembled `BattleMapView` or proved declaration changes reuse the remaining control instances | The assembled `BattleMapView` test plays a real local Atlas attack, asserts every weapon and movement indicator is inert with finite explicit bounds placed inside the map canvas, and proves hiding the movement path and ending the phase visibly change the rendered board while clearing weapon controls; three rendered frames are saved under `artifacts/app-tests/directional-indicators/`. A second test adds a fourth declaration and resolves one original weapon, proving the unchanged controls are reused instead of rebuilt | Yes — wrong placement or clipped bounds would only be visible once the controls are laid out and composited inside the real map |
| 2026-12-22 | **active-only movement indicator dots, #2092** | Avalonia tests proved a `PathSegmentControl` can start static, toggle its retained dots, and reduced motion rests; Presentation tests proved the selection/phase/pending eligibility decision; none rendered an actionable preview alongside committed overlays on the assembled board or proved committed overlays stay stationary while the preview moves | The assembled `BattleMapView` movement test drives a real local movement turn with a selected preview path and two committed overlays, advances a manual Presto frame source to prove the preview visibly moves and its dots travel while the committed overlays' dots stay hidden at zero offset, clears selection to prove the preview is removed without rebuilding the committed controls, and saves frames under `artifacts/app-tests/directional-indicators/` (04–06) | Yes — stationary-vs-moving dots and retained overlay identity are only observable once the real controls are laid out and composited together |
| 2026-12-23 | **squad bar tile layout and redundant unit status removal, #1840** | SquadBarTests asserted the tile binds pilot name, injuries, tonnage, heat, movement, jump, armor and structure; no test rendered the slimmed tile, unit-name header, MP-under-pilot placement, bottom-reaching unit icon or out-of-action cross | The assembled `BattleMapView` test asserts the tile shows the unit name across the header above the pilot, keeps pilot/injuries and MP/jump with MP under the pilot, proves tonnage/heat/armor/structure are gone by content and control type, checks the 64 px unit icon reaches the tile's bottom edge, verifies the out-of-action cross is centered on and scaled with the 64 px icon, and saves both rendered frames under `artifacts/app-tests/squad-bar/01-squad-bar-tile-layout.png` and `02-squad-bar-out-of-action-cross.png` | Yes — header spanning, label placement, icon extent and cross centering are layout results only visible once the assembled map is rendered |
| 2026-12-23 | **shutdown unit no longer crossed out as destroyed in the squad bar, #2095** | SquadBarTests deliberately asserted a shutdown tile shows `NotOperationalMark`, treating shutdown as out of action; nothing distinguished shutdown from destruction in the rendered tile | The assembled `BattleMapView` test shuts a unit down, asserts its tile stays disabled and greyed without the red cross, proves a destroyed unit still gets the centered/scaled cross, and saves both rendered frames under `artifacts/app-tests/squad-bar/02-squad-bar-shutdown-greyed.png` and `03-squad-bar-destroyed-cross.png` | Yes — the maintainer saw the shutdown Stalker shown as destroyed in the squad bar: *"the stalker went shutdown because of the heat (so immobile tag is correct on the map), but it shown as destroyed (red cross) in the squad bar at the bottom"* |
| 2026-12-23 | **biome override footer pinned below the scrolling map list, #2098** | Presentation tests covered override visibility and selection, and AppTests rendered override preview colors, but no layout test hosted `MapConfigFragment` with the extracted `BiomeOverrideControl` inside the real new-game screens with an overflowing map list | The assembled `StartNewGameViewWide` and `StartNewGameViewNarrow` tests add sixteen map cards, assert the map list and generated-map controls each overflow into their own scroll viewers, prove both scroll offsets move, and verify the override checkbox and biome selector stay inside the viewport at the same Y positions; a third test loads only the default biome and proves the whole override control collapses to zero height, with seven rendered frames saved under `artifacts/app-tests/map-config-biome-override-pinned/` | Yes — the maintainer reported it: *"it takes a lot to scroll if the list is long to change the biome it should be visible underneath the list all the time, users should not scroll to make this change"* |
| 2026-12-24 | **walk/run preview before a movement type is chosen, #1937** | Presentation tests pin which hexes belong to walk or run and that the first hex locks the type; renderer tests pin one pen per movement type, but none of them draws the regions | The assembled `BattleMapView` test selects a real Shadow Hawk through its hex, counts walk, run and jump stroke pixels, and proves both regions appear at once, the run region disappears after picking a walk hex, and jump uses its own color; three frames saved under `artifacts/app-tests/movement-type-preview/`. No defect found | n/a, new feature |
| 2026-12-24 | **map source filter on the Select Map tab, #2093** | Presentation tests cover source options, filtering, selection fallback, biome override reset/preserve, load-map visibility and preview disposal with a mocked preview renderer; no test rendered the real filtered card list or drove the source ComboBox in the assembled screen | The assembled `MapConfigFragment` test loads the bundled maps, proves every map card has the same fixed 180×280 bounds with a truncated name and no redundant Source label prefix, selects Map Set 3 and Map Set 2 through the real source ComboBox, asserts the rendered map cards and their identities plus the rendered load placeholder after each filter change and that All sources restores the full rendered catalogue, verifies selection fallback, and saves three frames under `artifacts/app-tests/map-source-filter/` | Yes — a missing filter binding or card/source caption mismatch would leave the new control unusable while view-model tests stay green |
| 2026-12-24 | **map source selector on narrow viewports, PR #2115** | Presentation tests never rendered the selector, and the assembled filter test used a 1180 px window; nothing checked the long source label at phone widths | The assembled `MapConfigFragment` test selects `BattlePack: Fourth Succession War` and shows the selector extended to x=345 in a 320 px viewport; after moving the label and selector into a star-sized grid column and trimming the option label, the test proves the selector stays within 320 and 400 px viewports with an ellipsis-trimmed selected label and saves `04-source-selector-320.png` and `04-source-selector-400.png` under `artifacts/app-tests/map-source-filter/` | Yes — the overflowing dropdown button was visible in the rendered frame |
| 2026-12-24 | **Desert and Moon biomes with terrain-aware override picker, #2116** | Assets/Presentation tests covered type-level terrain compatibility with substituted manifests and fake previews, and nothing rendered the shipped desert/moon packages, board art, or the filtered override picker in the assembled map-config screen | The assembled map-config test loads the real local terrain pack, selects the `hills` (Desert) and `moonscape-1` (Moon) maps, verifies distinct preview palettes and distinct real `HexRenderControl` board pixels (desert sand vs moon regolith base colors), saves window/preview/board PNGs under `artifacts/app-tests/desert-moon-biomes/`, and proves the wooded `4sw-woodland` and wet `battletech` maps hide both Desert and Moon from `BiomeOptions`; the shipped packages load through `TerrainAssetService` with declared clear/rough capabilities. The source-filter screenshot test also asserts the map tile now shows the biome value without the redundant `Biome` label | Yes for missing art or an unfiltered picker; the palettes, board art and trimmed tile layout are only visible once the real packages render |
| 2026-12-24 | **squad bar tile rearranged with pilot name header and segmented health bar, #2117** | SquadBarTests asserted the unit name header, pilot name and ProgressBar injury binding; nothing verified the swapped hierarchy, thin segmented health bar or per-health-point segment rendering | The assembled `BattleMapView` test asserts the pilot name spans the top line above a thin health bar directly underneath, the unit name and MP share the right column and the 64 px icon reaches the bottom edge; a second test injures a pilot and checks rendered pixels prove one gap-separated segment per health point with remaining health filled green on the left and hit segments right-aligned as empty outlined blocks whose interiors match the sampled tile background, also verifying the tile's accessible pilot/model name and the health bar's read-only range automation values, and a third test proves a tile realized for a pilot who was already injured keeps all injuries instead of clamping at one, saving `artifacts/app-tests/squad-bar/01-squad-bar-tile-layout.png`, `04-squad-bar-segmented-injuries.png` and the native-resolution bar close-up `05-squad-bar-injured-closeup.png` | Yes — line order, bar placement and rendered segment fills are only visible once the assembled map is rendered |
| 2026-12-29 | **damage rendering on previews and prone rear renders, #2131** | Presentation tests cover live per-location damage resolution from `IUnit` and the end-game unit exposure; AppTests cover mask pixel composition, but nothing rendered a real bundled package's damaged preview in the squad bar, end-game cards or a prone unit on the assembled map | The assembled `BattleMapView` tests damage a real bundled unit, refresh the squad bar through the existing state path, wait for the squad tile's overlay to compose and save the bar frame; set a deployed unit prone with rear torso damage and a destroyed arm, assert the prone control's damage overlay and composed image, and save the map and unit close-up; the assembled `EndGameView` test verifies a damaged end-game card shows the overlay while a pristine card stays unchanged. Screenshots are saved under `artifacts/app-tests/unit-damage-preview/SquadBar/` and `EndGame/` | Yes — the darkening, erased limb silhouette and tint alignment on the shipped preview and prone art are only visible once the real renderer composites them |
| 2026-12-29 | **own-command rejection feedback after queued replay** | Presentation tests prove a rejection label survives replay in the ViewModel, but no test rendered that label in the assembled BattleMapView | The AppTests harness sends a real ClientGame an ErrorCommand for its own pending join, proves the rejection text is visible in the real BattleMapView, and saves `artifacts/app-tests/command-rejection-feedback/01-own-rejection-visible.png` | Yes — the label was retained in the ViewModel but had no view binding, so the player could not see it |

## Rules for entries

- Record what the **existing** tests said first. The argument for this project is the gap between
  that and reality, so an entry without it proves nothing.
- If the harness found nothing, say so. Those rows are the honest denominator.
- Quote the maintainer verbatim where a defect was reported by him. That is the strongest evidence
  that the gap is real and not self-assessed.
- Note where a defect was reachable only by rendering or navigating. Those are the rows that justify
  a headless *application* harness rather than more view tests.

## The dispatch trap, stated precisely

`HeadlessUnitTestSession.Dispatch` will silently swallow every assertion failure in async work unless
the body returns a value.

- `Dispatch(async () => { ... })` is swallowed. Binds to the `Action` overload, becomes `async void`.
- `Dispatch(typedFuncTaskVariable)` is **also swallowed.** Typing the delegate does not save you; this
  was verified by mutation on this project's own helper, which reported green against an impossible
  assertion.
- `Dispatch(async () => { await body(); return true; })` propagates. Returning a value is what
  selects the `Func<Task<T>>` overload.

Earlier vault guidance said the API "has no `Func<Task>` overload". That is the wrong diagnosis: the
overload resolution is the problem, and the cure is returning a value. Any new async headless test
must be mutation-checked once before it is trusted.

## Why the unit tests could not have found that

The view model tests call `game.HandleCommand(...)` synchronously and read `Game.TurnPhase` on the
next line, so the guard always holds. The scheduler hop exists only once `BattleMapViewModel` is
subscribed the way the application subscribes it. **Any `when` clause that reads live game state
inside a command handler has this hazard**, because the handler is deferred and the state is not.
That is a class of defect, not a one off, and it is reachable only by running the assembled app.

The test lives on a combined branch rather than here: this project is cut from `main`, and
`TurnNotificationKind.Initiative` only exists on the feature branch. That is the intended shape.
The harness is infrastructure to be merged into a feature branch when verifying that feature.

## Test isolation: why view models are built with a per test dispatcher

Symptom: a test that ran a real game passed alone and failed when run with the others, and failed
*completely* - the view model received no commands at all, while the game itself published
everything correctly.

Cause: `AvaloniaDispatcherService.Scheduler` returns the static `AvaloniaScheduler.Instance`, which
binds to whichever dispatcher first uses it. Constructing a `BattleMapViewModel` binds it. The
headless session isolates the application per test, so the second test to construct one subscribes
through a scheduler bound to a dispatcher that no longer exists, and `ObserveOn` delivers nothing.
Proved with a probe: scheduling a trivial action on that scheduler and pumping never ran it.

Fix: build view models with `ActivatorUtilities.CreateInstance<BattleMapViewModel>(services,
dispatcher)` passing a `TestDispatcherService` whose scheduler is built from the dispatcher's own
synchronization context, captured per instance inside the dispatch. Two properties matter and both
are load bearing. Delivery stays genuinely **deferred**, because deferred delivery is what caused the
defect this harness found and an immediate scheduler would hide it. And it still runs on the **UI
thread**, so a view model bound to a real view can raise collection changes without tripping
Avalonia's thread affinity checks. An `EventLoopScheduler` gives the first property and loses the
second, which breaks the moment a test renders.

Stable across five consecutive runs, and the mutation still fails, so the test is both reliable and
still sensitive.

**Two wrong turns worth recording**, because both looked convincing:

1. Disabling xUnit parallelism. It is not a race between tests, it is a static bound once.
2. Pumping the dispatcher at `SystemIdle` priority. One run went green and I called it fixed. It was
   test ordering luck: raising the wait budget afterwards made things *worse*, which is what proved
   the condition never becomes true rather than arriving late. A fix that only sometimes works is
   indistinguishable from a fix, for exactly one run.

## What this harness is *not* for

Compiled bindings are on by default in `MakaMek.Avalonia` and the views declare `x:DataType`, so a
misspelled binding path is a build error. Do not justify this project on catching those; the compiler
is faster and more reliable at it. The gap it covers is narrower and harder to reach: whether an
announcement actually arrives on screen, in what order, and whether the assembled application
behaves once DI, navigation and rendering are all involved. Those are invisible to the compiler and
to view model tests alike.

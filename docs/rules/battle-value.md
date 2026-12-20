# Battle Value (BV 2.0 / TechManual BV 4.1)

MakaMek calculates Battle Value through `IBattleValueCalculator` using the
TechManual Battle Value rules, including the 2025 v4.1 pilot-skill multiplier
table.

## Design vs current-state value

`CalculateBattleValue` returns the official design value:

- pristine armor, internal structure, and components;
- full ammunition;
- maximum potential movement;
- Gunnery 4 / Piloting 5 (skill multiplier 1.00).

`CalculateCurrentBattleValue` returns a MakaMek scenario/campaign heuristic:

- current front and rear armor and current internal structure;
- available weapons, heat sinks, jump jets, gyro, and MASC (destroyed or
  unavailable components are excluded);
- ammunition Battle Value scaled by remaining shots, with empty/destroyed
  ammunition ignored;
- damage-reduced walking MP, ignoring heat-induced or other transient movement
  reductions;
- the assigned pilot's v4.1 skill multiplier (Gunnery 4 / Piloting 5 when no
  pilot is assigned).

Neither value is cached or persisted. Both are recalculated on demand.

## Per-player force budgets

The host may optionally configure an independent per-player Battle Value
budget for a lobby (100–10,000 in steps of 100; unlimited by default). The
budget is owned by the host and stored in the `ServerGame`'s
`GameServerConfig`; the server is the only side that enforces it.

- The limit follows the host-mode rule: it can only be changed while the lobby
  is local (multiplayer not enabled) and no player has joined or is joining.
  No remote client is connected while it changes, so it never changes under a
  join in flight.
- The host's selected configuration is recorded by the game manager and
  installed when each server game is created, so no join can be admitted under
  a default configuration.
- Budgets use **design BV** (`CalculateBattleValue`), not current-state or
  pilot-adjusted BV, and every player receives the full budget independently.
- The authoritative `ServerGame` validates the complete `JoinGameCommand` by
  creating every unit through `IMechFactory` and summing its design BV. A force
  above the limit is rejected with `ErrorCode.BattleValueLimitExceeded` before
  the player or any unit is added; equality is valid. Join validation and
  admission run under one lobby lock shared with configuration updates. A
  rejected join's idempotency key is released so a corrected force can be
  resubmitted.
- Joining clients receive the limit through `GameServerConfigUpdatedCommand`
  in the lobby-status snapshot. Until it arrives they treat the lobby as
  unlimited; the server still rejects an over-budget force with its reason.
- The client picker hides units whose design BV exceeds the current player's
  remaining budget (an exact fit is allowed) and caches the calculated value
  only on short-lived lobby row view models.
- A limit that arrives after units were staged keeps those units editable and
  removable, shows the over-budget state, and blocks joining until the force
  fits.
- With a limit enabled and a catalogue loaded, a player can fill the remaining
  budget with a single random-add action. The picker evaluates each design's BV
  once off the UI thread, ignores designs with nonpositive BV, and makes uniform
  random picks while the remaining budget can still afford the most expensive
  design. It then adds the highest-BV design that fits the residue, breaking ties
  by catalogue order; a design may be repeated, but every generated unit gets its
  own id and default pilot. Existing units and their pilots are preserved, and
  the force never exceeds the budget. The action is hidden for remote or joined
  players and in unlimited lobbies; its button is disabled while the catalogue
  is loading or empty, while a fill is running, or when no remaining BV is
  available. When the action cannot add any unit, the UI shows a warning and the
  force is unchanged.

## Calculation

Fractions are retained through the calculation. Final values and the speed
factor use half-up rounding (`MidpointRounding.AwayFromZero`).

### Defensive Battle Rating

1. Armor: `(front + rear armor) × 2.5`.
2. Structure: `internal structure × 1.5 × engine modifier`:
   Fusion/Compact/ICE `1.0`, Light `0.75`, XL Fusion `0.5`.
3. Gyro: `tonnage × 0.5` with a standard gyro; `0` without one.
4. Defensive equipment: `0` for the currently supported equipment.
5. Explosive ammo: subtract `15` per unprotected ammo critical slot. CASE and
   special ammunition penalties are not modelled yet; the location/engine branch
   is kept explicit for future CASE support.
6. Clamp the pre-defensive-factor subtotal to at least `1`.
7. Defensive factor: `1 + highest potential TMM / 10`, where running MP is
   `ceil(walking MP × 1.5)` (or `walking MP × 2` with MASC), jumping TMM includes
   the `+1` jumping modifier, and the highest TMM is used.

### Offensive Battle Rating

1. Weapon battle rating starts from each weapon's base BV and heat.
2. Rear-firing torso/leg/head weapons are halved, unless the rear group's
   unmodified BV exceeds the forward group's unmodified BV, in which case the
   forward group is halved. Arm weapons and ammunition are never affected.
3. Ammo BV is added per weapon model, capped at the total unmodified BV of the
   weapons of that model (excessive-ammo rule).
4. Heat efficiency is `6 + heat-sink capacity − maximum movement heat`.
   Design capacity ignores damaged heat sinks; current capacity uses available
   heat sinks.
5. Weapons are processed zero-heat first, then descending modified BV, ties by
   lower heat. If cumulative heat reaches the heat efficiency threshold, the
   weapon that crosses it keeps full BV and later weapons contribute half BV.
6. Add tonnage × `1.0` (TSM is not modelled yet).
7. Speed factor uses
   `MP = running MP + ceil(jumping MP / 2)` and
   `round((1 + (MP − 5) / 10)^1.2, 2)`.
8. `OBR = Weapon Battle Rating × Speed Factor`.

### Final value and pilot skill

- Design BV = `round_half_up(DBR + OBR)`.
- Current BV = `round_half_up(current unskilled BV × v4.1 skill multiplier)`.
- Invalid skill values outside 0–8 throw `ArgumentOutOfRangeException`.

## Explicit exclusions

The current slice supports standard armor/structure/gyro, Fusion/XL Fusion/
Light/Compact/ICE engines, single heat sinks, jump jets, MASC (BV movement
only), current Level 1 weapons/ammo, rear-mounted weapons, and explosive ammo.
CASE, Clan equipment, Gauss rifles, Artemis IV, targeting computers, TSM,
stealth armor, special armor/structure, double heat sinks, advanced
weapon-heat multipliers, IndustrialMech fire control, C3, TAG, external stores,
and a BV breakdown UI are out of scope.

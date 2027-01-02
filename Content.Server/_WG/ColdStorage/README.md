# ColdStorage

Grid stasis: everything on a grid in space that nobody is aboard or near is paused where it stands, keeping all its
state at no cost a tick, and woken when someone comes. Written by Gandalf2k15 for
[pull request 783](https://github.com/VanguardControl/Wolfgate/pull/783) (AGPL-3.0), which also saves and deletes idle
grids and planets; only the stasis part is here, under the same names, so the rest can follow.

It is off by default. On 13 December the live census had 170,000 to 200,000 of 776,000 entities on grids nobody had been
within 128 m of for five minutes.

## How it works

- `WGGridStasisSystem` watches every grid in space. One nobody has attended for `wg.stasis.idle` seconds (300) has its
  contents paused, things first and mobs last, within `wg.stasis.budget_ms` (2) a tick. Walls, windows, doors and
  cables, which do nothing a tick, are left alone, and so are docks, curtains and windoors,
  spawn points, cryo pods, ghost roles, bodies with a mind and deed holders.
- Never asleep: planets and what stands on them, rocks, and any grid with a Lattice anchor or relay on it, since the
  whole sector reads those. A ship flown for a player (its console's autopilot, a drone under a control console) and a
  deeded ship something steers count as attended.
- The grid itself stays awake: it drifts, collides, shows on radar with the heat it went in with, and answers to its deed
  and to cleanup. Atmos leaves it out.
- A viewer (a body, camera, signed-in admin's ghost or announced jump exit) within `wg.stasis.range` (128 m) keeps a grid
  awake, and one within `wg.stasis.wake_range` (96 m, never less than what players are sent) wakes it. A grid someone is
  about to see is woken ahead of the budget, at most 20 ms a tick. Docked ships share the nearest viewer of any of them,
  and a station has those of the ships docked to it.
- Any other ghost wakes nothing and keeps nothing awake. It sees a grid in stasis standing still, and is never paused
  itself. `Viewers` lists ghosts too, for the hull sweep, which deletes nothing anyone is looking at.
- It also wakes for a split, a blast, a hit on its hull or shield, a collision, and a player taking a body aboard. An
  attack keeps it awake for two minutes, whether or not it was asleep.
- A ship somebody owns (a deed out for it, or an owner on its register) goes by rules of its own
  (`WGGridStasisSystem.PlayerShips.cs`). It sleeps, with its power on or off, once nobody has been aboard or within
  `wg.stasis.player_range` (64 m) for `wg.stasis.player_idle` (900 s). For one docked at a station, or to a ship docked
  there, only people within `wg.stasis.berthed_range` (10 m) count. Owners who are connected are told in chat, at most once
  an hour for each ship.
- A living NPC crew, a research server earning points or a working item miner (crypto farm, disk printer) keeps an owned
  ship awake, since those go on with nobody there. Generators, lathes and everything else aboard wait.
- A system that acts on a grid from afar calls `Wake`, or holds it with `Pin` and `Unpin`: ropes, tractor beams, the
  drydock, the hack harpoon, autopilot docking and orbits, hailing, armed warheads and nukes, salvage magnets, ship sales, deeds
  and the ship admin and Crew Setup panels do.
- On waking, rot, plants and self-charging batteries move on by the time away (`WGCatchUpSystem`,
  `wg.stasis.catch_up`).

## Ships NPCs fly

A ship an NPC steers or fires the guns of (an encounter's crew, a drone core) goes by ranges of its own
(`WGGridStasisSystem.AiShips.cs`).

- It sleeps once nobody has been within `wg.stasis.far_range` (3,500 m) for `wg.stasis.far_idle` (60 s). Its hull is
  stopped, and gets its speed back when it wakes, which is once someone is within `wg.stasis.far_wake_range` (3,000 m;
  weapons lock on from up to 2,560 m) or plots a jump to there.
- It flies on with nobody near while it steers for or fires at a ship with people aboard, or while a handler of
  `WGFarShipEvent` asks for it, as `Encounters` does for ships with something left to do. Asleep, it wakes once people are
  aboard the ship it was after. What two of them do to each other out of everyone's sight wakes neither.
- `wg.stasis.npc_ships` covers them too, unless `wg.stasis.far_ships` is turned off. The numbers are on the Dials page under
  Far AI Ships. The gauge `wg_stasis_npc_helmed{state}` counts them: `near` someone, `flying_on` with nobody near, left
  `alone` and about to sleep, `asleep`.

## Turning it on

`wg.stasis.enabled` alone covers grids with no owner: wrecks, derelicts and event grids. Then, one at a time,
`wg.stasis.stations` (stations and points of interest) and `wg.stasis.npc_ships`. Ships somebody owns sleep as well unless
`wg.stasis.player_ships` is turned off; its numbers are on the Dials page under Empty Player Ships. Keep each stage for a
busy shift and compare with the one before: the p99 tick should be no worse, `wg_stasis_worst_tick_ms` under 20 (it
counts wakes other systems ask for too), and no grid without an owner should still be asleep when a player in a body can
see it. A ship somebody owns can be: it wakes once someone is within `wg.stasis.player_range`, or `wg.stasis.berthed_range`
if it is docked at a station.

Turning `wg.stasis.enabled` off wakes everything over the next ticks (`wg.stasis.drain_ms`, 5); `wg_stasis wakeall` does
it at once. `wg_stasis` (Debug flag) counts grids by state, lists the largest asleep, and wakes, pins or unpins one.
Gauges: `wg_stasis_grids{state}`, `wg_stasis_entities`, `wg_stasis_wakes_total{reason}`, `wg_stasis_pauses_total`,
`wg_stasis_max_cycles`, `wg_stasis_worst_tick_ms`, `wg_stasis_player_ships{state}` (owned ships `in_use`, left `alone` and
about to sleep, `at_work` with nobody near, `asleep`) and `wg_stasis_player_ship_entities`. The `Entity census` log line
gives the grids and entities asleep.

## Limits

A system that reaches a sleeping grid from far away without waking it finds it paused: a query that skips paused
entities won't see what is on it. The ones found so far use `AllEntityQuery` or wake it first. Something moved off a
sleeping grid from afar stays paused until that grid wakes, so wake the grid before moving it.

A ship asleep keeps its charge, and grid cleanup leaves a ship with charge in an APC alone. An abandoned ship that fell
asleep with its power on therefore stays, asleep, to the end of the round.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/ColdStorage/RottingSystem.WGCatchUp.cs`](RottingSystem.WGCatchUp.cs)
- [`Content.Server/_WG/ColdStorage/SalvageSystem.WGStasis.cs`](SalvageSystem.WGStasis.cs)
- [`Content.Server/_WG/ColdStorage/WGCatchUpSystem.cs`](WGCatchUpSystem.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasis.cs`](WGGridStasis.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasisSystem.AiShips.cs`](WGGridStasisSystem.AiShips.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasisSystem.Attendance.cs`](WGGridStasisSystem.Attendance.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasisSystem.cs`](WGGridStasisSystem.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasisSystem.Exemptions.cs`](WGGridStasisSystem.Exemptions.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasisSystem.PlayerShips.cs`](WGGridStasisSystem.PlayerShips.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasisSystem.Policy.cs`](WGGridStasisSystem.Policy.cs)
- [`Content.Server/_WG/ColdStorage/WGGridStasisSystem.Wakes.cs`](WGGridStasisSystem.Wakes.cs)
- [`Content.Server/_WG/ColdStorage/WGStasisCommand.cs`](WGStasisCommand.cs)
- [`Content.Server/_WG/ColdStorage/WGStasisCVars.cs`](WGStasisCVars.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisHooksTest.AiShips.cs`](../../../Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisHooksTest.AiShips.cs)
- [`Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisHooksTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisHooksTest.cs)
- [`Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisPlayerShipsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisPlayerShipsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ColdStorage/GridStasisTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/ColdStorage/ai-ships.ftl`](../../../Resources/Locale/en-US/_WG/ColdStorage/ai-ships.ftl)
- [`Resources/Locale/en-US/_WG/ColdStorage/cold-storage.ftl`](../../../Resources/Locale/en-US/_WG/ColdStorage/cold-storage.ftl)
- [`Resources/Locale/en-US/_WG/ColdStorage/player-ships.ftl`](../../../Resources/Locale/en-US/_WG/ColdStorage/player-ships.ftl)

### Docs

- [`Docs/_WG/ColdStorage/README.md`](../../../Docs/_WG/ColdStorage/README.md)

## Non-modular edits

- [`Content.Server/_CorvaxNext/Silicons/Borgs/AiRemoteControlSystem.cs`](../../_CorvaxNext/Silicons/Borgs/AiRemoteControlSystem.cs): a borg on a ship in stasis is listed too
- [`Content.Server/_Crescent/DroneControl/DroneControlSystem.cs`](../../_Crescent/DroneControl/DroneControlSystem.cs): a drone in stasis wakes to carry out its order
- [`Content.Server/_Mono/Detection/ThermalSignatureSystem.cs`](../../_Mono/Detection/ThermalSignatureSystem.cs)
  - a grid's heat isn't totalled from the parts that woke in time for their turn
  - a grid in stasis keeps the heat it went in with, until all its parts have had a turn again
- [`Content.Server/_Mono/FireControl/FireControlSystem.cs`](../../_Mono/FireControl/FireControlSystem.cs): paused guns of a grid in stasis still count
- [`Content.Server/_Mono/NPC/HTN/ShipSteeringSystem.cs`](../../_Mono/NPC/HTN/ShipSteeringSystem.cs): a pilot paused with its ship keeps the helm and gives no thrust
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.Consoles.cs): the sale prechecks look at the hull's items, which are paused in stasis
- [`Content.Server/_NF/Shipyard/Systems/ShipyardSystem.cs`](../../_NF/Shipyard/Systems/ShipyardSystem.cs): the organics check, appraisal and clean-up need the hull awake
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs): a server on a station in stasis still relays
- [`Content.Server/Salvage/SalvageSystem.Magnet.cs`](../../Salvage/SalvageSystem.Magnet.cs)
  - the magnet's grid may sleep again
  - salvage stays out of stasis until the magnet lets go, if its lease is still live
  - the magnet's own grid stays out of stasis too, if its lease is still live
- [`Content.Server/Shuttles/Systems/ShuttleConsoleLockSystem.cs`](../../Shuttles/Systems/ShuttleConsoleLockSystem.cs): a deed on a paused holder still counts

<!-- WOLFGATE-GENERATED END -->

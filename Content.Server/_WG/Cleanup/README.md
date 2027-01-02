# Cleanup

Keeps Mono's cleanup systems (`Content.Server/_Mono/Cleanup`) safe and cheap at high entity counts.

- `CleanupHelperSystem` fails closed: a protection radius that is zero, negative or not finite keeps the entity.
- Player protection (`HasNearbyPlayers`) checks distances against a snapshot of player-bound entity positions,
  rebuilt on the first check of a tick (`CleanupHelperSystem.Players.cs`), instead of a spatial lookup per candidate.
  It walks the round's minds to the bodies they own, not every mob's mind container.
- `SpaceCleanupSystem` makes the same decisions as before but rejects candidates before pricing them whenever the
  answer doesn't depend on price (`SpaceCleanupSystem.Fast.cs`), and runs its wall-stuck overlap test through a
  compiled delegate instead of a reflection `Invoke` per contact.
- Wall-stuck means stuck in a wall or window, with the centre at least 0.15 m inside it; a door, machine or table, or
  a crate resting against a wall, doesn't count (`SpaceCleanupSystem.Walls.cs`). Cyberware and parts with paid-for
  augments are never swept up, nor is a severed limb with either anywhere on it, such as a flesh leg on a bought foot.
- The space walk (`SpaceCleanupSystem.Walk.cs`) leaves planets out. A planet's map is a grid itself, so whatever lies on
  its ground is near a grid and is never deleted. Keep it that way: the same check is what protects a planet's trees,
  camps and machines.
- `GridCleanupSystem` leaves an owned ship alone while one of its owners is in the round
  (`GridCleanupSystem.Owners.cs`). Without that, a bought ship worth 30,000 or less with its IFF label hidden, no
  charged APC and nobody within 628 m was deleted after half an hour. A ship is owned if it has a deed or is registered
  to an account, as one claimed with an encounter deed is. An owner is any account in
  `WGShipAdminSystem.OwnerAccounts` that is connected and has joined, or has left a living body, and
  anyone connected who carries the deed. Somebody who has been a ghost for `wg.cleanup.owner_ghost_minutes` (10) no
  longer counts. Each check that finds an owner starts the wait over, so an
  abandoned hull goes `wg.cleanup.owned_ship_duration` (half an hour) later, however short the wait for other grids is.
  A ship kept for as long as cleanup waits is logged: `Kept owned ship ... from cleanup`.
- When a bluespace event ends, a grid somebody has claimed with a banner stays and the event's other grids and maps go
  (`BluespaceErrorRule.Ended`).

- `GridCleanupSystem` leaves alone the asteroids and wrecks a world chunk owns (`GridCleanupSystem.Fields.cs`,
  `wg.cleanup.keep_field_debris`). The chunk queues them for deletion when it unloads. Before, a short cleanup wait
  emptied loaded fields within a minute or two, and every chunk that loaded again with none of its rocks left laid out
  a whole new field.
- A grid cleanup picks leaves its map at once and is emptied over several ticks under `wg.grid_delete_budget_ms`
  (`WGGridDeleteSystem`), instead of the whole hull being deleted at the end of one tick.

- `WGHullSweepSystem` deletes the wrecks and derelicts grid stasis (ColdStorage) has kept asleep for
  `wg.cleanup.hull_sweep_minutes`, or `wg.cleanup.hull_visit_minutes` if a player has been at them, with nobody within
  `wg.cleanup.hull_sweep_range`. Grid cleanup keeps a hull for its worth, its power or a shown label, so these stayed all
  round. It takes only a hull that is nobody's: never one staff or a player worked on, nor one with a deed, an account it is
  registered to, a
  banner, a dock in use, a living NPC crew, a body someone played, a cryo pod, a ghost role, a warp point, or anything
  bought, traded, lent or deeded aboard, nor a station, a point of interest, a world chunk's own wreck or part of a
  running encounter, contract, event or game rule. Loose gear without such a mark, such as what somebody came into the round
  with, doesn't keep a hull and goes with it. When somebody is in range as it looks, the hull's whole wait starts again; a
  hull kept for another reason is looked at again after ten minutes.
- An encounter's ship is free once its encounter is gone, an event's once its rule has `EndedGameRuleComponent`, and a
  contract's wreck once the contract takes `CleanupImmuneComponent` off it. What a game rule loaded for itself stays.
- The sweep and its dry run need grid stasis, which finds the sleeping hulls: `wg.stasis.enabled`, and
  `wg.stasis.npc_ships` for NPC ships, whose wrecks count as theirs until somebody claims them. Both are off by default.
  With the first off nothing is swept or listed, and one line in the log at server start says so.
- With `wg.cleanup.hull_sweep_dry_run` on, the default, it deletes nothing and logs each hull it would delete once, with a
  total every ten minutes: every hull listed so far, which is what the sweep would have deleted, and how many of those have
  woken since because somebody came back. Read a round of that before turning it off. Each hull deleted is logged with
  why. Every ten minutes the log also counts the hulls it had to keep by reason, and the ships of unfinished encounters
  that stand asleep, with how much is paused on them and the longest idle time.
- `WGHullTouchedComponent` marks a hull for the round (`WGHullSweepSystem.Touch.cs`). Most marks say that somebody visited,
  which gives it the longer wait: a player's body comes on it or within 8 m; a player's tractor beam holds it; a player docks
  a ship to it from a helm or by autopilot, or an owned ship docks to it any other way; an item, or something that can be
  dragged, comes to lie on it from off the hull; an admin ghost stays on it for 20 s. An NPC ship docking to a hull doesn't
  mark it.
- A mark with `Lasting` keeps the hull for good: staff spawn it, load it with a console command, edit it with the placement
  tools or use something on it as a ghost; a player builds, unpacks a flatpack or bolts something down on it, or is in their
  body for the first time there; it breaks off an owned ship or a station. A piece of any other hull gets the mark that hull
  has. Code that makes a hull for somebody calls `MarkTouched` with `lasting: true`.
- Building counts once it has worked. The construction menu raises `ConstructedEvent`; an RCD, a ship repair tool, floor
  tiles, cables and what goes up straight from the hand (turrets, traps, inflatable walls, carpets) raise `WGBuiltOnEvent`.
  Code that puts something up in another way raises that too. Taking things apart is only a visit, and so is finishing a
  girder that was there already.

- `WGBodyCleanupSystem` turns an NPC's body into remains when it has been dead for `wg.cleanup.body_minutes` with nobody,
  ghosts too, within `wg.cleanup.body_range`. A body is about fifty entities with its organs, and it rots for as long as it
  lies there. What it wore and held goes into `WGRemains` (`WGRemainsAnimal` if it was no person); what was stuck in it falls
  off. Clicking those, or their Search verb, drops the gear and leaves `SojournHumanRemains` or `WGAnimalBones`, which a body
  with nothing on it becomes at once. It takes two bodies a second at most.
- It watches bodies with `WGNpcBodyComponent`, which a mob with `HTN` or `WGCrew` gets when it dies. Five kinds never get
  it: one that neither rots nor can be butchered, such as a robot; a trader; a planet's wildlife, which `Planets` clears
  away itself; one that died within 30 ticks of being spawned, so was put there dead; and one that died while it was stored,
  carried or dragged by a player. A body loses it when a player drags it, when it is carried, strapped down or stored, and
  when it gets up. One of a crew that dies strapped to its chair does get it, as the chair lets go of it only after that.
- It leaves a body a player has ever been in (`WGPlayedBodyComponent`) or that has a mind or a bank account; one that is
  wanted for a bounty, warrant or contract, may get up again or be played, or has cyberware or an item in it that it wasn't
  spawned with; and any body in space, on a colony's map, on a `CleanupImmune` grid or where a Monolith stands.

- `WGLitterCleanupSystem` deletes rubbish and cheap things that have lain in one spot of a floor for
  `wg.cleanup.litter_minutes` with nobody, ghosts too, within `wg.cleanup.litter_range`. Space cleanup only takes what floats
  in space. It looks over every grid once a minute, for at most `wg.cleanup.litter_budget_ms` a tick, and deletes at most ten
  things a tick.
- What lay on a floor at its first look is part of the place and never goes. What was made there later, such as a casing, a
  wrapper or a drop, goes if it is rubbish. What somebody left there goes as rubbish, or as a cheap thing if it is worth up to
  `wg.cleanup.litter_value` and no player has been near for the whole wait. That is seen at the look once a minute, so a
  player who comes and goes between two looks doesn't count. Moving a thing starts its wait again.
- `Resources/Prototypes/_WG/Cleanup/litter.yml` says what is rubbish and what is a cheap thing, in the tidy magnets' format
  (`WGTidyMagnetSystem.JudgeBy`). It leaves identities, money, deeds, papers with writing on them, containers with something
  inside, and whatever was bought, traded, lent or made by name. The code also leaves what is labelled, engraved or switched
  on, what lies on a table, rack, belt or sales pallet or is wanted for a contract, and what lies within a tile of a floor
  somebody laid on a planet.
- It takes nothing off a hull that is owned, claimed, `CleanupImmune` or has a lasting mark, nor in a colony or an
  expedition. Once such a hull is nobody's again, what lies on it then counts as part of it.
- Both start with a dry run (`wg.cleanup.body_dry_run`, `wg.cleanup.litter_dry_run`) that counts each body or thing once and
  changes nothing. Every ten minutes, and when a dry run is turned on or off, the log names the commonest prototypes taken,
  or that would have been. Every ten minutes it also counts the reasons the other bodies stayed, and names the litter no rule
  lets go. Read two rounds of that before turning one off.

`CleanupRadiusTest`, `CleanupPlayerSnapshotTest`, `SpaceCleanupWalkTest`, `GridCleanupOwnerTest`, `GridCleanupFieldTest`,
`BluespaceClaimTest`, `HullSweepTest`, `BodyCleanupTest`, `LitterCleanupTest`, `CleanupCVarTest` and, for litter on a
planet, `PlanetLitterTest` cover it.

## CVars

Distances are metres, times seconds unless the name says minutes, values thalers. Every one applies as soon as it is set:
a shorter interval brings the next pass forward, and zero drops the pass in progress. Only a grid pass already running
still counts as the interval it started with. Those about owned ships, the hull sweep, bodies and litter are dials
(`Dials`), so staff can change them on the panel.

| CVar | Default | What it does |
|---|---|---|
| `wg.cleanup.grid_interval` | 300 | Time between grid passes, and what each pass adds to a grid's timer. Zero or less turns grid cleanup off. |
| `wg.cleanup.mob_interval` | 300 | Time between mob passes. Zero or less turns mob cleanup off. |
| `wg.cleanup.space_interval` | 600 | Time between space passes, each of which walks everything loose in space or on a grid. Zero or less turns them off; impact sweeps stay. |
| `wg.cleanup.walk_budget_ms` | 1.5 | Milliseconds a tick may spend on that walk. 0 does it in one tick. |
| `wg.cleanup.keep_field_debris` | true | Grid cleanup leaves the asteroids and wrecks a world chunk owns to the chunk, which deletes them when it unloads. |
| `wg.cleanup.hull_sweep_minutes` | 30 | How long a wreck that is nobody's must have been asleep before it is deleted. Zero or less: never. Does nothing with `wg.stasis.enabled` off, nor to NPC ships with `wg.stasis.npc_ships` off. |
| `wg.cleanup.hull_visit_minutes` | 45 | The same for a wreck a player has been at, if it is the longer of the two. Zero or less: never. |
| `wg.cleanup.hull_sweep_dry_run` | true | Only log what the hull sweep would delete. |
| `wg.cleanup.hull_sweep_range` | 512 | Anyone this close, ghosts and cameras too, keeps such a wreck and starts its wait again. Zero or less keeps them all. |
| `wg.cleanup.body_minutes` | 15 | How long an NPC must have been dead before its body becomes remains. Zero or less: never. |
| `wg.cleanup.body_range` | 32 | Anyone this close, ghosts too, keeps a body. Zero or less keeps them all. |
| `wg.cleanup.body_dry_run` | true | Only count the bodies that are due. |
| `wg.cleanup.litter_minutes` | 20 | How long a thing must have lain in one spot of a floor before it goes. Zero or less: never, and nothing is looked at. |
| `wg.cleanup.litter_range` | 32 | Anyone this close, ghosts too, keeps litter. Zero or less keeps it all. |
| `wg.cleanup.litter_value` | 50 | The most a thing that isn't rubbish may be worth. |
| `wg.cleanup.litter_dry_run` | true | Only count the litter that is due. |
| `wg.cleanup.litter_budget_ms` | 0.5 | Milliseconds a tick may spend on looking over floors. Never less than 0.05. |
| `mono.cleanup.debug` | false | Every system starts a pass each 15 s, and a grid pass still counts as a whole `grid_interval`, so grid timers run 20 times fast at the defaults. For testing; on a live server set the intervals instead. |
| `mono.cleanup.log` | true | An info line per deleted entity; for space junk, only with `wg.cleanup.space_log` on too. The count at the end of a pass is always logged. |
| `wg.cleanup.space_log` | false | A line per piece of space junk deleted. A pass deletes hundreds, and each line can make the game wait for the console. |
| `mono.grid_cleanup_duration` | 1800 | How long a grid must be free of players, power, a shown IFF label and value before it goes. It goes on the first pass after the timer is full, one interval later. Not a number: never. |
| `wg.cleanup.owned_ship_duration` | 1800 | An owned ship's wait in place of `grid_cleanup_duration`, from when its last owner left the round. It goes by the clock: `mono.cleanup.debug` and the ship's size don't shorten it. Zero or less: the same wait as any grid. Not a number: never. |
| `wg.cleanup.owner_ghost_minutes` | 10 | Minutes an owner can be a ghost and still count as in the round. Zero or less: as long as they watch. |
| `mono.grid_cleanup_aggressive_tiles` | 10 | A grid with fewer tiles (mass, so dense rock counts for more) has its timer sped up by `tiles / this` and its player distance cut by the square of that. Zero switches the scaling off; negative keeps every grid. |
| `mono.cleanup.grid.distance` | 628 | A player this close restarts a grid's timer. Zero or less keeps every grid. |
| `mono.cleanup.grid.max_value` | 30000 | A grid appraised above this is kept. Not a number keeps every grid. |
| `mono.cleanup.mob.distance` | 1280 | An NPC off-grid with no player this close, and no grid within `max_grid_distance`, is deleted. |
| `mono.cleanup.max_grid_distance` | 30 | Mobs: half the side of the box searched for grids. Space junk: the same, scaled by price as below. |
| `mono.cleanup.space.distance` | 628 | Space junk is kept within `this × aggression × √(price / max_value)` of a player, never less than 0.5 m. Negative keeps everything. |
| `mono.cleanup.space.max_value` | 3000 | Space junk priced above this is kept. Raising it also shrinks the radius protecting everything cheaper. |
| `mono.cleanup.impact.aggression` | 0.1 | Multiplies both protection radii for the sweep after a ramming, so lower is more aggressive and 1 is a normal pass. Negative: no sweep. |
| `mono.cleanup.impact.delay` | 5 | Time from a ramming to its sweep, so thrown debris has left the hull. |
| `mono.cleanup.impact.radius` | 60 | Radius of that sweep. Zero or less: no sweep. |

One ramming raises many impacts; a sweep whose centre a waiting sweep already covers isn't queued. A sweep happens where
the ramming was, wherever the ship is by then.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Cleanup/BaseCleanupSystem.Delete.cs`](BaseCleanupSystem.Delete.cs)
- [`Content.Server/_WG/Cleanup/BaseCleanupSystem.Interval.cs`](BaseCleanupSystem.Interval.cs)
- [`Content.Server/_WG/Cleanup/BaseCleanupSystem.Walk.cs`](BaseCleanupSystem.Walk.cs)
- [`Content.Server/_WG/Cleanup/CleanupHelperSystem.Players.cs`](CleanupHelperSystem.Players.cs)
- [`Content.Server/_WG/Cleanup/GridCleanupSystem.Fields.cs`](GridCleanupSystem.Fields.cs)
- [`Content.Server/_WG/Cleanup/GridCleanupSystem.Owners.cs`](GridCleanupSystem.Owners.cs)
- [`Content.Server/_WG/Cleanup/SpaceCleanupSystem.Fast.cs`](SpaceCleanupSystem.Fast.cs)
- [`Content.Server/_WG/Cleanup/SpaceCleanupSystem.Walk.cs`](SpaceCleanupSystem.Walk.cs)
- [`Content.Server/_WG/Cleanup/SpaceCleanupSystem.Walls.cs`](SpaceCleanupSystem.Walls.cs)
- [`Content.Server/_WG/Cleanup/WGBodyCleanupSystem.cs`](WGBodyCleanupSystem.cs)
- [`Content.Server/_WG/Cleanup/WGBodyCleanupSystem.Keep.cs`](WGBodyCleanupSystem.Keep.cs)
- [`Content.Server/_WG/Cleanup/WGCleanupTally.cs`](WGCleanupTally.cs)
- [`Content.Server/_WG/Cleanup/WGHullSweepSystem.cs`](WGHullSweepSystem.cs)
- [`Content.Server/_WG/Cleanup/WGHullSweepSystem.Report.cs`](WGHullSweepSystem.Report.cs)
- [`Content.Server/_WG/Cleanup/WGHullSweepSystem.Touch.cs`](WGHullSweepSystem.Touch.cs)
- [`Content.Server/_WG/Cleanup/WGHullTouchedComponent.cs`](WGHullTouchedComponent.cs)
- [`Content.Server/_WG/Cleanup/WGLitterCleanupSystem.cs`](WGLitterCleanupSystem.cs)
- [`Content.Server/_WG/Cleanup/WGLitterCleanupSystem.Keep.cs`](WGLitterCleanupSystem.Keep.cs)
- [`Content.Server/_WG/Cleanup/WGNpcBodyComponent.cs`](WGNpcBodyComponent.cs)
- [`Content.Server/_WG/Cleanup/WGPlayedBodyComponent.cs`](WGPlayedBodyComponent.cs)
- [`Content.Server/_WG/Cleanup/WGPlayedBodySystem.cs`](WGPlayedBodySystem.cs)
- [`Content.Server/_WG/Cleanup/WGRemainsComponent.cs`](WGRemainsComponent.cs)
- [`Content.Server/_WG/Cleanup/WGRemainsSystem.cs`](WGRemainsSystem.cs)

### Shared

- [`Content.Shared/_WG/Cleanup/WGBuiltOnEvent.cs`](../../../Content.Shared/_WG/Cleanup/WGBuiltOnEvent.cs)
- [`Content.Shared/_WG/Cleanup/WGCleanupCVars.cs`](../../../Content.Shared/_WG/Cleanup/WGCleanupCVars.cs)
- [`Content.Shared/_WG/Cleanup/WGFloorCleanupCVars.cs`](../../../Content.Shared/_WG/Cleanup/WGFloorCleanupCVars.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Cleanup/BluespaceClaimTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/BluespaceClaimTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/BodyCleanupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/BodyCleanupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupCVarTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupCVarTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupPlayerSnapshotTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupPlayerSnapshotTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupRadiusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupRadiusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/CleanupSeveredLimbTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/CleanupSeveredLimbTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupFieldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupFieldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupOwnerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/GridCleanupOwnerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/HullSweepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/HullSweepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/LitterCleanupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/LitterCleanupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cleanup/SpaceCleanupWalkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cleanup/SpaceCleanupWalkTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Cleanup/litter.yml`](../../../Resources/Prototypes/_WG/Cleanup/litter.yml)
- [`Resources/Prototypes/_WG/Cleanup/remains.yml`](../../../Resources/Prototypes/_WG/Cleanup/remains.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Cleanup/cleanup.ftl`](../../../Resources/Locale/en-US/_WG/Cleanup/cleanup.ftl)
- [`Resources/Locale/en-US/_WG/Cleanup/floor-cleanup.ftl`](../../../Resources/Locale/en-US/_WG/Cleanup/floor-cleanup.ftl)

## Non-modular edits

- [`Content.Server/_Mono/Cleanup/BaseCleanupSystem.cs`](../../_Mono/Cleanup/BaseCleanupSystem.cs)
  - an interval cvar of zero or less turns this system's passes off
  - the queue is still being filled during a walk
  - a system can spread the walk that fills the queue over several ticks
  - at info and with the time the walk took
  - space cleanup deletes hundreds a pass, so it logs only their count
  - grid cleanup deletes a hull over several ticks; was QueueDel(uid)
- [`Content.Server/_Mono/Cleanup/CleanupHelperSystem.cs`](../../_Mono/Cleanup/CleanupHelperSystem.cs)
  - queries for the player snapshot
  - fail closed, an invalid protection radius must not permit cleanup or reach the spatial query
  - distance check against a player snapshot rebuilt each tick, not a spatial lookup per call
  - price-scaled cleanup can produce zero or non-finite radii, preserve the entity in that case
- [`Content.Server/_Mono/Cleanup/GridCleanupStateComponent.cs`](../../_Mono/Cleanup/GridCleanupStateComponent.cs)
  - how long only an owner in the round has kept this ship from the timer above
  - when an owned ship's own wait began
- [`Content.Server/_Mono/Cleanup/GridCleanupSystem.cs`](../../_Mono/Cleanup/GridCleanupSystem.cs)
  - a duration that isn't a number never ends, where it left the old one running
  - an owned ship's own wait
  - an owner who only watches stops keeping their ship
  - the hard-coded 300 s as a cvar
  - world chunks' debris is left to its chunk
  - a world chunk's asteroid or wreck goes when its chunk unloads
  - a banner keeps its grid, as the guidebook says
  - a wait that never ends
  - no tiles or a negative tile cvar would divide the timer step by zero or run it backwards
  - a max value that isn't a number keeps the grid
  - nothing to keep it from
  - an owned ship is kept, its timer held at zero, while an owner is in the round
  - an owned ship waits its own time on the clock
  - by the interval this pass started with, without overflowing
- [`Content.Server/_Mono/Cleanup/MobCleanupSystem.cs`](../../_Mono/Cleanup/MobCleanupSystem.cs): the hard-coded 300 s as a cvar
- [`Content.Server/_Mono/Cleanup/SpaceCleanupSystem.cs`](../../_Mono/Cleanup/SpaceCleanupSystem.cs)
  - the 600 s above as a cvar
  - typed delegate for the per-contact wall-stuck overlap test
  - same decision with cheap rejections before pricing; unusual cvars fall through to the check below
  - cyberware and parts with paid-for augments are kept wherever they float
  - a bought item or trade crate caught in a wall is kept, its static price undersells it
  - floor the lookup radius, since a zero-price entity's zero radius asserted the server down.
  - vended crates spawn inside their vendor and can pile into walls; their worth is the price paid
  - only a wall or window counts, not a door, machine or table, and only with the centre well inside it
  - compiled call instead of a boxing reflection Invoke per contact
  - the caller passes a delay, which read as a time on the clock ran every sweep at once
- [`Content.Server/_NF/StationEvents/Events/BluespaceErrorRule.cs`](../../_NF/StationEvents/Events/BluespaceErrorRule.cs)
  - was a return, which left the event's other grids and its maps behind
  - a claimed grid stays, and the rest of its event still goes; was a return
- [`Content.Server/Engineering/EntitySystems/SpawnAfterInteractSystem.cs`](../../Engineering/EntitySystems/SpawnAfterInteractSystem.cs): the hull sweep leaves alone what a player built on
- [`Content.Server/Power/EntitySystems/CableSystem.Placer.cs`](../../Power/EntitySystems/CableSystem.Placer.cs): the hull sweep leaves alone what a player built on
- [`Content.Server/Shuttles/Systems/DockingSystem.cs`](../../Shuttles/Systems/DockingSystem.cs): the hull sweep leaves alone what a player docked to
- [`Content.Server/Shuttles/Systems/ShuttleSystem.Impact.cs`](../../Shuttles/Systems/ShuttleSystem.Impact.cs): a delay that isn't a number threw in every impact
- [`Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.Tool.cs`](../../../Content.Shared/_Mono/ShipRepair/SharedShipRepairSystem.Tool.cs): the hull sweep leaves alone what a player built on
- [`Content.Shared/RCD/Systems/RCDSystem.cs`](../../../Content.Shared/RCD/Systems/RCDSystem.cs): the hull sweep leaves alone what a player built on
- [`Content.Shared/Tiles/FloorTileSystem.cs`](../../../Content.Shared/Tiles/FloorTileSystem.cs): the hull sweep leaves alone what a player built on

<!-- WOLFGATE-GENERATED END -->

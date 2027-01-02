# EntityCensus

Says what the server's entities are, so a count that climbs through a round can be traced to what is spawning.

`WGEntityCensusSystem` counts every entity every `wg.census.interval` seconds (300; 0 turns it off), spending at most
`wg.census.budget_ms` (0.5) a tick, so a count of 800,000 takes a few seconds of ticks and no hitch. Each entity is
filed by where it is (`WGCensusKind`: station, player ship, NPC ship, asteroid, other grid, planet, loose in space,
nullspace) and whether it is paused. `Planet` is a world's own ground and what stands on it: terrain, sites and roads. A
grid standing on that ground is `PlayerShipOnPlanet`, `NpcShipOnPlanet` or `OtherGridOnPlanet` (camps, wrecks, debris).
Until 26 December 2026 `Planet` held those grids too: add the three to it to compare with an older figure. A hull in a
world's air or orbit, and a city's upper levels, stand on no ground and are filed as they would be in space. Prototypes are counted as entities come and go (`Flow`, below), so a census takes
those counts as they are, with how many of each prototype spawned and were deleted since the one before.

- Gauges: `wg_entities{kind, state}`, `wg_entities_prototype{prototype}` and
  `wg_entities_spawned_per_minute{prototype}` (the top 40 of each).
- Log: two `Entity census` lines per count, the totals by place and the 15 prototypes spawned most, and once an hour
  the eight largest maps, such as a world's ground or cavern, with how much of each is paused.
- Console: `wg_entcensus [now] [rows]` (Debug flag) prints the last count: place, prototypes, largest grids, up to 20
  maps by name with what is active and paused, and spawns.
  `now` counts everything in one tick.
- Loose items: `wg_entities_loose{kind}` and a log line say how many items lie straight on the ground or adrift in each
  kind of place, in no container and fixed to nothing.

`WGAudioCensusSystem` splits the sound entities (`Audio`, the prototype spawned most) by sound file over the same
interval: the gauge `wg_audio_spawned_per_minute{file}` and one log line, the top 20 of each.

`WGSolutionCensusSystem` splits the solution entities, which the census files under one name, by the solution's name
(`puddle`, `bloodstream`, `drink`) over the same interval: the gauge `wg_solution_entities{solution}` and one log line,
the top 20 of each.

Other systems read `WGEntityCensusSystem.Last`. One that shows it to someone calls `Watch()`, which has the count run
every `wg.census.watch_interval` seconds (120) for the next half minute, without the log lines.

`WGEntityCensusSystem.Flow` holds how many there are of each prototype right now, without a walk: every entity is
counted in as it is made and out as it goes. It also has what came and went in the last whole minute, and the counts
of the ten before. An entity made without a prototype joins it when it can be named: on a following tick, 20 of them a
tick, or, for one that never raises its initialisation, such as a grid made by hand, when the next count finishes.

## Physics census

`WGPhysicsCensusSystem` counts the bodies the physics step solves, the engine's awake set, every
`wg.census.physics_interval` seconds (30; 0 turns it off). The pass is one walk of a few thousand bodies, so it runs
in a single tick. It sizes which physics work is worth cutting: the 6 Dec v297 trace showed about 1,000 bodies moved
by the solver each tick without saying what they were.

- Buckets (`WGAwakeBucket`; a body counts in every bucket it fits):
  - moving or resting against the sleep tolerances as the solver applies them (0.1 m/s by default); jitter (under
    0.5 m/s) and fast (10 m/s or more) are subsets of moving, which also holds everything between them
  - sleep disabled, touching a contact, jointed
  - grid, mob, projectile, ship shield, piloted hull, and piloted hull at rest
  - off any grid, on a map whose own grid is the ground (planets), on no map, paused
  - far: no player's entity, ghosts included, within `wg.census.physics_far_range` (96 m) of the body's bounds;
    moving far and piloted far are subsets. If moving far is a small share of moving, pausing what nobody is near
    (grid stasis) saves little physics.
- Gauge: `wg_physics_awake{bucket}`.
- Log: one `Awake census` line every `wg.census.physics_log_every` counts (10, so every five minutes), with the
  buckets and the ten prototypes that move most.
- Console: `wg_physcensus [now] [rows]` (Debug flag) prints the buckets and the prototypes most often moving and
  awake.

## Presence census

`WGPresenceCensusSystem` counts who is on the server and what runs without them, every `wg.census.presence_interval`
seconds (30; 0 turns it off), all in one tick. It changes nothing. It says how many slots go to people who aren't
playing and how much of the world has nobody near it.

- People: queued, connecting, in the lobby, observing or playing, and how many of each have pressed no key, given no
  command and used no window for `wg.census.presence_idle_minutes` (10). Gauge `wg_people{state, idle}`.
- Thinking NPCs by kind (encounter crew, other crew, ship cores, consoles, turrets, traders, wildlife, the rest) and by
  how near a living player is: under 500, 1,000, 2,000, 3,000 or 4,500 m, beyond, or nobody on the map. Observers don't
  count as near. NPCs on a paused grid are counted apart, as they cost nothing; `npc_active_count` and the perf probe's
  `npcs` hold both. Gauges `wg_npcs_awake{kind, nearest}` and `wg_npcs_paused{kind}`.
- AI ships the same way, encounter ships and hulls flown by a core, with how many encounter ships are simulated and
  what keeps each of the others real (`WGKeptReal`). Gauges `wg_ai_ships{kind, nearest}`, `wg_ai_ships_simulated` and
  `wg_ai_ships_kept{reason}`.
- Player ships with nobody aboard, asleep or disconnected bodies included, and no living player within
  `wg.census.presence_ship_range` (64 m) for 5, 15 and 30 minutes, with the entities on them. One docked at a station
  counts people within `wg.census.presence_berth_range` (10 m) only. Gauges `wg_player_ships_unused{docked, minutes}`
  and `wg_player_ships_unused_entities{docked, minutes}`.
- Dead mobs without a mind, by where they lie. Gauge `wg_npc_bodies{place}`.
- Log: five `Presence census` lines every `wg.census.presence_log_every` counts (10, so every five minutes), the first
  with the milliseconds the count took.
- Console: `wg_presence [now]` (Debug flag).

## Idle grids

`WGIdleGridSystem` says how much of the server is grids in space nobody is using, to decide whether pausing them
(grid stasis) is worth building. It changes nothing. Every 5 seconds it notes the grids within `wg.census.idle_range`
(128 m) of a player's body, ghost or camera, and the grid each player's body is on, connected or not, within
`wg.census.budget_ms` a tick. Each census then adds up the grids nobody has been near for 5 and for 15 minutes, as
gauges `wg_entities_idle{kind, minutes}` and `wg_grids_idle{kind, minutes}` and two `Idle grids` log lines. The kinds
are `PlayerShip` (deeded), `NpcShip`, `Station`, `Asteroid` and `OtherGrid` (wrecks and everything else). Planets and
grids on them, grids in FTL, vehicle cabins and paused grids are left out. The figures are the most stasis could
pause: a powered player ship, for one, might have to stay awake.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/EntityCensus/WGAudioCensusSystem.cs`](WGAudioCensusSystem.cs)
- [`Content.Server/_WG/EntityCensus/WGEntityCensusCommand.cs`](WGEntityCensusCommand.cs)
- [`Content.Server/_WG/EntityCensus/WGEntityCensusSystem.cs`](WGEntityCensusSystem.cs)
- [`Content.Server/_WG/EntityCensus/WGIdleGridSystem.cs`](WGIdleGridSystem.cs)
- [`Content.Server/_WG/EntityCensus/WGPhysicsCensusCommand.cs`](WGPhysicsCensusCommand.cs)
- [`Content.Server/_WG/EntityCensus/WGPhysicsCensusSystem.cs`](WGPhysicsCensusSystem.cs)
- [`Content.Server/_WG/EntityCensus/WGPresenceCensus.cs`](WGPresenceCensus.cs)
- [`Content.Server/_WG/EntityCensus/WGPresenceCensusCommand.cs`](WGPresenceCensusCommand.cs)
- [`Content.Server/_WG/EntityCensus/WGPresenceCensusSystem.cs`](WGPresenceCensusSystem.cs)
- [`Content.Server/_WG/EntityCensus/WGPrototypeFlow.cs`](WGPrototypeFlow.cs)
- [`Content.Server/_WG/EntityCensus/WGSolutionCensusSystem.cs`](WGSolutionCensusSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/EntityCensus/AudioCensusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/EntityCensus/AudioCensusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/EntityCensus/EntityCensusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/EntityCensus/EntityCensusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/EntityCensus/IdleGridTest.cs`](../../../Content.IntegrationTests/Tests/_WG/EntityCensus/IdleGridTest.cs)
- [`Content.IntegrationTests/Tests/_WG/EntityCensus/PhysicsCensusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/EntityCensus/PhysicsCensusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/EntityCensus/PresenceCensusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/EntityCensus/PresenceCensusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/EntityCensus/SolutionCensusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/EntityCensus/SolutionCensusTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/EntityCensus/entity-census.ftl`](../../../Resources/Locale/en-US/_WG/EntityCensus/entity-census.ftl)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->

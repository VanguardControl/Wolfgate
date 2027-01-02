# Cathedral: how it is built

The frame every other page here hangs on: names, folders, who to ask for what, what a player can see, the performance
budget and the tests. [DESIGN.md](DESIGN.md) says what the world is for. **Decided** marks what the project lead has
settled.

## Names

| Thing | Name in code |
|---|---|
| The world as a whole | `WGCathedralWorldComponent`, on the gate |
| The gate | `WGCathedralGate`, an invisible entity on the sector map where the rift stands. It holds the world's state for the round |
| The pocket | The map behind the rift, a pocket of kind `WGPocketCathedral` |
| The pocket's body | The planet in the pocket. Always there |
| The sector's body | The planet on the sector map. There only while the world is up |
| The levels | The ground, the air, the clouds, the orbit and the crypts. Each has `WGCathedralLayerComponent` |
| The ground | A map that is also a grid, with `WGCathedralGridComponent` and `WGCathedralLandComponent` |
| The crypts | The one level under the ground |
| The church | The building at the centre, a set of rooms by name |
| Under, Tolling, Up, Sinking | The four phases (`WGCathedralPhase`) |

"The world" always means all of the levels together.

## Folders

Everything is in the `Cathedral` module, but for the work that is posted, which is in `Contracts`
([Contracts](Contracts.md)). The same sub-folders are used on the server, on the client and in what they share.

| Folder | Pages |
|---|---|
| `World` | [World](World.md), [Orbit](Orbit.md), [Rift](Rift.md), [Rising](Rising.md) |
| `Land` | [Land](Land.md), [Church](Church.md), [Floors](Floors.md), [Mapping](Mapping.md) |
| `Laws`, `Music` | [Laws](Laws.md), [Sound](Sound.md), [What you bring](Brought.md) |
| `Sight` | [Sight](Sight.md), [Look](Look.md) |
| `People`, `Dissenters`, `Hounds`, `Beds` | [People](People.md) |
| `News` | [News](News.md) |
| `Nave` | [Pews](Pews.md) |
| `Chapels`, `Slipway`, `Prisoners` | [Chapels](Chapels.md) |
| `Steeple`, `Crypts`, `Rooms`, `Strange` | [Steeple](Steeple.md), [Crypts](Crypts.md), [Rooms](Rooms.md), [Strange places](Strange.md) |
| `Choir`, `Procession`, `Returned`, `Feasts` | [Choir](Choir.md), [Procession](Procession.md), [Returned](Returned.md), [Feasts](Feasts.md) |
| `Faces`, `Relics`, `Memory` | [Faces](Faces.md), [Relics](Relics.md), [Memory](Memory.md) |

`WGCathedralSystem` and its partials, beside those folders, hold the rites of the station that the world took the place
of: the Toll and its doors, the hymn, the bell, the Keystone, the Vigil and the Wall of Names. They work on any grid
with `WGCathedralGridComponent`.

## Who to ask

Each of these is answered in one place, and nothing else works it out for itself.

| Question | Who answers |
|---|---|
| Whether there is a world, and its ground | `WGCathedralWorldSystem.TryGetWorld`, `TryGetGround`, `GroundReady` |
| Whether a map is one of its levels, and which sector that belongs to | `OnWorld(map)`, `SectorOf(map)` |
| Where in the sector somebody counts as being | `SectorPosition(uid)`: their own place, or the world's while it is up |
| Which players are there | `Visitors()`: everybody on any level, ghosts and the Choir too |
| Who is one of its own, and who is of the Choir | `Belongs(mob)`, `IsChoir(mob)` |
| Whether the Choir have the helm | `ChoirAtHelm(group)` |
| Where in its breath the world is, whether it is the stroke, where the hand lies | `WGCathedralBreath` (shared, static) |
| Where anybody who walks the roads is, now or at another time | `WGTimetableSystem.Where`, `WGTimetableLine.Where(now)` |
| Which tiles of the close are taken, and by whom | `WGStanding` (shared) |
| Whether somebody sees it as it is or as it is sung | `WGCathedralSightSystem.Of(mob)`, 0 to 1 |
| Whether the laws hold at a place | `WGCathedralQuietSystem.IsQuiet` |
| Whether a chapel is there, keeps its law, or has been turned | `WGCathedralChapelSystem.Has`, `Kept`, `Turned` |
| Whether somebody stands still for the stroke | `WGCathedralStrokeSystem.HeldAt(uid)` |
| Whether anybody is looking at a thing | `WGCathedralEyesSystem.On(thing, range)` |
| When a system is to look next | `WGCathedralTurns.Next(now, every)` |

## State and events

The round's state is on the gate: the phase and when it ends (`Phase`, `Next`), the feast (`Feast`), where it rises,
when it rose and when it sinks (`Spot`, `Rose`, `Sinks`), how often it has risen (`Rises`), and what the Choir have
planned (`Chosen`, `AskedFor`). What a client needs of it is on each level's `WGCathedralLayerComponent`, and for the
look from space on `WGCathedralOrbitComponent`.

Systems tell each other of changes by broadcast events:

| Event | When |
|---|---|
| `WGCathedralMadeEvent` | Its levels are there, and the ground is still forming |
| `WGCathedralBuiltEvent` | The ground has formed and everything on it is laid. People are placed from here on, a few each tick |
| `WGChapelsReadyEvent`, `WGNaveReadyEvent` | The chapels are in, and the nave |
| `WGCathedralPhaseEvent` | Each change of phase |
| `WGCathedralMovedEvent` | The time at which it next rises or sinks has moved |
| `WGCathedralBellEvent` | One of the four bells before it rises, the last of them as it arrives |
| `WGCathedralArrivedEvent`, `WGCathedralLeftEvent` | A player sets foot on the ground, or has left the world |
| `WGCathedralChapelEvent` | A chapel is broken, turned or mended, or has lost a part |
| `WGCathedralStillEvent` | The world has fallen still, with none of the six chapels left to the Choir, or stirs again |
| `WGCathedralFeastEvent` | Another feast is kept, or none |
| `WGCathedralNoiseEvent`, `WGCathedralHeardEvent` | Something on the ground was loud. A visitor was heard |
| `WGPrecentorFellEvent` | The Precentor is gone |
| `WGPrisonersFreedEvent`, `WGDissenterHomeEvent`, `WGProcessionBroughtEvent` | Somebody was got out of the Cells, or brought home |

## What a player can see

**21 tiles across and 15 down with the chat beside the view, and up to 30 by 17 with the chat over it**
(`CCVars.ViewportMaximumWidth`, `MainViewport.WgHeightFor`). The server sends 12 and a half each way, and all of any
chunk that touches. On the ground nobody ever sees further, and nothing in these documents may ask them to. Every
distance here is to be held against both.

- **What has to be seen** is within the smaller: ten tiles to either side and seven up and down.
- **What nobody may see,** a statue that walks or somebody who comes out of nothing, is off the larger: fifteen to
  either side and eight and a half up and down. `WGCathedralEyesSystem` asks it for every player, as they have turned
  their view, and nobody comes or goes within 14 tiles either.
- **What is further off is heard, or it is light.** A lantern's light comes onto a screen before whoever carries it.
  Whatever is heard [shakes the ash](Sound.md#the-ash-jumps) at that edge of the screen, so it is seen as well.
- **What has to be taken in at one look** lies within seven tiles of where you stand, so that it holds whichever way a
  map has been turned.
- **What everyone has to know is told by something that stands near everyone:** the wedge in each lamp's light for [the
  hand](Laws.md#the-hand), the clocks for the time left, the bell for the breath.
- **Nothing with eyes looks further than a player does.** Beadles and statues 10 tiles, pilgrims 7.
- **What is long is long in time.** The nave is seven tiles of nave, for half a minute.
- One place is let off, the end of the church's roof ([Steeple](Steeple.md#the-decks)), and one night, [Lamps
  Out](Feasts.md).

## Performance budget

The live server often sits at 175 players, so the world gets a fixed allowance and tunes itself to it.

- Numob's own measure: 100 awake idle mobs cost 2.6 to 3.7 ms a tick, 100 in combat 4.7 to 7.0
  (`Docs/_WG/Numob/README.md`, Cost). The world may spend **2 ms**, so about **60 awake at once**, however many exist.
- Numob mobs far from every player sleep (`NumobSystem.IsFarFromPlayers`). The dormancy range on planets is 48 m. A
  sleeping one costs next to nothing, so the total can be higher than the awake figure: 150 with brains at most.
- **Those who walk the roads have no brain running and no path to find.** Where each of the 148 is follows from the
  clock ([The timetable](People.md#the-timetable)), and only those near somebody have a body: about 6 to a place, 21
  when a file goes by, so 100 with a dozen visitors spread over the world. What they cost is the mover's work for a
  walking mob.
- Their body is light: `WGPilgrim` has a human's limbs and only a brain and a heart, and nobody on the roads eats,
  drinks or breathes. That is about 18 entities instead of 25. Whoever might leave with somebody, a dissenter or a freed
  prisoner, has a whole one. A body that was put away and hasn't been wanted for 3 minutes is deleted.
- Nothing here runs every tick. Sweeps are on their own clocks of half a second or more, and each walks `Visitors` or a
  kept list, never every entity. `WGCathedralTurns.Next` gives each its own place in the second, so that they don't all
  fall on one tick.
- **What nobody is near is not there.** Rock with rock on every side is no entity until something opens it (`Caverns`).
  Walls, rails and furniture are put away when neither a player nor a hull is near, and laid again before anybody could
  see them (`Folding`). Weeds, thorns and reeds are drawn by each client, and the server has none (`Undergrowth`).
  `wgcathedral fold` shows how much is put away, and turns that off for the round.
- **On clients,** the breath's work is only for what is in view: about 40 stones, 20 shadows and 250 flakes. The two
  sights cost one overlay for the ground and a second layer on each thing that has one. Together they may cost 1 ms a
  frame.
- **The stroke** touches those who are awake, 60 at most, twice in a breath, and nobody else.
- The ground forms at most once a round, spread over ticks by `WGPlanetPreloadSystem`'s budget. Its plan is drawn on
  another thread, and its people are made one at a time ([Land](Land.md#laying-it)). Look at this on a release server:
  a debug build is slow all through and hides a tick that isn't.

`CathedralLoadTest` (explicit, not in CI) builds the whole world and prints what a tick costs with nobody on it, with 12
visitors spread over it, with 60, and with 60 while the alarm rings, and the sixteen systems that cost most. On a
desktop machine in a Debug build, 2026-12-27: the Shard's own systems take 0.14, 0.4, 1.6 and 0.9 ms of a tick, and all
systems together 1.4, 3.4, 10.5 and 12 ms; the most of it is `PhysicsSystem`. With the alarm ringing 45 of its people
are awake. Run it again after any change to who is brought onto the ground.

## Tests

Folder `Content.IntegrationTests/Tests/_WG/Cathedral`; pure planning and rules in `Content.Tests/_WG/Cathedral`.

- `CathedralTestGround` lays a strip of floor that counts as the Shard's ground, for the rites. Its `NewRound` and
  `NewTurn` put a pair's clock and the systems' memory back, so a test doesn't start in the middle of somebody's breath.
- `CathedralWorldTest.Build` builds the small world most tests use: a fixed seed, a radius of 128, the whole church, two
  roads and a chapel on each. `CathedralFullWorldTest` holds what needs all six chapels.
- Anything that can be a pure function of a seed is one: the plan, the timetable, the placement of a rise, the breath,
  the song's levels, what somebody sees. Those are unit tests over many seeds.
- A world is thousands of entities. Its tests use `Dirty` pairs, never `Destructive`, and give them back with
  `CleanReturnAsync`.

## Text

What anybody says or reads is in Fluent files under `Resources/Locale/en-US/_WG/Cathedral`, about one to a page here.
Orders and dialogs are plain; pilgrims' lines carry the voice ([Voices](Voices.md)). What everyone is told is a few words
([Rising](Rising.md#warnings)).

**Players are never told a law.** No tooltip, tip or loading line gives one away. The guidebook page says that it rises,
how long it stays, that it keeps whoever is on it, that it hears you before it sees you, and where the way back is. The
rest is for people to tell each other.

## Admin command

`wgcathedral` takes one of these. `status` is the first thing to read when something looks wrong.

| | |
|---|---|
| `status` | The phase and its clock, the gate, the ground, the second of the breath, who is there, the feast and the pews |
| `gate`, `build` | Places the gate in the sector you are in. Makes the ground |
| `goto [place [number]]`, `goto x y` | A place by name, and which one of them: `goto Village 2`, `goto Convoy 3`. Or tiles east and north of the church's middle |
| `rise [x y]`, `sink [minutes]` | Tolls from the next stroke, and rises at a place in the sector if one is given. Has it sink in so many minutes, sooner or later than it was to; in one if none are given |
| `feast [which\|none]`, `alarm [off]` | Says which feast it keeps, or sets one at once. Rings the alarm |
| `memory [clear]`, `box clear <name>`, `book [clear]`, `wall remove <name>` | What it remembers of earlier rounds. What somebody said, off every recorder and ship model and out of the kept walk. The open book. A name off the Wall |
| `walk` | Sends the eight out on the kept walk |
| `fold [on\|off]` | How much is put away where nobody is near, and whether anything is, for this round |

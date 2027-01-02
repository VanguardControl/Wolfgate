# Rising and sinking

How the world comes into the sector and goes back.

## What players meet

One bell, on every station at once, and the lights dip. A minute and a bit later another. The pets have all turned to
face the same wall. Somebody nobody knows asks a question on the common channel, in a pleasant voice, and waits, and
isn't answered. At the fourth bell there is a steeple hanging in the sector with nothing under it.

The world runs down from that like wax, and sets. Then it has a name on the radar, and anyone can enter its orbit. Half
an hour later the bells start again, and when they stop it is gone, with everyone who was still on it.

**Decided:**

- It rises now and then, as a Monolith fragment does, and goes back by itself.
- It never rises on a planet, or too close to the Lattice or a station.
- Whoever is on it when it sinks goes with it. The rift is their way home.
- It arrives steeple first and leaves the same way backwards, its steeple burns down as its time runs out, and its ring
  can be seen from anywhere in the sector while it is up ([Orbit](Orbit.md#what-it-tells)).

## The clock

| Phase | Lasts | What happens |
|---|---|---|
| Under | 60 min first, then 75 − 8 for each fallen primary anchor (27 at least) | The pocket only |
| Tolling | 4 breaths, 4 min 48 s | Warnings. The spot is picked. The ground is built if it wasn't |
| Up | 30 + 5 for each fallen primary anchor, and up to 10 more for full [pews](Pews.md#what-it-does) (70 at most) | The sector body is there |
| Sinking | The last 5 min of Up | Warnings. Everything still works |

A round lasts six hours. With every anchor standing the world rises at about 1:05, 3:00 and 4:50, and is up a quarter of
the time. If all six fall in the first two hours it rises four times and is up nearly two thirds of it.

`WGCathedralClock` is a pure static class: `Wait(proto, fallen, rises)`, `Stay(proto, fallen, filled)`. The numbers live
on `WGCathedralPrototype`. The feast ([Feasts](Feasts.md)) is chosen at Tolling, never sooner, so the Chapter House can
still choose it ([Choir](Choir.md)).

- **Every change of phase falls on a stroke** ([Laws](Laws.md#the-build)): whatever the clock says, it waits for the
  next one. Thirty minutes is 25 breaths exactly.
- **Fallen primary anchors and filled pews** are counted when the phase starts, not live. An anchor that falls while it
  is up doesn't move the time everyone was told.
- **The time is kept by hand.** Somebody walks down the steeple putting out 48 candles, one at a time,
  and the world sinks at the last ([Steeple](Steeple.md#the-chandler)). They can be made late, by a quarter of an hour
  at most in a rising, and not once the five minutes have been announced. Nothing makes them early but the Keystone.
- **An early end:** a Keystone that raises an anchor while the world is up starts Sinking at once with 2 minutes on it.
- **Round end:** nothing rises once the round is over or its end has been called.
- **Turned off** (`wg.cathedral.enabled`, or `wgcathedral off`) it rises only when an admin has it rise. If its bells are
  ringing they stop. If it is up it stays until it sinks.
- **After Tacet** it goes on as before. All six are down, so it is up an hour and gone 27 minutes.

## Where it rises

`WGCathedralPlacement.Spots(...)` is pure: it takes the lists and a source of random numbers, and returns the spots to
try, the best first. The system gathers the lists and takes the first with no ship or station too near. Nothing in it
touches an entity, so a unit test can try thousands of sectors.

A spot passes when it is:

| Rule | Value | From |
|---|---|---|
| Away from the sector's centre | 20 to 34 km | `WGLatticeSystem.GetCentres`. Anchors stand within 3 km of it. Drives work to 34 km |
| From any other world | 6 km | The star system's planets, and every `WGSectorPlanetComponent` on that map |
| From any station or point of interest | 5 km | `WGEncounterSchedulerSystem.IsClearSpace(map, point, 2000, 5000)`, which also knows grids, hidden stations and gravity wells |
| From any ship or wreck | 2 km | The same call's grid clearance |
| From the gate, the Rests and the rifts | 5 km | Every `WGRiftComponent` on that map; at 34 km out they never clash, so this only guards odd maps |

Which of the passing spots:

1. The one nearest the world that [the Chapter House](Rooms.md#the-chapter-house) settled on, or the very one that [the
   Cartographer](Strange.md#the-cartographer) has told somebody.
2. Else the one nearest the place with the most deaths. Deaths within 3 km of each other count as one place, and a relic
   that is out in the sector counts as 2 of them ([Relics](Relics.md)). Deaths of Choir members don't count.
3. Else any.

Candidates are 48 bearings by 8 distances, turned by a seeded offset, sorted by the rule above and tested in order; the
first that passes wins.

It is picked at Tolling and **tested again as it rises**. If it no longer passes, pick again. If none passes, skip this
rise: back to Under for 10 minutes. The rules are never relaxed.

**Stations that arrive mid-shift** keep clear of it: `WGPoiArrivalSystem` counts every `WGSectorPlanetComponent` on the
map.

## The two bodies

The pocket body is made with the pocket and is never removed. The sector body is a second entity with the same planet
type, made at each rise.

**While it is under, no list names it.** Its network carries `WGUnchartedWorldComponent` (`Planets`), so the weather
forecast computer at Central leaves it out, and so does the bar that tells the lobby which worlds are forming. Whoever is
on it can have both.

### Rise

`WGCathedralWorldSystem.Rise`, once the ground is built. If it isn't, the bells go on for up to 5 more minutes, and then
the rise is left out.

1. `StarSystemMapSystem.WgAddPlanet` puts one more planet on the sector's map, drawn and pinned as its own are.
2. `ApplySurface` gives the body its surface. **It isn't registered** (`RegisterPlanet`): that would build the world a
   second time.
3. The body gets the pocket body's network and orbit map, and both of those are told that it is their planet now.
4. The phase is Up, and `WGCathedralPhaseEvent` says so.

### Sink

1. The network and the orbit map are given back to the pocket body.
2. **The sector body lets go of both before it is deleted.** `WGPlanetRegistrySystem.OnSectorPlanetShutdown` deletes the
   network a body names, and with it the whole world and everyone on it.
   `CathedralRisingTest.RisesAndSinksWithEveryoneOnIt` holds it to that.
3. `WgRemovePlanet` takes it off the map, and the phase is Under.

### Leaving orbit while up

The world's layers are centred on the pocket body's place (`WGPlanetNetworkComponent.Centre`), which in the sector would
be the wrong spot by tens of kilometres. So a ship that leaves or enters orbit is moved by the difference between that
and the body it comes out at. For every ordinary world the two are the same and nothing changes.

A ship halfway out to the sector as the world sinks finishes its hop. It left in time.

### Drawing it on clients

Clients never see a body's planet data as an entity: they build `PlanetarySystem` from the star system's prototype.
`StarSystemMapComponent.WgExtraPlanets` is sent to them besides, and one helper (`WgBuildWithExtras`) adds those planets
on both sides. Everything that reads the system's planets then has it: the sky, the radar, the sector map, the scope,
the contracts' areas and the scan reader. What the disc shows, and how it arrives and leaves, is in [Orbit](Orbit.md).

## Warnings

`WGCathedralWarningSystem`, on `WGCathedralPhaseEvent`. **No notice has the game's own chime.** Each comes with
`notice.ogg`, which is `seeing.ogg` twice, and the rising with `arrives.ogg`, three times
([Sound](Sound.md#the-recordings)).

**A few words, and nothing else.** No number, no place, no advice, and no heading over them that says who is speaking.
Something this size doesn't explain itself, and a crew that is told how far off it is has been told that somebody has
the measure of it. Where it is shows in the sky and on the map, how long it stays is in the guidebook, and what it keeps
is seen on landing ([Feasts](Feasts.md#what-you-see)).

| When | What |
|---|---|
| Tolling starts | "It is coming." |
| Each stroke, four of them | One low bell for everybody, wherever they are, and the lights dip for half a second. Nothing is shaken and nothing breaks. It is exactly as loud everywhere |
| At each stroke | Pets on stations turn a quarter of the way to its bearing, all together, and by the fourth they are facing it. Only the rotation is set. Nothing marks a pet, so take living mobs on a station's grid that can be petted (`InteractionPopupComponent`), aren't humanoid and have no player |
| Between strokes | **A call, and no answer.** A voice on the common channel says the first half of one of the twelve pairs ([Voices](Voices.md#call-and-answer)). If anyone answers it rightly on that channel before the next stroke, their candle is lit before they come ([Strange](Strange.md#the-field-of-candles)) and the first pilgrim they meet thanks them. Nobody is told either thing |
| It rises | "It is here." |
| 5 minutes before it sinks | "It is leaving." Whoever is on the world is told how long they have as well, in chat and over their own head |
| The last stroke but one | On the world only, the bell doesn't stop: it is struck on every beat until the end |
| It sinks | A sound for everybody, and for whoever is on it the sky goes black |
| It doesn't rise after all | "The bells have stopped." |
| The last chapel is lost | "The singing has stopped." |

The words go where the bell goes, to everyone in the round on whatever world they are. Nobody sends them, so a planet
with no transceiver doesn't miss them as it misses an announcement.

The dip in the lights is the client's: the world drawn at 0.55 for half a second, eased both ways, under the interface.
No lamp is touched, so nothing about power has to know. With reduced motion on it is 0.8.

## What is taken along

Everything on the layers simply stays on them: they never move. Nothing has to be carried.

- **Ships in orbit** when it sinks are in the pocket's orbit now. They leave into the pocket, then by the rift.
- **Players over 100 km from home with a dead drive** need fuel and air. The pocket's rift leaves them in the deep Coda.
  The torn chapel is the way for those with no ship.
- **Docked to something outside** can't happen: orbit is another map.
- **Ships left with nobody of theirs aboard** go to the Slipway ([Strange](Strange.md#the-measured-ship)).
- **SSD:** they have been [put to bed](People.md#whoever-falls-asleep-is-put-to-bed), and are in it next time. Cryo is
  as anywhere.

## Edge cases

- **Cleanup:** grids on the layers are kept from the cleanup sweep as on any planet. The gate, both bodies:
  `CleanupImmune`.
- **Encounters, contracts and gravity wells** treat a sector body as a planet from the moment it has
  `WGSectorPlanetComponent`. Contracts must not pick it as a world for ordinary jobs: `sanctioned: false`, and leave
  `WGSurfaceCathedral` out of `WGContractSystem.Areas`' worlds by name.
- **Two sectors with a Lattice:** the world is one per round, on the first. Others get none.
- **Admin `rise [x y]`** ignores the clock but not the placement rules. Without a place it rises where it would have.

## Tests

- `WGCathedralRisingTest` (unit): it waits less and stays longer as anchors fall, every change falls on a stroke, and
  in two thousand sectors of the size and crowding real ones have every spot keeps its distance. In a crowded one it
  rises nowhere. It rises where most died.
- `CathedralRisingTest.RisesAndSinksWithEveryoneOnIt`: it tolls, rises, gives its place in the sector and sinks with
  whoever is on it, and clients' charts follow. A weather forecast computer tells of it only while it is up, or on the
  world itself.
- `UnchartedWorldTest` (`Planets`): a world that isn't on the charts isn't named by the forecast or by the lobby's bar.
- `CathedralRisingTest.WhatWasNotMadeStaysUnder`: if making its ground goes wrong it doesn't toll, and no bare field
  rises.
- `CathedralKeystoneTest` and `CathedralVigilTest`: what a Keystone does, and the vigil once the Lattice is gone.
- On a real client: rise and sink with an observer watching the sky and the radar. Tests can't see overlays.

## Open

- Ships in orbit as it sinks go down with it, with no minute's grace: the warning is long. Nobody has ruled on that.

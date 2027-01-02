# The world

Ground, sky, weather, light, sound and levels.

## What it is

A dead country under low cloud, always at dusk. Grey grass, ash, black trees with nothing on them, and roads lit by
lamps someone still tends. From orbit it is bone-pale and wine-dark under low cloud, with one steeple at the pole and a
ring of fine lines round it ([Orbit](Orbit.md)).

It looks like a place that has been left. It is the reverse: it is kept, every hour, by people who all do the same thing
at the same time, and what is strange about it follows from that ([Laws](Laws.md)). There is a second country in the
same place, for those who shut their eyes ([Sight](Sight.md)). How both are drawn is in [Look](Look.md).

**Decided:** pilgrim world, one great church, graveyards, dead villages, roads and chapels.

It is built the way Vallum is (`Resources/Prototypes/_WG/TrenchWar/world.yml`), but for what this page says.

## Prototypes

In `Resources/Prototypes/_WG/Cathedral/World/world.yml`:

| Type | ID | Values |
|---|---|---|
| `planetPalette` | `WGPaletteCathedral` | ash `#3C343C`, wine `#542A32`, bone `#B8AC99`, air `#9987A8` |
| `planetaryAtmosphereType` | `WGAtmosphereCathedral` | colour `#6E6780`, thickness 0.12, cloudCoverage 0.8, cloudDensity 0.9 |
| `planetType` | `WGPlanetCathedral` | name Monolithian Shard, shader `WGCathedralWorld`, `earthMass: 1.9`, `customData` float `reach: 2.45`: radii from its middle to the end of its steeple |
| `starSystem` | `WGSystemCathedral` | star `WGStarPale`, one planet at distance 6500, angle 5.6, so the light falls from the upper left |
| `wgPocket` | `WGPocketCathedral` | **`weight: 0`**, so no Rest ever rolls it; no wrecks; no song of the Rests', since its own is heard there ([Sound](Sound.md#from-its-sky)); a dark sky of its own, `WGPocketSkyCathedral`. Its gate stands 100 to 118 km out ([Rift](Rift.md)) |
| `wgPlanetSurface` | `WGSurfaceCathedral` | below |
| `planet` | `WGCathedralSurface` | biome `WGBiomeCathedral`, mapLight `#7c7288`, breathable air at 281 K |
| `biomeTemplate` | `WGBiomeCathedral` | below |
| `wgPlanetWeather` | `WGPlanetWeatherCathedral` | perpetual, ash fall light and medium, `initialHour: 18`, `steadyLight: true`, `dayTemperatureSwing: 0` |
| `wgPlanetAmbience` | `WGPlanetAmbienceCathedral` | no loop: the wind keeps the breath ([Sound](Sound.md#the-build)). One-shots every 60 to 120 s: a cart, a door, sweeping, a hull's creak |
| `wgCavern` | `WGCavernCathedral` | surface `WGSurfaceCathedral`, level `WGCavernCathedralLevel` |
| `planet`, `biomeTemplate` | `WGCavernCathedralLevel`, `WGCavernBiomeCathedral` | the crypts |

The surface has a radius of 320, two layers of air, a cloud deck and an orbit, and isn't built at round start.

- `sanctioned: false` has the console ask before a ship enters its orbit, and say why (`entryWarning`).
- `boundaryTile: null`: no rim, because the world has no edge (below). `landingMargin: 20` keeps ships from landing
  past 300.
- On the ground, `groundComponents` puts `WGCathedralLand` (which tile, wall, fitting or map each thing in the plan is,
  [Land](Land.md)), `WGTimetable` (who walks, [People](People.md#the-timetable)), `WGRoadLamps` (what comes up where the
  lamps are out) and `WGCathedralGrid` (by which the old rites find their fittings).
- `WGChoirHome`, of the Lattice module, is on every level: nobody who answers the song there turns Remade, and a member
  who dies there rises whole. A surface has no list for the levels under it, so `WGCathedralLandSystem` gives it to the
  crypts.

The registry keeps one surface to a planet type, so nothing else may use `WGPlanetCathedral`. The tests build this same
surface at a radius of 128 (`CathedralWorldTest.Build`).

## Ground

The planner ([Land](Land.md)) lays its tiles first, and the biome grows round them and on them. In order:

1. `WGFloorCathedralAsh` everywhere.
2. `WGFloorCathedralGrass` in wide blots (OpenSimplex2, frequency 0.03, threshold 0.1).
3. Loose stones, as decals, nearly all of them in the ash.
4. Weeds in the grass (threshold 0.78), thorns in both (0.955), rocks in the ash (0.965).
5. Last, with `threshold: -1`, what the plan's own tiles grow: headstones in the graveyards, open graves, hedges, dead
   trees, saplings, reeds.

The marsh is a place, not noise, and so are the copses and the woods, which begin about 260 tiles out and thicken toward
the edge: the planner lays all three. Whatever has a state to keep is placed by itself: lamps, wells, shoes. Walls,
furniture and the papers that lie about come with the buildings' maps.

Every tile that the plan or a building lays answers `WGTerrainOpenTilesEvent`, or indoors the ground would count as a
room with no air of its own.

## Light

- `mapLight` is constant. `steadyLight: true` keeps the weather's clock off it, and `initialHour: 18` with
  `daySeconds: 100000000` holds the dusk for any round.
- Road lamps are the light that matters: `WGCathedralLamp`, radius 7, energy 2.2, `#d8a86a`, 11 tiles apart. Each is
  `Lit` or not ([People](People.md), the lamplighter). Two lamps' light just meets between them. With one out there is a
  dark gap of eight.
- **Light from below,** `#ffe0b8`, comes and goes with the breath: wells, stairs, open graves
  ([Laws](Laws.md#1-it-breathes)). Under the alarm it is red, as from space.
- **Why it is always dusk.** The church is at the pole. The sun goes round behind the cloud, low, once in six breaths,
  and never comes up. The steeple's shadow goes round with it: [the hand](Laws.md#the-hand).
- **All other shadows point at the church.** No sun casts them. `SunShadowComponent` is on the ground with its cycle
  off, and each client turns it.
- The map's colour is one of two: `#7c7288` as it is, `#c8a070` as it is sung, by each client's own eyes
  ([Sight](Sight.md#the-build)).

## No edge

Every other world stops at a wall of rock. This one hasn't got one. Past the last trees the ash thickens until you can
see nothing but yourself, and if you go straight on it thins again, and there are trees, and a lamp, and it is the road
on the far side. You have been walking toward the church since you turned your back on it.

- **How:** `WGNoEdgeSystem` looks at every player four times a second. One further out than 312 is moved to `-p`, 309
  from the middle, with what they ride and what they pull, eight things in a line at most. Facing and walking are left
  alone: going out at one side is coming in at the other. The barrier the bounds module puts round every world stands at
  320, so nobody ever reaches it.
- **What hides it:** from 300 out the ash closes in. Each client draws a dark edge round its own player, off the widest
  screen where it begins and 1.5 tiles off at 312. Both ends of the step look the same because there is nothing to see
  but ash. After the step it opens by 6 tiles a second at the most, so what is over there has arrived before it is seen.
- Ships in the air are turned back as on any world. A ship can't land past 300.
- **The processions go over it,** once in each round they make ([People](People.md#the-procession)). Their own system
  carries each of them across as they come to it, so a file is for a while half here and half on the other side. So does
  whoever else walks right round ([People](People.md#the-timetable)). Nobody stands about there. Hounds that chase
  someone through lose them, and sit down, and look at the place.
- Nobody can be stranded in the outskirts, and nobody can wait outside. Every way leads to the church.

## The crypts

One lower level, `WGCavernCathedral`: solid rock (`WGCavernBiomeCathedral`) with the planner's passages in it. They are
laid together with the ground, before the world forms ([Land](Land.md#laying-it)).

It has no mouths of its own. The ways down are the planner's stairs (`WGCathedralCryptStairs`): one in the church, one
in each chapel and one in each graveyard.

## Sound

Its own document: [Sound](Sound.md). One song, in time with the breath and at the same bar for everyone, sung by more or
fewer voices from place to place.

**Radio.** There is no transceiver, so headsets are dead here, as on any such world. What works is the crew channel
(`WGCrew`) and handhelds (`WGPlanetCommsSystem.ExemptChannels`). The Organ Loft spoils both while it plays
([Chapels](Chapels.md#organ-loft)).

## From orbit

Its own document: [Orbit](Orbit.md).

## Numbers

| What | Value | Why |
|---|---|---|
| Radius | 320 | Merak's. 71 s edge to church at a sprint (4.5 tiles/s), 128 s at a walk (2.5): a breath, or not quite two |
| Preload | Yes | The planner needs it, and nothing may pop in on a road |
| Gravity, air | Normal, breathable | People should be able to walk in with nothing |
| Temperature | 281 K | Cold, not deadly |

## Edge cases

- **Forming takes minutes.** A world of this size is the slowest thing in the module, so it is begun early: when the
  first ship comes through the rift, when the bells of a rising begin ([Rising](Rising.md)) or when [a castaway](#castaways)
  is on her way, whichever is first. A ship that reaches its orbit before it is done sees the usual forming bar.
- **`wg.planet_networks` or `wg.cathedral.enabled` off:** no gate is placed, so there is no world, no rift and no
  rising, and `TryGetWorld` is false.
- **Ships land anywhere open.** That is wanted. Trees and graves are crushed as on any world.
- **Setting down over a building is refused already.** `WgHoldsOffObstacles` keeps the hull hovering and tells its pilot
  "landing blocked" while a wall, window or door is under it (`WGLandingSurveySystem.IsBlockingObstacle`).
- **A crash is not refused.** It breaks everything solid and anchored within 1 m of the hull, built walls too, and
  again at every bite of the skid (`WgClearLandingObstacles`), and crushes whatever else is under her (`Smimsh`). For a
  village, a wall or a chapel that is right: a ship through the roof gets through every part of a chapel it touches at
  once. They still go one to a stroke, and somebody still has to see it ([Chapels](Chapels.md#breaking)).
- **The church has to stand.** Its walls, windows, piers, great doors and stairs carry `FTLSmashImmune`, and so does
  what nothing would put back inside it: the altar, the pulpit, the chart table, the Toll's bier, the Wall of Names, the
  calls and answers in the porch, the Reliquary's cases, the Keystone and the Lantern. Pews, benches and whoever sits on
  them have no such luck. A ship that slides into a wall is turned back by it (`WgPloughThroughWalls`); one that falls
  across it lies across it. It also spares warheads and signal beacons under a crash, on every world.

## Castaways

One crash start in fifty (`CrashStarts` in the `wgCathedral` prototype) comes down here, whether the world is up or
under. It is the only way in by the front door for a crew with nobody of the Choir.

- **Nobody is told.** They board a ship that falls toward some other planet, and get the usual three minutes. Then the
  clouds open on this one, and 4 s later her own PA says that the world below isn't the one on the chart.
- **She falls well out,** half to four fifths of the way to the edge, in the open country between two roads, where people
  will have heard her.
- **She is in nobody's way there** (`WGCastawayGround`). A falling ship glides some 15 tiles the way she faces, breaks as
  she comes down, and her pieces slide up to 22 tiles further and 13 to either side. All of that has to be open ground.
  Of 2,000 places the first is taken that has nothing but trees on it, or else the one with least. A footpath counts for
  little. A road counts for more, and so does the Convoy's way, or the Convoy would stand behind her until the round
  ends. What somebody built or lies buried in counts most, with any ship that is on the ground already.
- **The way home** is a repaired wreck, another crew's ship, or the [torn chapel](Rooms.md). Any ship may leave by the
  rift.
- **If the Shard isn't ready she falls where she was going.** As a round begins it has no gate yet and no ground. Its
  ground is begun as soon as the gate stands, and takes about a minute.
- No crash start is ever prepared over it (`WGCrashScenarioSystem.CanCrashOn`), or those made while it is up would fall
  on it as often as on any planet.
- **Admins:** `wgcathedral castaway` has every crash start that is still in orbit fall here, or the next one.
- **Build:** `WGCathedralCastawaySystem`. The crash start tells of itself twice, as `WGCrashPreparedEvent` and, when she
  is let go, as `WGCrashEntryEvent`. At the second one she is moved from the other world's orbit into this one's, and
  every piece of her by as much.

## Tests

- `CathedralCastawayTest`: one that is bound for the Shard has its ground made, and crashes where she was going if it
  isn't ready. Every piece of her comes to rest on the ground that was picked. One that isn't bound for it never falls
  there. An admin can send the one that waits, or the next.
- `WGCastawayGroundTest` (unit): on the ground that is picked nobody built anything, and no road or Convoy goes there,
  whichever way she faces. A second one doesn't fall on the first.
- `CathedralWorldTest.TheShardStands`: the network builds, and every layer and the crypts are the Choir's own. The
  ground, the church, the steeple and the crypts are where the plan has them.
- `CathedralCrashTest.ACrashSparesTheChurch`: a ship that falls on a chapel goes through its walls. The church's hold,
  and the wreck comes to rest.
- `CathedralRiftTest` and `WGRestTest`: the pocket behind the gate is `WGPocketCathedral`, and no other rift leads to
  it.
- `PlanetBoundsTest` (`Tests/_WG/Planets`): over the edge and in again on the far side, with whoever is pulled.
- The per-world checks (surface has a weather, ambience and cavern) pick it up; run the `Planets` and `Caverns`
  fixtures.

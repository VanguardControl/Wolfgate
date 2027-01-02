# From orbit

What a ship sees when the world hangs in front of it, and what it can read there.

## What players meet

A cracked, bone-pale world with wine-dark lowlands and low cloud. At its pole stands one steeple a third longer than the
world's radius, among dozens of lesser spires, and its shadow lies across the day side. On the night side the villages
are lit, thickest round the six chapels, and each chapel has a lamp that is seen from there.

It leans a little, turns slowly and never stops. Round it lies a flat ring of many fine lines, and outside that one more,
gold and as fine as a hair.

Then it breathes. The upper half of the world lifts off the lower, warm light comes out of the break, grit sifts down
from the rim, and the ring takes the light. It stands open a while. Then it closes, and a single bell stroke runs out
through the ring and lights its lines one after another.

**Decided:**

- This is the look: the Spire, as a real planet with terrain, weather, a night side and a crust with thickness.
- The breath is slow and methodical. Nothing about it is a swarm. The Pyramid is chaos, this is a liturgy.
- The turning has to feel natural.
- The break opens only a little ([Numbers](#numbers)). Any wider and it reads as a grin.
- The disc shows the live state of the fight: the six chapels, the pews and the bell.
- The breathing, the fine lines round it and the steeple stay.
- Nothing is drawn on its ground: no roads, no yards, no rows, and no seam where it opens once it is shut. No headstones
  stand in its ring, and the outermost line has no posts and no flames on it.
- It comes into a sky whole and leaves it whole: where it isn't, nothing of it is left.

## How it moves

It moves as a real world does. No part of it stops and starts, and nothing hangs still over a turning ground.

**Everything turns the same way,** its front to the right, on one axis that leans 0.13 rad to the right:

| What | Speed |
|---|---|
| The ground, and all that stands on it: steeple, spires, chapels | 60° in 72 s, always. 0.83° a second |
| The clouds | 11% faster than the ground |
| The ring, in five belts at `r = 1.175 + 0.080·j` | `0.04 · r^−1.5` rad a second, as orbits go: 1.8° a second for the innermost, 1.25° for the outermost |

A steady turn brings the next chapel to the front with each breath, and in six breaths they have all been there.

**The steeple's shadow is a clock's hand** ([Laws](Laws.md#the-hand)). The turn's zero is set once for each body from
the bearing of its star, so that the shadow points to one of the chapels at every stroke, the same one it lies across on
the ground. From orbit a crew can read off which chapel is next and how long that is. Up here it doesn't rest for the
stroke but goes by at an even pace, never more than two degrees from the one on the ground.

One sign rules this. A thing at longitude `θ` on the ground is drawn at `θ + turn`. The ground's texture is looked up at
`θ − turn`, and the steeple's faces and the spires must agree with it, or they slide the wrong way over the ground.

**One breath is 72 seconds.** `S(x)` is the smootherstep `x³(x(6x − 15) + 10)`, clamped to 0..1, and `t` is the time
into the breath.

| From | To | What | Curve |
|---|---|---|---|
| 2 s | 26 s | The world opens, and the ring brightens with it | `open = S((t−2)/24) − S((t−47)/21)` |
| 26 s | 47 s | It stands open | |
| 47 s | 68 s | It closes | as above |
| 68 s | 77 s | One bell stroke, which runs out through the ring at 0.15 radii a second from 0.95. It reaches the outermost line 4.7 s after it is struck | |

**The clock is the server's.** The client works the angles out from `CurTime` in doubles, wraps them and passes them in.
It never uses the shader's own `TIME`, so two crews side by side see the same thing.

**The ground keeps the same breath** ([Laws](Laws.md#1-it-breathes)). When the world is seen to open, the headstones by
the roads are lifting out of the ground at that moment, and the bell that runs out through the ring is the one that has
everyone down there standing still. The curves are in one place, `WGCathedralBreath`, and both read them.

## What it tells

| On the disc | Means | From |
|---|---|---|
| A chapel's lamp is red | It stands | `WGCathedralChapelEvent` |
| The red lamp burns lower | Some of its parts are gone ([Chapels](Chapels.md#breaking)), down to two fifths with one left. Anyone in orbit can see which chapel is being fought over, and how it goes | As each part goes |
| Its lamp is gold | It is turned | |
| Its lamp is out and the ground round it dimmed | It is broken, and stays so until it is mended whole | |
| How brightly the outermost line glows | The pews, in steps of two seats. Any side of it tells the same | [Pews](Pews.md) |
| Every light of the world's own turns red: the break, the steeple's windows, the villages, the outermost line | The bell has rung ([News](News.md)). It lasts as long as the alarm, 5 minutes, and takes 4 s to turn either way. Sunlight on the ground stays as it was | The alarm |
| The villages are dark, chapel lamps and steeple still lit | The feast is Lamps Out | [Feasts](Feasts.md) |

It tells everyone the same, Choir or not. No names, no numbers and no places of people.

**Decided,** all three:

- **The time left.** The steeple burns down like a candle: its windows are lit to the top as the world is whole, and
  dark from the top down to the foot by the time it sinks. Under, they light again from the foot up until the next rise.
  Somebody is walking down it putting them out, and can be made late ([Steeple](Steeple.md#the-chandler)): then the dark
  stops where it is.
- **Arriving,** 40 s: the steeple first, then the world down from it. **Leaving** is the same backwards, over the last
  minute ([below](#how-it-comes-and-goes)). The world is whole and enterable for all of it. It is only a picture.
- **From far off,** its ring shows as a small shape from anywhere in the sector while the world is up. Near by, its disc
  slides by a tenth of the ship's distance, as any planet's does. From where that would take it out of the view it stays
  at the view's edge on its bearing, and shrinks the farther off it is (`WGCathedralOrbit.Seen`). A ship that flies at
  it sees it grow ahead.

**In the pocket, while the world is up, there is nothing.** It runs back up into its steeple there in the minute in which
it comes into the sector, and is gone. Once it has sunk it runs down again in 40 s. The way in still works: a ship that
flies to where it hung gets to the same ground.

## How it comes and goes

**The steeple is a candle and the world is what runs down it.** It hangs from the steeple's foot like wax, runs, closes
under itself at the far pole and sets. When its time is up it runs back.

| Seconds | What |
|---|---|
| 0 to 6 | A point of light where nothing is. It moves down, and leaves the steeple behind it, tip first |
| 6 to 9 | The shaft drops out of the steeple's foot, two radii long, into nothing |
| 7 to 35 | The world runs down from the foot in long rounded drips, 10 or 12 of them ahead of the rest. The edge is as bright as the shaft; a tenth of a radius behind it the ground has gone dull and set. The lesser spires stand up as it passes them. Between the drips you see the shaft, and the stars on the other side |
| 28 to 40 | The ring spreads outward from the world. The outermost line comes last, and then starts to glow |
| 72 | The first breath |

- **It never starts mid-breath.** The fourth bell is the first second of this, and the world stays closed until the
  next.
- **Leaving, the steeple is dark.** Its candles are out. So the last light there is runs up it from the foot to the
  point, and goes out there.
- The edge is a height on the world's own axis against how much of it is laid (`wgLaid`), less the drips: three octaves
  of noise along the meridian alone, flattened at the top so that they end round. Nothing is simulated.

## The state on clients

`WGCathedralOrbitComponent` rides each map that draws the world: its pocket's, and the sector's while it is up. It holds
the body's place, which picks it out of the map's planets, the six chapels and how whole each is, how brightly the
outermost line glows (`Lamps`, 0 to 60), the alarm, Lamps Out, whether it is sung there and the bell is rung ([from its
sky](Sound.md#from-its-sky)), when the world came into that sky and when it goes, and between which times its steeple
burns down or lights again. `Home` marks the pocket's own.

- **Server:** `WGCathedralOrbitSystem` listens to the phase, the chapels and the alarm, counts the pews, and writes both
  maps' components. They are sent only when a value has changed.
- **Client:** `WGCathedralOrbitSystem.Feed` finds the component at the planet's place and sets the shader's inputs. For
  any other shader it returns at once.
- The fades (4 s for the bell, 2 s for a chapel) are the client's own, stepped in `FrameUpdate`.
- The bodies are sent to every client (`AddGlobalOverride`) and their maps go with them, so the state is known on the
  ground and on the hold map too.

The shader's inputs are listed at its top. Those that tell something are `wgBreath`, `wgOpen` and `wgTurn` (the breath,
how far it stands open, how far it has turned), `wgChapelsA` and `wgChapelsB` (three chapels each: 0 broken, 1 stands, 2
turned, less with parts gone), `wgPews` (how brightly the outermost line glows), `wgVillages` (how many of them are lit),
and `wgLaid` and `wgLeft` (how much of it is laid, how much of its time is left).

## Where it is drawn

`SetupPlanetShader` sets inputs once and keeps the shader, so each of the four places that draws one feeds it first:

| Place | File | What is different |
|---|---|---|
| The sky in space | `PlanetOverlay.Draw` | The world's own system draws it, and keeps it in view from far off |
| The hop into orbit | `WGPlanetApproachOverlay` | It builds a system from its prototype, which a world added mid-round isn't in. `WGPlanetHopSystem.Effects` says which world it is |
| The map's backdrop over a world | `ShuttleMapControl` | Its ring keeps still: one that moves behind the plot is in the way |
| The scan scope's small discs | `WGPlanetScopeSprites` | The planet's `reach`, 2.45 radii, leaves room for the steeple and the ring |

## The shader

`Resources/Textures/_WG/Cathedral/Shaders/cathedral_world.swsl`, prototype `WGCathedralWorld` in
`Resources/Prototypes/_WG/Cathedral/shaders.yml` with `parallaxFactor: 0.1` and `planetaryRadiusFactor: 5`. It includes
`shader_utils.swsl` and `planet_utils.swsl` for the parallax and the light, and draws the rest itself.

No ray marching. Each pixel is one straight ray against two half-spheres, their inside faces and one cut plane, and the
nearest hit is shaded. All lengths are in planet radii.

| Part | Values |
|---|---|
| View | From 0.40 rad above the equator |
| Halves | Upper centre at `0.108·open`, lower at `−0.037·open`: shut, the world is whole. The crust is 0.135 thick |
| The break | Ragged by three octaves of noise, 0.085, 0.034 and 0.014 deep. Both rims use the same noise, so it closes fit to fit |
| Cut face | The lower half's top, seen as a ring: strata, pale at the outside, lit from within at the inside |
| Hollow | Bare rock, lit from the axis, with a glow that is white in the middle and warm towards the sides, and haze in it |
| Steeple | 1.32 tall, half-width 0.047 falling to a point plus a flared foot; 8 faces, 9 stages with collars, two lancets to a face |
| Lesser spires | 60, tallest at the foot of the steeple, out to 0.6 rad from the pole. Those past the horizon are drawn before the world and the rest after it, or they would be cut off as they come round |
| Chapels | At latitude 0.60 rad, one every 60°: a lamp and its glow |
| Villages | Points of light from a grid in the ground, 62 cells to a radius, more of them in some places and near the chapels |
| Ring | One flat sheet from 1.13 to 1.54, fine lines of two widths with two gaps, clumped a little along the orbit. It is there all the time, a quarter brighter as the world stands open, and the bell lights it as it passes |
| Outermost line | 0.0024 wide at 1.66, grey, with a gold glow over it all the way round |
| Ground | Height from two 6-octave fields, steps climbing to the pole, cracks near the break. Relief from its slope |
| Cloud | One layer, warped, wound round the pole, thinner over the break, with a shadow on the ground |
| Shadows | Steeple on ground, ring on the lower half, cloud on ground, world on ring. All closed forms. The steeple's blurs and fades on its way out, or it passes for a road |

| Colour | Value |
|---|---|
| Ash, wine, bone, air (`WGPaletteCathedral` 1 to 4) | `#3C343C`, `#542A32`, `#B8AC99`, `#9987A8` |
| Its own light, at peace and under alarm | `(1, .90, .74)`, `(1.25, .13, .07)` |
| Villages, at peace and under alarm | `(1, .55, .22)`, `(1.2, .12, .06)` |
| A chapel standing, turned | `(1, .17, .09)`, `(1, .66, .24)` |

- **Light.** It comes from the star's bearing at a height of 0.18, not the shared 0.4: a lower sun gives the longer
  shadow. The look holds with the star at any of eight bearings, so it can rise anywhere. Only the star's hue is taken,
  at half strength, and not its brightness: a dim star would leave the world black.
- **Size.** `earthMass: 1.9` makes the disc 12 m across. Its ring is then 20 m across and the steeple's tip stands 13 m
  over the centre, which fits a normal view. It is about 190 pixels in radius at normal zoom, and reads well at that
  size.
- **Anything drawn below two pixels** shimmers as the world turns, so edges are softened by the size of a pixel
  (`wgPixel`).
- **The ring's own light.** The world's shadow crosses it with a soft edge, and its inner lines are lit warm by the break
  as the world opens.
- **Its colours are meant as they are seen,** and what a shader writes is light, which the screen brightens. They are
  turned into light in the last line (`zFromSrgb`). Without that the whole world is pale in the game and has no night.
- **Nothing is drawn past 2.5 radii.** The overlay goes over the whole viewport for every world, near or not.

## Numbers

| What | Value | Why |
|---|---|---|
| One breath | 72 s | Slow enough that you notice it only when you stay |
| Opening | 0.125 radii more than at rest | Twice that looked like a mouth |
| Cost | 1.9 ms | For a square of 1400 px on an RTX 4060 |

If it costs too much on a weak card: drop the cloud's shadow first.

## Edge cases

- **Two maps have it** while it is up. Both components are written together, and which of them draws it goes by `Rose`
  and `Goes`: a minute after it has come into the sector, or 40 s after it has sunk, it is in one sky only.
- **A client that joins mid-breath** gets the right pose, since it is a function of the clock.
- **The list of planets is rebuilt** at a rise and a sinking, and `PlanetOverlay` makes new shaders. `Feed` keeps
  nothing on the shader, so nothing is lost.
- **A Keystone's early end** moves `Leaves`, and the steeple's light drops at once. It is meant to be alarming.
- **A sector without a star system,** as that of a debug round, has no planets and draws none. While the Shard is up it
  has the bare one, `WGSystemBare`: a star too far off to be seen, for the light (`WgSystemOf`).
- **No plan yet** (the world has not been built): all six stand and the outermost line glows at a quarter, for the 30 Old
  in their seats.

## Tests

- `WGCathedralOrbitTest` (unit): wherever its star stands the steeple's shadow points to chapel n at stroke n, it
  turns a sixth of the way round to a breath and never jumps, from far off it stays in the view on its bearing and
  only gets smaller, the steeple comes first and the ring last, and nothing is left of it in a sky it has gone from.
- `CathedralRisingTest`: the sector has the body only while the world is up, and clients' charts follow.
- `CathedralSteepleTest`: the time that is left reaches the sky.
- On a real client: the sky, the hop in, the map backdrop, the scope, from the ground and back; a `Sandbox violation`
  grep; frame time beside Vallum's.

## Open

- Whether the lore ties this world to the Pyramid's. The Choir goes quiet around that one.

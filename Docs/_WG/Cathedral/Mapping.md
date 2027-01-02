# Mapping

How the Shard's buildings, villages, graveyards and crypts are drawn: the rules, with a number wherever there is one,
the pieces to build with, how the map files work, and what each building has to hold. [Look](Look.md) says what the
place is and why. The [floor plans](Floors.md) show what came out of it.

The first set of maps was drawn as plans and filled in afterwards. They held everything the systems needed and looked
like diagrams. This page is what those maps should have been drawn from.

## In short

1. **Judge one screen at a time,** of 21 by 15 tiles, which is what a player sees with the chat beside the view.
   Whatever part of a building that is, it should hold six kinds of floor, 28 things of 16 kinds, eight loose items,
   five lamps and a wall.
2. **Never put a wall more than 10 tiles from the line people walk.** Past that they are in the open and don't know it.
3. **Something new comes into view every 5 steps,** and never later than the ninth.
4. **Rooms are small.** 12 to 22 tiles. A hall is one screen, and a longer one is cut into bays.
5. **Furniture stands in sets,** on a third of the floor, and every seat belongs to something.
6. **A change of floor can be seen:** another brightness, and a trim along the edge.
7. **Light is where the meaning is.** Pairs of lamps beside a door, an altar, a stair. The middle of a room is dim.
8. **Walls do something every 4 tiles:** a stub, a window, a niche, a lamp.
9. **Every building has a level above it,** if only a roof with a parapet and somewhere to stand.
10. **No crosses.** Not on a thing, not as a carpet, not as the shape of a room, not as a gap between panels.

## What was wrong

Measured on 25 December 2026, with a window of 21 by 15 tiles set on every third indoor tile. Middle values.

| | Shard's church, first maps | Shard's chapels, first maps | Quiet places in Wolfgate | Busy stations in Wolfgate |
|---|---|---|---|---|
| Kinds of floor on a screen | 3 | 1 | 6 to 8 | 9 to 11 |
| Things on a screen | 28 | 9 to 40 | 28 | 38 to 56 |
| Kinds of thing | 4 | 3 to 6 | 16 to 18 | 22 to 36 |
| Loose items | 0 | 0 | 8 to 12 | 8 to 17 |
| Things on the walls | 0 | 0 | 2 to 6 | 8 to 10 |
| Lamps | 3 | 3 to 6 | 5 | 10 to 15 |
| Floor decals | 0 | 0 | 75 | 180 to 220 |
| Rooms in view | 2 | 1 to 2 | 4 | 3 to 7 |
| Walls and windows | 10 % | 10 to 22 % | 26 % and more | 29 to 46 % |

The quiet places are the Beacon, a garden retreat, and Lancelot, a ruin. They are the fair comparison for a church.

And on foot, from the door to the altar:

| | Chapel in Paragon | Keep's hall in Paragon | Shard's church, first maps |
|---|---|---|---|
| Width inside | 5 | 15, then 11 | 35 |
| Side walls in view from the middle | Both | Both | Neither |
| Longest wait for something new | 9 steps | 5 | 34 |
| Longest blank stretch of outside wall | 4 | 7 | 23 |
| Straight sides to every 10 tiles of outline | 4.9 | 3.1 | 2.8 |

## Where the rules come from

- **Paragon.** The map Archipelago, by Sigmasquad, made for Paragon Moon and ported to SS14. Its chapel, keep, tower,
  garrison, tavern, houses, crypts, gaol, harbour and hamlet were measured room by room: outline, spacing, what comes
  into view at each step. It is the best teacher for a building with storeys and for a walk toward something.
- **Wolfgate's own maps.** Caelestinus, Colossus, Camelot, Lancelot, the Lodge, the Lantern, the Beacon, Jianghui and
  the planetary hospital, with 18 upstream stations and 16 points of interest beside them, 43 maps in all. They teach
  how much is on a screen, how floors are edged, what a room holds, and how old and new sit together.
- **What is written down already:** the [art direction](../ArtDirection/README.md), the "Wolfgate Guidelines.md" at the
  root, the [mapper's guide for sites](../PlanetPois/MapperGuide.md), the plots of the planet cities
  ([README](../../../Content.Server/_WG/PlanetCities/README.md)), the [Coda sites](../CodaSites/DESIGN.md), the list
  behind the mapping mode's issue checker
  ([`WGMappingIssueCatalog.cs`](../../../Content.Shared/_WG/MappingMode/Issues/WGMappingIssueCatalog.cs)) and the list
  CI refuses ([`config.py`](../../../.github/mapchecker/config.py)).

Taken from both: the plan and the walk from Paragon, the density, trims and dressing from Wolfgate. Where they disagree
the Shard goes with Paragon on light and storeys and with Wolfgate on floors.

## The screen

Set a window of 21 by 15 anywhere indoors and count.

| On one screen | At least | The nave, chapels | Kitchen, workshop |
|---|---|---|---|
| Kinds of floor, 3 tiles or more of each | 6 | 6 to 8 | 6 to 8 |
| Things standing on the floor | 28 | 30 to 45 | 40 to 55 |
| Kinds of thing | 16 | 16 to 22 | 22 to 30 |
| Loose items | 8 | 8 to 12 | 12 to 17 |
| Things on the walls | 2 | 3 to 6 | 4 to 8 |
| Lamps, candles included | 5 | 6 to 12 | 5 to 8 |
| Decals | 75 | 90 to 180 | 90 to 180 |
| Rooms or bays | 3 | 3 to 4 | 3 to 5 |
| Walls and windows | 25 % | 25 to 35 % | 30 to 45 % |

A pew counts once for its left, middle and right parts together. People don't count: a crowd is not furniture, and at
the wrong end of the breath there is nobody there.

**The one screen that breaks this on purpose** is the round room under the crossing. It has one kind of floor, no lamp
and nothing in it.

## Plan

### The walk

1. Write one line first: who uses the building, what they do there, what a visitor sees last.
2. Put the last thing at the end of the axis. It comes into view 7 to 11 steps before you reach it, not at the door.
3. Three or four thresholds lie before the main room. The last one is a neck, 2 or 3 wide.
4. The way turns once, or one thing stands in it.
5. The room steps in toward its end.
6. Write down what is new at every step. More than 5 steps without anything wants a frame across the way, a change of
   floor, a side door with a light in it, a pair of lamps, a slab with a name.

### Sizes

| | Inside |
|---|---|
| Closet, cell, booth | 2 by 2 to 3 by 3 |
| Store, bedroom, office, vestry | 3 by 4 to 4 by 6 |
| Working room: kitchen, workshop, scriptorium | 5 by 7 to 7 by 9 |
| Hall | 8 by 8 to 11 by 15, one screen |
| Main room, across | 15 at the most, 19 with side aisles behind piers |
| Corridor | 2 for service, 3 for the public |

- **Draw on the module of four.** Rooms are 3, 7, 11 or 15 wide and walls are 1, so that stubs, windows, doors, lamps
  and piers fall on the same beat.
- **Nine rooms in ten are under 55 tiles.** A room over 60 needs a reason and something in its middle.
- **No bare square over 2 by 2 in a small room,** 3 by 3 in a hall. The nave's aisle and the space before an altar are
  the two exceptions.
- **A main room has four to seven ways out,** and each goes to a room somebody uses.
- **One hidden room to a large building,** 2 by 3, off a service way, without a lamp and with one odd thing in it.
- **Mirror the ceremony, leave the service crooked.** The nave matches left and right. The kitchen doesn't.

### Outline and walls

- **At least 3 straight sides to every 10 tiles of outline,** 4 for the church. Bays, buttresses, a round end, a yard in
  the crook of two wings.
- **No more than 4 tiles of outside wall without a window, a door or a buttress.** 7 on a shed.
- **A stub every 4 tiles on a long wall,** inside or out, with a window halfway between two of them.
- **Walls are one tile thick.** Depth comes from stubs, niches and piers, never from filling in.
- **Ribbed wall on stubs and on both sides of an opening,** plain wall between.
- **One wall for one use.** Change it when the use changes, not for variety.

| Wall | Where |
|---|---|
| Plate, with ribs | The church's nave and choir, the Belfry, the Organ Loft |
| Smooth plate | Offices, vestry, anything behind a door |
| Dressed stone | The chapter house, the Kennel's outside, the Charnel House |
| Old stone, with ribs | Under the ground, the Cells, the lowest course. Nobody on the Shard cut it |
| Hull | Cottages, the Slipway, the steeple, the torn chapel |
| Board | Partitions inside a cottage or a workshop |

### Doors and windows

- One leaf inside. Two or three side by side for the public, each pair between two stubs or two windows.
- Homes have one leaf. A gate 3 wide only across the great axis.
- **Leaded windows are two tiles wide or more,** never one: a single leaded tile shows four panes, and the bars between
  them are a cross. A window for one tile is a slit.
- Windows stand two or three together with one to three tiles of wall before the next, in line with what is inside: an
  altar, a table, the middle of a bay.
- Under every door lies another floor, or a trim across the step.

## Floors

| Floor | Looks like | Where |
|---|---|---|
| `Deck` | Ship's deck plate, the common floor | Naves, corridors |
| `Plate`, `PlatePale`, `PlateDark` | Riveted plate, three tones | Daises, under machines, walks past cells |
| `Planks`, `Boards`, `BoardsAlong` | Planking off cargo floors | Offices, galleries, under tables |
| `Cottage` | Ribbed plate worn flat | Cottages |
| `Grating`, `Grille` | Open grate, floor grille | Over a drop, down the middle of a corridor, drains |
| `Stone`, `Rough` | Slabs, rough slabs | Side aisles, crypts, pens |
| `Brick`, `Hex`, `Marble` | Laid patterns | One row, one niche, one step. Never a whole room |
| `Wash` | Small tile | Wash places, kitchens |
| `Runner` | A dark strip of blankets sewn end to end | Down an aisle, 1 wide in a room of 5, 3 wide from 7 up |
| `Step` | The edge of a dais | One row, at the front of a dais |
| `Roof` | Roof plate | Every storey's outside |

All start `WGFloorCathedral`. New ones need a line in `openTiles` of `world.yml`, or the ground's air won't pass over
them.

- **Two floors in a small room, four or five in one over 40 tiles.** One covers about three quarters.
- **Floors that touch differ in brightness by 40 of 255 or more, or a trim runs between them.** Lay the trim on the
  lighter of the two.
- **The next room has another main floor** three times out of four.
- **Tile variants come at random,** never all the first. The mapping mode does it by itself.
- **Loud patterns are one row or one patch.** Two different patterns never touch.

### Trims and wear

Trims are decals `WGCathedralTrim` and one of `Rivet`, `Stone`, `Line`, `Broken`, `Runner`, with `LineN`, `CornerNe`,
`InnerNe`, `EndN` or `Box` after it. `LineN` goes on the tile whose own north side meets the edge.

- **About 60 trims to 100 tiles.** Round daises, round holes and stairs, down both edges of a runner, along the foot of
  a wall where the floor changes there, across a step.
- **Rivet** in plate rooms, **Stone** in stone ones, **Line** (thin, at a third of its strength) where two like floors
  meet, **Runner** on the runner and nowhere else, **Broken** where a place is let go.
- No trim lies in the open middle of one floor.
- **Wear is in patches or all over, never both.** Patches: a fifth of the floor, by doors, round a stove, before an
  altar where people kneel. `DarkPackDecal7` to `24`, faint. Not the stations' `Dirt` decals; the Shard is swept.
- **One shadow under every north wall:** `DarkPackShadowLow`, at a little over half its strength.
- Broken tiles are 1 to 3 in a hundred, and none in the church itself.

## Furniture

- **Sets, not pieces.** A table with its chairs, its cups and the light on it. A bed with a chest, a rug and boots. A
  desk with a seat, a lamp, a sheet half written.
- **25 to 45 % of the floor.** A church is at the low end, a workshop at the high one.
- **Furniture lines the walls** and leaves the middle free, or stands in the middle and leaves the walls free.
- **Every seat faces something:** a table, a desk, a window, an altar.
- **Lay the tables.** At least half of all loose items are on tables and shelves, in groups with a cause: a meal, a
  game, a repair. One loose item to 12 tiles.
- **One thing on the walls to every 8 tiles of wall:** a clock, pegs, a notice, a coil, a name plate, a mirror. Nothing
  with words that can be read.
- **One rug to a set,** 2 to 6 tiles, with floor showing on two sides.
- **Always one more than there are people,** and one empty place to a view, without a light on it
  ([Look](Look.md#rows-and-gaps)).
- **Statues stand in a niche or a bay,** in pairs, on another floor.
- **One seat unlike the rest** in every room with rows of them.

| Set | What it is made of |
|---|---|
| Altar | Step across, rail with a gap, altar, a pair of candle stands, a pair of cabin seats, two drapes on the wall behind, the window over it |
| Desk | Desk, cabin seat, candle holder, sheets, a book, notice on the wall, a cabinet within reach |
| Kitchen | Stove, stone table, wooden shelves, casks, a sack, pots and a pan, a tub, a drain, a cloth |
| Wash place | Small tile, bath, basin, drying rack, a mirror, folded robes, a drain |
| Bed | Bunk or cot, chest, rug, boots, a cup, pegs |
| Refectory | Tables end to end, forms down both sides, bowls and cups one more than the forms hold, a jug, a loaf |
| Bench | Workbench, tools on it, stool, coil on the wall, a strip lamp, scrap under it |
| Remembering | A thing on a stand or a shelf, a name plate, a candle that is lit, one that is out |

## Light

- **One lamp to 12 tiles where people live, one to 15 to 20 in a church,** never fewer than one to 35, and no floor more
  than 4 tiles from a light. The crypts are the exception ([Crypts](Crypts.md)).
- **Pairs beside what matters:** a door, an altar, a stair, a coffin. The strongest light is at the altar.
- **At the walls and in the corners, 3 to 6 apart.** The middle stays dim.
- **One family of lamp to a building.** Bulkhead lamps in the church, strip lamps where ships were left whole, candles
  everywhere. No more than three or four kinds on a screen.
- **A light within 3 tiles of every door.**
- **Seven fittings in a hundred are dead,** nearly all of them in service rooms.
- Lamps are `#D8A86A`. A white lamp drawn in for its looks spoils [what white is kept for](Laws.md#white-light).
- **Each storey has its own light.** A chandelier hung on the level above lights nothing below.

## Old and new

The art direction asks for old, heavy, repairable equipment with newer pieces fitted on top. On the Shard the old layer
is the ships, and what is fitted on top of them is hand work: timber, cloth, wax, rope.

- **Decide which a piece is before it is drawn.** A console is old. The candle on it is new. A pew is a shuttle bench
  with the belts cut off.
- **Show the join.** Brackets, welds, patches of another plate, a cable that ends at a wall.
- **Nothing is squalid.** Worn, mended and tidy. Dust belongs to places nobody is in charge of: the torn chapel, dead
  villages, the far crypts.
- **Colours keep to the two palettes** in [Look](Look.md#the-two-palettes). No terracotta, no white tile, no fluted
  columns.

## Storeys

- **The level above covers three quarters of the building,** and the one above that half. The rest is roof with a
  parapet and something on it: vents, a hatch, a stove's pipe, a ridge.
- **Leave a well over the main room,** with a rail and a gallery 1 or 2 wide. You look down through it. You can't look
  up through it without the look-up action, and a lamp above doesn't shine through it.
- **Stairs stand over stairs.** 1 wide inside, 2 for a crypt.
- **Cap every stub.** A buttress has a gargoyle, a slab or a mast on it.
- **A floor above is a roof below.** A well needs a roof somewhere over it, or it rains in the nave.

## Out of doors

The roads and the ground are the planner's ([Land](Land.md)). What is drawn is what stands on them.

**Villages.** 45 by 45, the way in from the south, the well in the middle.

- No two houses alike, from 4 by 4 to 7 by 5, 1 to 10 tiles apart, none in line with its neighbour.
- Two to four things in a house, against the walls, and the middle clear. One window or none.
- A square of no regular shape and three grounds. One work place out of doors for every two or three homes.
- Dug beds 3 by 1, a fence with gaps in it, no gates.
- One light in the whole village, and it is not in a window.

**Graveyards.** Plots of 7 by 5 to 9 by 7, one tile in five a grave.

- Rows along the edges of a plot, straight, with the spacing uneven. Another order only where it is what the place is
  about: rows that bend round a tree, or rows that are all the same.
- Wall on three sides and railing toward the road.
- Every kind of headstone. Three graves open with the spade beside them.
- One path 1 wide to one figure, and the only light at its foot. It turns, and where it parts it parts in two.

**Crypts.** Wall and rock fill half the screen.

- The way changes its width every 4 tiles: 2, 4, 2, 6.
- Burial rooms are 3 by 3 in facing pairs, a coffin at the far wall, nothing else.
- A cell and a vault each have one thing in them that no other has.

## The kit

Everything starts `WGCathedral`. Turns are quarters anticlockwise from facing south: 0 south, 1 east, 2 north, 3 west.

| | Pieces |
|---|---|
| Walls | `StoneWall` (plate), `WallRib`, `WallSmooth`, `WallDressed`, `WallOld`, `WallOldRib`, `WallBoard`, `HullWall`. The same that can't be broken, for the church and the steeple: `ChurchWall`, `ChurchRib`, `ChurchSmooth`, `ChurchDressed`, `ChurchOld`, `SteepleWall` |
| Piers | `Pier`, `PierRib`, `PierDressed`, two by two |
| Windows | `Window`, `WindowSmooth`, `WindowDressed`, `HullWindow`, their `Church` kinds, `SteepleWindow`, `WindowBroken` (one to a building), `Louvre`, `Slit`, `ChurchSlit` |
| Frames | `Frame`, `LowWall` (parapets), `FramePost`, and `Mooring`, the ring a belt is made fast to |
| Doors | `Hatch` (the usual one), `HeavyDoor`, `StrongDoor`, `Door` (stone), `HullDoor` (cottages), `Curtain`, `BarGate`, `BarDoor`, `Portcullis`, `GreatDoorWest` and `East`, `TollDoor`, `FloorHatch` |
| Rails | `Rail`, `RailPost`, `Bars`, `Steps` with `StepsLeft`, `Middle` and `Right`, `Stairs` |
| Lamps | `WallTorch` (bulkhead), `StripLamp`, `Chandelier`, `Candle`, `FloorCandles`, `CandleHolder`, `Candlestick`, `CandleStand`, `Stove`. Most have a dead kind: `WallTorchDead`, `CandleOut` |
| On a wall | `Clock`, `Mirror`, `Notice`, `Pegs`, `WallCoil`, `WallChain`, `WallRope`, `NamePanel`, `Niche`, `Drape`, `LongCloth`, `BellRope` |
| Seats | `Bench` (stone), `BenchWoodLeft`, `BenchWood`, `BenchWoodRight`, `OldBench` and `CabinBench` in the same three, `Form`, `Chair`, `CabinSeat`, `CabinSeatDark`, `Stool`, `SeatFallen` |
| Pews, which count | `Pew` (wood), `PewOld`, `PewCabin`, each with `Left` and `Right`. `PewKept` and its kin on the aisle are the ones that are asked about |
| Tables, beds | `Table`, `TableStone`, `Desk`, `ChapterTable`, `Drawers`, `Cot`, `CotWool`, `Bunk`, `Bedroll`, `Blanket`, `Rug` |
| Storage | `Shelves`, `ShelvesWood`, `Bookcase`, `Cabinet`, `Pigeonholes`, `RobeRack`, `ShipCrate`, `Chest`, `Wardrobe`, `SuitLocker`, `Cask`, `Drum`, `Sack`, `CandleCrate`, `Globe` |
| The dead | `Bier`, `Coffin`, `Urn`, `Sarcophagus`, `SarcophagusOpen`, `TombLid`, `Drawer`, `NamePlate`, `Helmet` |
| Church | `Altar` with `AltarLeft` and `AltarRight`, `AltarSide`, `ChapelAltar`, `Font`, `Pulpit`, `Lectern`, `Booth`, `ReliquaryCase` with `CaseGlass`, `Gargoyle`, `KnightStatueLeft` and `Right`, `SuitStand` |
| Trades | `Anvil`, `Hoist`, `Timber`, `CutStone`, `Cart`, `Ladder`, `Tool` and its name, `Scaffolding`, `Tub`, `Basin`, `Bath`, `Drain`, `DryRack`, `Straw`, `Cage` |
| Small | `Sheet`, `PaperStack`, `Scroll`, `Book`, `Bowl`, `Cup`, `Pot`, `Kettle`, `Pan`, `Loaf`, `Jug`, `FoldedRobe`, `ShoePair`, `Coil`, `Recorder`, `Rubble`, `Grit`, `Scrap`, `GlassBits` |
| Roof | `RoofVent`, `RoofHatch`, `StovePipe`, `Mast`, `WindPipe` with `Corner`, `Joint` and `End` |
| Ship | `ShipNozzle`, `ShipConsole`, `Conduit`, and one freighter in 82 pieces, `Ship00x05` at the bow |

**How they stand**

- **What hangs on a wall is put on the floor tile before it,** turned away from the wall: 0 under a north wall, 1 beside
  a west one, 2 above a south one, 3 beside an east one. `Drape` alone goes on the wall's own tile, and only on a north
  wall.
- **A rail lies along the side it is turned to.** Two on a tile make a corner.
- **Two tiles wide, standing on the western one:** `Desk`, `Sarcophagus`, `Booth`, `Slate`, `PipeRank`. A
  tomb turned east lies north to south and stands on the southern tile.
- **Three wide, standing on the middle one:** `Throat`, `PartThroat`, `ChapterTable`.
- **Benches and pews have a left and a right end, named as you see them from the front.** `Left` is the west end of a
  row that faces south, the south end of one that faces east, the east end of one that faces north and the north end of
  one that faces west. Every row in the church faces north, so its `Left` is in the east. An end on the wrong side shows
  as two arm rests back to back.
- **What is drawn over more than its own tile turns with the ground** (`noRot: false`): the freighter, a booth, a desk,
  a rug. A player's view snaps to the nearest quarter when they step off a ship, so all four sides of a building are
  seen. What stays upright on the screen while the ground turns under it comes apart.
- **What stands on one tile stays upright** and has four pictures if its sides differ: seats, the altar, the lamps.
- **Never turned in a map file:** cots, bunks, bedrolls, `ShipCrate`. The game refuses to load the map.
- **`HullDoor` and the great doors' leaves have a side.** `GreatDoorWest` stands on the west.

**Looks that differ as they are sung** carry `WGTwofold`, and every lamp and window carries `WGFeastLight`. A new one
needs both ([Sight](Sight.md), [Feasts](Feasts.md)).

## How a building becomes a map

- **One file to a storey,** in `Resources/Maps/_WG/Cathedral`, saved as a grid before map init. Tile 0,0 is the
  building's middle and the door is to the south. The files are named in `World/buildings.yml`, lowest first, five at
  most. A roof is a storey.
- **Boxes are odd by odd:** church 61 by 97, chapels 25 by 25, torn chapel 17 by 17, villages 45 by 45, yards 37 by 29,
  33 by 33 and 41 by 27, vaults 11 by 11, crypt rooms 9 by 7. Nothing stands outside the box or where there is no tile.
- **Air shows through.** Where a storey has no tile you see the one below. On the ground it is the close or the yard,
  and only the tile named as `stair` is a real hole. Nothing fixed stands on that tile or on the one it comes out on.
- **What the systems look for is marked in the map,** on prototypes that carry `WGCathedralPost` or on the invisible
  `WGCathedralPost…` markers: where the Precentor and the keepers stand, stations, portraits, captives, the bell.
- **The church and the chapels are never turned.** Villages, yards, vaults and crypt rooms are, by quarters, so that
  they face their road. Nothing in them may have one right way round unless it has four pictures.
- **`walks` and `homes`** of a village say where a pilgrim can go: boxes of clear floor from the gate to every home, and
  the tiles where the way ends.
- **People are never saved in a map.** Mark where they stand.
- **No tile outside the four docking doors** of the steeple.

The rest is in the module's [README](../../../Content.Server/_WG/Cathedral/README.md) and in
`CathedralMapTest`, which loads every file and says what is wrong with it.

## The buildings

What each one is for, and what the systems need of it. Everything else is the mapper's.

### The church

Who: everybody. What for: to sing. What you see last: the altar, with the Precentor before it. 61 by 97.

- **The road, the porch, the Toll.** Two pairs of great doors and three Toll doors between porch and nave. The Toll's
  bier stands in the porch, 24 pigeonholes along its west side, a slate with the count, a portrait on the wall that is
  seen from the door.
- **Nave,** 19 wide inside: aisle 3, pews, a side aisle behind them under the windows. Twelve rows in three bays, each
  bay with the seats of another ship, the oldest in front. Between the bays a ship's frame stands across the nave on
  four piers and leaves the aisle as a neck. 120 seats, 60 on either side, and 24 kept ones on the aisle.
- **Choir** under the steeple: stalls face each other between four piers, the well is open to the decks above, the
  Precentor stands at (0, 8) and the pulpit at (-2, 5), eight singing pipes, twelve candles round like the hours. The
  stair to the steeple is in the north-east pier, its door at (4, 16).
- **Sanctuary,** stepping in twice to the altar at (0, 27) under a window five wide.
- **West side:** Scriptorium, confessionals, refectory, kitchen, the Chapel of Ships, shaped like a hull with its bow to
  the west. **East side:** Wall of Names, infirmary, dormitory, the cloister round its garth, the Font, the stair to the
  crypts at (21, 4). **North:** Vestry, Reliquary, Chapter House.
- **Kept clear:** two tiles round (0, 0); the aisle from the porch to the rail; the nine tiles under the well, which
  have no roof.

### The six chapels

25 by 25, three doors side by side at the south and floor straight on from them, an altar to the north with clear floor
on the side toward the middle, two portraits on the wall either side of the door, a stair to the crypts and a door that
only stands there as it is sung, both in a small room behind an ordinary one. Three ways out. Each is another plan.

The two statues stand on (-2, -8) and (2, -8), three rows in from the door. A row nearer and the leaves of the door hide
them. Whatever is behind them opens five wide, so that they are seen from the hall as well.

| Chapel | The plan | What the systems need |
|---|---|---|
| Belfry | Three bays in a row and a tower over the middle one. The bell hangs in a shaft through both upper floors, over nine swept tiles | 3 chains two storeys up, a ringer one up, the bell marked two tiles west of the shaft's middle, one tile of grating out over the shaft to reach it from, stairs at (4, 1) and (-4, -1) |
| Kennel | A yard open to the sky with a cloister round it, pens on both sides, the altar across it | 4 gates, the only way into each pen, a station before each, the houndmaster in the middle |
| Slipway | A shed with a ship in it, in three lengths, open from the door. The altar is in a room of its own to the right | 3 cradles of two to four pieces each, half on either side of a length |
| Organ Loft | A concert hall and the machine room behind it | 5 pipes numbered from the west in the wall between hall and bellows, the third the throat, two keepers |
| Charnel House | Eight small rooms round one bright one, a bay to each bier | 6 biers in two rows, a station beside each, the washer at (0, 0) |
| Cells | A street with a gatehouse | 4 bolts, each along three doors, 12 stations before the doors, 12 captives behind them, the turnkey at (0, 2) |

### The steeple

Four decks round (0, 11) over the choir, a ship standing on her tail. Every deck is as wide as the one above it or
wider, the stairs stand over one another, the well goes up three decks and stops. Hull walls and her own glass outside.
Her floor was the east wall, and it is furnished: nine bunks on end, lockers and consoles on their sides, the lamps all
on the west.

### The torn chapel

17 by 17, no roof, no lamps, floor candles only. Benches, not pews. The doorway is in the north wall, one tile off the
middle, and three marks on the floor lead to it.

### Villages, graveyards, vaults, crypt rooms

Rules under [Out of doors](#out-of-doors). Every one of them is turned to face its road, so each has been drawn to stand
any way round. In each, one thing happened, and nobody says what.

| Place | Who | What you see last |
|---|---|---|
| Village 1, seven houses | Households that ate together | A long table laid out of doors, with the only light in the village before the empty place at its head |
| Village 2, six houses | People who were going somewhere together | Loaded carts along the road, a lamp still lit on the last, and pale floor in every house where something stood |
| Village 3, seven houses | People who took off their shoes | Shoes at every door, as many as lived there, one door barred from outside, and five headstones cut and waiting |
| Graveyard 1, 37 by 29 | Those who were brought home from the sea | Eleven plots, a family to each, and a knight at the end of the path |
| Graveyard 2, 33 by 33 | One ship's crew, lost together | A dead tree, and seven rows that bend round it |
| Graveyard 3, 41 by 27 | Those nobody could name | The same stone at the same distance, over and over, and an empty suit on guard beside three open graves |
| Vault 1 | Under the knight | A helmet left on a lid |
| Vault 2 | Under the tree: the captain, and the crew in the wall | A ship's seat drawn up to the lid, facing it |
| Vault 3 | Under the suit: urns, on shelves and on the floor | A stool, a slate and a chisel. Somebody was going to try |
| Crypt room 1 | Two who were buried apart | A pair of boots before one of the lids |
| Crypt room 2 | Where lids were cut | A slate with no name on it, and the tools beside it |
| Crypt room 3 | Where somebody has been sleeping | A bed, a loaf, and a mirror on the wall |

- In every village one or two houses are shut for good. In the others a way goes from the well to the door and two tiles
  in, and that is where whoever lives there stops.
- The stair of a graveyard stands under a stone roof of its own, three by three and open to the west. The path to it
  leaves the main one, and never crosses it.
- Each vault is two thirds wall. The nine tiles round the foot of its stair are clear, and the rooms open off them at
  different heights, so that no two openings face each other.
- Weeds, trees and stones grow at the edges and stop two tiles short of a way. No tree stands where it would hide a
  bench or a stone.
- A garden bed is `WGFloorCathedralAsh`: ash as it is, barley as it is sung. `WGFloorCathedralGrave` is for graves
  beside the roads only, because the client stands a stone on every tile of it. The graves of a yard are
  `WGFloorCathedralYardGrave`.
- The paving round a well is a square of 5 with a corner or two gone. A round patch under 7 across is a cross once grass
  lies about it.

## Never

- **A cross.** The coffin, the organ and the chapel sign of the game all carry one. So does a hatch of four panels, a
  single leaded window, a carpet that crosses another, a rail with a post through it, and a floor with four equal arms.
  Look at the gaps as well as at the things.
- **A sign of any real faith or of any fork's gods,** which rules out most altars, every chapel vending machine and the
  random altar spawner.
- **Two points of light side by side.** That is an open eye.
- **`HalfTileOverlayGreyscale` and `tile_diagonal` decals.** They may not be used commercially. The `ShiptestTile` and
  `Greyscale` ones look the same.
- **Words** on the floor or the walls, but for scraps of ships' names.
- **Anything on the list CI refuses.** The checker only reads game maps, so nobody will say it for these files.

## Before a map is done

- [ ] The screen: count three of them, one in the middle, one in a corner, one in a back room.
- [ ] The walk: write down what is new at every step from the door to the last thing.
- [ ] Every room: whose is it, what did they do there last, what is one more than it needs to be.
- [ ] Look for crosses, in the plan too.
- [ ] Look at it as it is lit, standing on the floor, and not only from above.
- [ ] Look at it as it is sung.
- [ ] Every storey, the roof as well.
- [ ] `CathedralMapTest`, `CathedralWorldTest` and `CathedralChapelTest` pass.
- [ ] Write down what the building taught.

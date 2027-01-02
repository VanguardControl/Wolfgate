# The Monolithian Shard

The Cathedral is a world, and the world is called the **Monolithian Shard** (**Decided**): a piece of the Monolith, as a
fragment is, but larger and worse. It is a land of graveyards, dead villages and pilgrim roads round one great church.
It is the Choir's home. It lies behind a rift deep in the Coda, and now and then it rises into the sector for a while
and sinks back. The Choir come and go as they please. Everyone else has to wait for it to rise, or get aboard a Choir
ship.

It is the quietest place in the Coda, and what is wrong with it is that everything on it agrees. The wind goes out and
comes in like a breath. On one bell in every 72 seconds everyone stops where they are. They walk with their eyes shut,
and if you shut yours you see what they see. Somebody has kept a place for you, and there is a name on it.

It takes the place of the Cathedral station, whose map is gone. The systems written for the station have moved to the
world ([What carries over](#what-carries-over)). All of it is built. [Plan](Plan.md) says how it fits together.

This page is the overview. Each part has a document of its own with the code it hooks into, its numbers, its edge cases
and its tests ([The documents](#the-documents)). Where the two differ, the part's document is right.

**Decided** marks what the project lead has settled. Everything else can still be changed, and every number is there to
be tuned in the prototypes. Drift, the bands and the anchors are explained in `Docs/_WG/Lattice/DESIGN.md`.

## In short

- **Decided:** it is the Choir's base, behind its own rift, from the start of the round.
- **Decided:** only a ship with a Choir member at the helm can go in by the rift. Any ship can leave by it.
- **Decided:** now and then, and very rarely, a crash start comes down on it ([World](World.md#castaways)).
- **Decided:** it rises into the sector from time to time, as a Monolith fragment does, then goes back.
- **Decided:** whoever is on it when it sinks goes with it. The rift is their way home.
- **Decided:** it punishes haste and violence, and it is still a thing the whole sector can fight.
- **Decided:** its people run it, on Numob. Stop the person and what they do stops.
- **Decided:** there is no final battle and no way to finish it for good. There is no gravedigger.
- **Decided:** the dead can come back here, as pilgrims or as the Choir's.
- **Decided:** nobody who accepts the song on this world turns Remade. They only join.
- **Decided:** a dead Choir member never turns Remade. The song gets them up again: badly hurt, or whole on this world.
- **Decided:** the pews in the great church are the score. How full they are is how strong the world is.
- **Decided:** each rising keeps a feast, one rule that changes the whole visit.
- **Decided:** from orbit it is the Spire: a dead world with one steeple at its pole, that opens and closes once in 72
  seconds. Its lamps, its ring and its light show how the fight stands.
- **Decided:** its steeple burns down as its time runs out, it arrives steeple first, and its ring can be seen from
  anywhere in the sector while it is up.

## What is wrong with it

In the Coda nothing agrees. Here everything does, and that is worse. It is never random, never sudden and never loud,
and whoever pays attention can say what will happen next. Eight laws hold on the ground
([Laws](Laws.md)). **Decided:** all eight stay.

1. **It breathes.** Wind, light, headstones and shadows, once in 72 seconds, in time with what is seen from orbit.
2. **On the stroke everyone stands still.** Four seconds. Whoever moves is noticed.
3. **They walk with their eyes shut.** Shut yours, and there is another country in the same place ([Sight](Sight.md)).
4. **There is always a place kept,** and it has a name on it.
5. **There is a part where you join in.** It is the best disguise there is, and it is how people are lost.
6. **What is done here is done again,** a breath later, on the far side of the church.
7. **Whoever runs begins again.**
8. **Nothing happens by itself.** Each law has a keeper at one of the six chapels. Stop the keeper and it stops.

A crew that came to fight can ignore every one of them and still fight. A crew that has learnt them can use them.

**It keeps two clocks, and both can be read by anyone.** The breath is the short one, 72 seconds. The long one is the
shadow of the steeple, which goes round the land like a clock's hand in six breaths, 7 minutes 12, and lies across one
of the chapels at every stroke. Every lamp on the roads points to where it is. Everything that is timed here is timed by
it ([Laws](Laws.md#the-hand)). It is also the only dark in the open ground before the church.

## The documents

| Document | What is in it |
|---|---|
| [Plan](Plan.md) | Names, folders, shared code, performance, tests. Read it first |
| [Visit](Visit.md) | What it should be like: six visits, minute by minute |
| [Laws](Laws.md) | What is wrong with the place. Everything else follows it |
| [Sight](Sight.md) | The world as it is and as it is sung |
| [Look](Look.md) | How it is drawn, and out of what |
| [Sound](Sound.md) | The one song, the breath, the bell |
| [Voices](Voices.md) | Every line anybody says |
| [World](World.md) | Ground, sky, light, the edge that isn't one, crypts |
| [Orbit](Orbit.md) | The look from orbit: the Spire, its breath, and the state of the fight shown on it |
| [Rift](Rift.md) | The gate, who may enter, leaving |
| [Rising](Rising.md) | The clock, where it rises, one world with two bodies, warnings |
| [Land](Land.md) | The planner: roads, chapels, villages, graveyards, passages, where to hide |
| [Crypts](Crypts.md) | What is kept under the roads |
| [Church](Church.md) | The building and how it is placed |
| [Steeple](Steeple.md) | What stands over it, who walks down it, and how long is left |
| [Floors](Floors.md) | Every plan, tile by tile: the church, the chapels, the steeple, the torn chapel, the One Room |
| [Mapping](Mapping.md) | How every building is drawn, the rules it is checked by, and the kit it is drawn from |
| [Rooms](Rooms.md) | Toll, Penitent's Way, Font, Vestry, Chapter House, Chapel of Ships, Reliquary, the torn chapel |
| [People](People.md) | Pilgrims, keepers, beadles, hounds, watchers, the Precentor, dissenters, processions, the garrison |
| [What you bring](Brought.md) | What the world makes of a torch, a guitar, a voice and a dog |
| [News](News.md) | Ears and eyes, suspicion, the challenge, how word travels, blood |
| [Faces](Faces.md) | Portraits of those who did it harm |
| [Chapels](Chapels.md) | The six powers, breaking, turning, mending, prisoners |
| [Pews](Pews.md) | The score |
| [Feasts](Feasts.md) | The seven feasts |
| [Choir](Choir.md) | Getting up again, orders, pulpit, sermon, raids |
| [Returned](Returned.md) | Dead players as pilgrims or Choir |
| [Procession](Procession.md) | The Sultan's hymn, carried in |
| [Strange](Strange.md) | Long Road, Field of Candles, Mirror Dock, the wells, the One Room, who walks beside you, the Wrong Station, the Convoy, the Cartographer |
| [Relics](Relics.md) | Eight things worth taking, and what they cost |
| [Contracts](Contracts.md) | Work posted before it rises |
| [Memory](Memory.md) | What carries over to the next round |

## Under and up

| | Under | Up |
|---|---|---|
| Where it is | A pocket of its own, behind the rift | The sector map, as one more planet |
| Who can come | Choir ships, by the rift | Anyone, by orbit like any world. The rift still works |
| Who can leave | Anyone, by the rift, into the deep Coda | Anyone, from orbit into the sector |
| On foot | The torn chapel leaves you at Lantern Post | The same |
| What the Choir does | Rebuilds, holds prisoners, readies ships | Raids the sector, defends the chapels |

It is the same world either way. What is broken, looted or left there is still so the next time it rises.

### The rift

- One rift, 100 to 118 km out, at least 20 km from any Rest and 5 km from any grid. It is built from the Rests module's
  rifts, without their toll of exotic matter.
- **Decided:** it looks at who is flying. A Choir player at the helm opens it, and so does the crew of one of the
  Choir's own ships. A stolen Choir hull flown by anyone else is turned away.
- Whoever else is aboard is carried in too, and so is anything docked. That is the way in for a stowaway, a prisoner, or
  a crew holding a Choir pilot at gunpoint.
- Going out it asks nothing, and leaves a ship 300 to 450 m from the rift, over 100 km from home with no jump drive.

### When it rises

- Not in the first 60 minutes. A round lasts six hours, which makes three rises, or four as anchors fall. After the
  first, 75 minutes after it last sank, and 8 minutes sooner for each primary anchor that has fallen.
- It stays 30 minutes, and 5 longer for each fallen anchor. With all six down it stays an hour and is gone for 27
  minutes. Full pews add up to 10 more. A greater Monolith fragment stays 45.
- **Each rising keeps a feast,** named in the warning: Silence, Lamps Out, Masks, Open Graves, Ashes, Alms or Names.
  None comes twice until all have been kept.
- **Warning:** four bells, one to a breath, on every station at once. The lights dip, pets turn to face the same way,
  and a voice on the common channel asks a question and waits. Another five minutes' warning comes before it sinks.
- **It sinks** when its time is up, or early if a Keystone raises a fallen anchor while it is there.

### Where it rises

The Choir can choose the spot in the Chapter House. If they haven't, it rises as near as it can to where the most people
have died this round: the place with the most deaths within 3 km. A death on a planet counts at that planet's place in
the sector, and a relic taken from the world counts as two. With no deaths, any clear spot will do.

**Decided:** it never rises on a planet, or close to the Lattice or a station. A spot has to pass every one of these:

| Keep clear of | By | Why that much |
|---|---|---|
| The Lattice | 20 km from the sector's centre | 17 km from every primary anchor. A fixed distance, so it holds after anchors fall |
| Planets | 6 km from any other world | Each world's orbit reaches 2 km. The sector's own worlds all lie within 14.5 km of the centre |
| Stations and points of interest | 5 km from each | The clearance a Rest keeps. Some stations stand as far out as 27 km, so distance from the centre isn't enough |
| Crewed ships | 2 km | Nobody finds themselves in its orbit by accident |

It also stays within 34 km of the centre, where jump drives still work, so crews can reach it in time.

The spot is checked when the warning goes out and again as it rises. If something has moved in, it takes the next
nearest clear spot. If there is none it does not rise, and the rules are never relaxed to fit it in. A station that
arrives mid-shift has to keep clear of it in turn.

## The land

A circle 320 tiles in radius, the size of Merak. At a sprint that is a little over a minute from edge to church, so what
fills the walk is people to get past, not distance. It has no edge: walk out far enough and you are walking in.

- **Six roads** run in from the edge, one for each primary anchor, each lined with graves and passing a chapel about two
  thirds of the way out. They are in opposite pairs. Processions come in by one and leave by the other, off the end of
  it, and are coming in again where they began. They never turn round.
- **The edge** is dead forest and open fields where ships can land.
- **Between the roads** are dead villages, walled graveyards and the marsh. Headstones carry names from the Wall.
- **The church** stands where the roads meet, on open ground, so nobody reaches it unseen except below or in a crowd.
- **The open ground isn't empty.** Pairs of hollows are worn into it, the size of feet, in rows, all pointing at the
  church: one pair for every name on the Wall. Shut your eyes and somebody is standing in each
  ([Land](Land.md#the-close)).
- **The steeple** goes up from it through the clouds into orbit, five decks, and every one of them lies on its side. It
  is a ship, whole, standing on her tail. Nobody says so.
- **The crypts** are the world's cavern level. A passage runs from under each chapel to under the church. They are lined
  with the voice recorders of every ship that was cut up, all talking, no two agreeing. It is the one place where a crew
  can speak without being heard, except on the stroke, when they all stop.
- **Light and weather:** always dusk, under low cloud, with drifting ash. The road lamps are most of the light.
- **Music:** one piece, in time with the breath and at the same bar for everyone, sung by more voices the nearer you are
  to the church. One voice is missing from it, and it is yours ([Sound](Sound.md)).

### Ways into the church

1. Pay the Toll at the great doors: a body on the bier, or a living volunteer who stands on it and takes the Drift.
2. The Penitent's Way: visit every chapel on foot, without running, and the doors open.
3. Walk in with the procession, in a robe from the Vestry.
4. Come up through the crypts.
5. Come down the steeple from orbit, if a Choir member's hand opens the door at the top. It opens outward to anyone, so
   it is also a way out.

Inside, the congregation sleeps while the hymn plays. Noise opens their eyes, and too much makes them stand. When your
part in the song comes round, all of them turn their heads to you, still asleep, and wait for you to sing it.

## The people

Nothing on the world runs by itself. The bell rings because someone climbs the tower and rings it.

| Who | What they do | If they are stopped |
|---|---|---|
| Pilgrims | Walk the roads with their eyes shut, alone, in twos and in procession, each by a [timetable](People.md#the-timetable) that comes round every seven minutes. Kneel at the chapels, sleep in the villages | Fewer ears on the roads, and an empty place where each of them would have been |
| Bell-ringer | Rings the stroke at the end of every breath, and the alarm when word reaches the Belfry | No alarm, and nobody stops |
| Blowers | Work the bellows of the organ | No wind, nothing is heard twice, no Drift from being here |
| Washer | Washes the dead | The stones stay in the ground and it is dark |
| Turnkey | Tries every door in the Cells | Roads and doors go where they should |
| Shipwright | Refits lost ships | The Mirror Dock is bare |
| Chandler | Walks down the steeple putting out its candles. The world sinks at the last one | It stays up longer, by a quarter of an hour at most |
| Lamplighter | Comes along where lamps are out, and lights them again | The road stays dark. Patrols don't go in, and Remade come up |
| Houndmaster | Follows blood with a pack, and keeps the names | The hounds hunt alone, and nobody knows what to call you |
| Beadles | Patrol the lit roads in squads with their eyes open, ask who walks, and answer calls | Nobody comes |
| Watchers | Statues that walk only while everyone else stands still | They stand where they are |
| Masons | Mend the church and rebuild broken chapels while the world is under | What is broken stays broken |
| Precentor | Conducts the congregation from the choir, a hand to each side. A boss that gives one hand at a stroke, for blows or for a hum on your turn | The congregation fights as a crowd, not as one |
| Dissenters | A few pilgrims who want to leave. They hide people in the crypts and know the way | Nobody helps you |

A dissenter brought home alive pays, and tells the crew one true thing about the world: when it comes up or sinks, where
it rises next, or which feast it keeps then.

The dead lie where they fell. If the Charnel House stands they rise there. The Shard's own are gone [after a
while](People.md#what-is-left-of-them-goes), and nobody sees them go.

### Players who died

**Decided:** a dead player may come back on the world, if they choose to, as a pilgrim or as one of the Choir.

- **A pilgrim** walks the roads in a robe with a candle, and nobody on the world looks at them twice. Whom they help is
  up to them: they can hide a crew, lead it to a prisoner, or run to the Belfry. They may leave with a crew, as a
  dissenter can.
- **One of the Choir** joins outright, with the Choir's briefing, and counts towards the Choir's limit.
- Either comes back as someone new, under a new name. Their old body is left as it was, and if it is revived they can go
  back to it as any ghost can.
- One who dies again can return after ten minutes.

### How news travels

No one knows what they haven't seen, heard or been told, and pilgrims carry no radio.

1. A pilgrim hears something wrong. Their eyes open: two points of light in a hood. That is the first warning.
2. If what they then see is what they feared, they point, and those beside them know.
3. One runs for the nearest beadle, or for the Belfry. Stopped on the way, the news stops with them.
4. If the bell-ringer hears, the bell tells the whole world where you are.

### Haste and violence

| What you do | What it costs |
|---|---|
| Walk in the procession, or anywhere barefoot in a pilgrim's robe | Nothing |
| Walk, and say nothing | Pilgrims don't notice you at all. Beadles do, but not in the time it takes to pass one |
| Have a gun in your hand | One patrol is enough |
| Talk aloud | Heard at 8 tiles. A word is let pass, a conversation isn't. It is said again a breath later somewhere else |
| Stand still | Eyes that have opened shut again. It always helps |
| Move while the bell sounds | The eyes of everyone near open |
| Run | Heard at 10 tiles, and every pair of eyes in them opens |
| Bleed | A trail the hounds follow |
| Shoot | Everyone in earshot knows where, and beadles come |
| Blast, burn, or land a ship by a road | Beadles come from the next roads too |

**There is one garrison.** The world doesn't conjure more defenders the louder you are. It sends the ones it has to the
loudest place, and fills the ranks again only while it is under, or if [a crowd](People.md#a-crowd) has come. One loud
crew meets all of them. Six crews at six
chapels meet a sixth each, and that is how the sector fights it. There are 25 parts to break in the six chapels, and a
rising is 25 breaths, so no one crew can do it all.

The garrison's size goes by how many players have a body and how full the pews are, with a floor and a ceiling: 20 to 90
beadles and 8 hounds. The live server often fills its 175 places, and a garrison fit for that would crush a quiet round.
The 148 who walk the roads are the same 148 whatever the hour.

**Decided:** it learns your face. Those who did it most harm have their portraits in every chapel the next time.

## The six chapels

Each chapel gives the Choir a power while it stands, and keeps one of the laws. **Decided:** it can be broken or turned.
Its keeper can also be sat down without a sound, until the steeple's shadow next lies over the chapel. Breaking it is
loud, and takes the power away until masons rebuild it, 45 minutes of work under. What it hangs on gives one part at a
time, on the stroke, while somebody is there to see it: three to six breaths in one place, with lanterns being set down
outside, just out of sight. Turning it needs the Sultan's hymn and time, is quiet, and gives the visitors a power of
their own there.

| Chapel | What it gives the Choir | To break it |
|---|---|---|
| Belfry | The alarm reaches the whole world | Bring down the bell |
| Kennel | Hounds on every road | Break the pen gates |
| Slipway | The round's lost ships, refitted and sent out as Choir ships | Wreck the cradles |
| Organ Loft | Drift for everyone who isn't Choir, and jammed radios | Break the pipes |
| Charnel House | The dead rise as Remade | Burn the biers |
| Cells | Holds prisoners and offers them the song | Cut the long bolts |

### The song here

Anywhere else, answering the song is a coin toss: half join the Choir, and half die and rise Remade.

**Decided:** on this world there is no toss. Whoever accepts joins the Choir, whether they are a visitor, a prisoner or
a player come back from the dead. It holds on the ground, in the crypts and in orbit, under or up. The question they are
asked says so, in place of the usual warning.

**Decided:** a member who dies never turns Remade, here or anywhere. A minute after they fall, dead or too badly hurt to
wake, the song gets them up, badly hurt, or whole if they are on this world. Taking the head, destroying the body or cutting the song out stops it.

**Prisoners.** The Lattice's rule stands: no player is converted against their will. A prisoner is offered the song and
may refuse it. Every cell can be broken out of, and NPC prisoners do join.

## While it is up

- Choir ships raid the lanes for prisoners and bodies, more of them if the Slipway stands.
- Survey loggers pay for the world as they do for a pocket's.
- The church's Reliquary holds gear taken from those who died in the Coda, and the chapels keep relics of their own.
  **Decided:** a relic has a price for whoever carries it.
- **Decided:** as the bells begin, work goes up on the boards: a named prisoner to bring home, a chapel to photograph, a
  dissenter who wants to leave.
- **Decided:** a crew can lead a procession of its own with the Sultan's hymn. Pilgrims follow it and people get up out
  of the pews. It is the only way to empty them for good.

## The Choir's base

One player in ten can be Choir, never fewer than three or more than twenty: 17 on a server of 175. The world's people
are the garrison, and the players lead them.

- **The moorings:** four docking arms at the top of the steeple, in orbit, and a stair down into the church.
- **The pulpit:** order pilgrims and beadles to move, hold, follow or search.
- **The sermon:** speak from it over the sector's radio while the world is up.
- **The Chapter House:** choose where it rises next and which feast it keeps, within the same rules as any other spot.
- **The altar:** a prayer brings the next rise a little closer.
- **The Slipway:** lost ships, put together a length at a time and left at the moorings to take out.
- **The Cells:** hand in prisoners.

## Strange places

**Decided:** the first three and the last three.

- **The Long Road:** a stretch that repeats for anyone who runs. Walk and it ends. Run from beadles on it, who only
  walk, and by the third time round they are in front of you.
- **The Field of Candles:** one candle for everyone who has set foot on the world. Each flame leans at its owner,
  wherever they are, and snuffing it is felt there.
- **The Mirror Dock:** your own ship, already landed there and long rotted.
- Beside them: **the wells,** which change places on the bell; **the One Room** behind every village door;
  **one more than you came with,** whose prints run beside yours; **the exchange,** in which somebody goes free when one
  of yours stays; **the kept walk,** in which pilgrims walk the way you walked last time; **the boxes** in the crypts,
  one of which wakes the pilgrim it belongs to; **the measured ship.**
- And: **the Wrong Station,** a village built like Caelestinus Central by people who remember it badly; **the
  Convoy,** dead hulls that move on when nobody looks; **the Cartographer,** who sells the positions of Rests, priced in
  Drift.

With the Kennel, the Organ Loft, the Confessional in the church and the church itself, these give a place to all seven
Coda sites that `Docs/_WG/CodaSites/EXPANSION.md` set aside for the Cathedral.

## What carries over

| System | On the world |
|---|---|
| The Toll and one-way doors | The church's great doors |
| Watchers and sleepers | Statues at the chapels and in the church, which walk on the stroke; sarcophagi in the crypts |
| Hymn and congregation | The church. The one song of [Sound](Sound.md) takes the place of its old loop |
| The great bell | The Belfry, rung by the bell-ringer |
| Candles of the Living | The Field of Candles, one for each person who has set foot there |
| Wall of Names | The church's cloister. Its names go on the headstones too |
| Ossuary, lectern, confessional, Reliquary | The church |
| Keystone | The high altar. It still raises a fallen anchor, and doing so sends the world back |
| Lantern | Unchanged: after Tacet, a Keystone set down on a grid holds back the dark there |
| Vigil | Each fallen anchor still wakes watchers. The church itself is no longer spared the dark after Tacet |
| Berths | Replaced by the Slipway |

The station's power, air, hull regrowth and docks have no use on a world and are left out.

## What is hard

1. **A planet that comes and goes.** Clients draw planets from a list fixed by the star system's prototype. A body that
   appears mid-round is sent to them besides, and the radar and sector map read that same list. The hop into orbit is
   told of it separately.
2. **One world, two bodies.** A world's layers know one body in space. This one has a body in its pocket and, while it
   is up, another in the sector, and both have to lead to the same ground.
3. **The Lattice is on another map.** The Keystone, the Vigil and the Coda's bands are looked up on the map someone is
   standing on. On the ground they have to be looked up on the sector's.
4. **The cost of a crowd.** A built world stays in memory for the round, and its people are Numob mobs. The world is
   built when first needed, only those near somebody have a body, and what nobody is near is put away
   ([Plan](Plan.md#performance-budget)).

## Open questions

- **Who were the empty places first kept for, and whose ship is the steeple?** Nobody on the world is ever to say. We
  should know.
- **No limit on getting up again.** If fights against the Choir never end, the first thing to try is a longer wait each
  time ([Choir](Choir.md)).
- **The Sultan's hymn keeps a dead member down** for as long as it plays near them ([Procession](Procession.md)). Nobody
  has ruled on that.

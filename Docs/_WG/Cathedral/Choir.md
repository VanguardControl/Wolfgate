# The Choir's own

What a player of the Choir can do. The song's own rules live in the Lattice module.

## The song's rules (Lattice module)

| Rule | Where |
|---|---|
| One player in ten can be Choir, never fewer than 3 or more than 20: 17 on a server of 175 | `WGChoirSystem.Cap`, `wg.lattice.choir_max` |
| Answering is a coin toss anywhere else: half join, half die and rise Remade | `WGChoirSystem.Answer` |
| **Decided:** on this world there is no toss. Everyone who accepts joins | `WGChoirHomeComponent` on the map, read as the first dialog opens |
| **Decided:** a dead member never turns Remade. The song gets them up | `WGChoirSystem.Rising.cs` |

### How a member gets up

- They fall: they die, or lie too badly hurt to wake by themselves (`WGChoirSystem.HasFallen`). Under Wolfmed most
  who are beaten down never die of it, and would lie there for good. A faint doesn't count, nor does being put under.
- A line in chat says when they'll get up, or what stops it: a lost head, or something that keeps the song away.
- At 45 s the body hums, for anyone near. At 60 s they rise.
- Away from home they rise with injuries worth 0.95 of what would kill their kind, half of it lost blood. A human stands
  up with about 96 damage and 62% blood, pale, on their feet, and stays that way: it doesn't kill them again by itself.
  Bodies without wounds, such as a cyborg's, get 0.9 of what would put them down.
- At home they rise whole.
- There is no limit to how often. Handcuffs stay on.
- A player still in the body rises with it. One who has gone out as a ghost is asked once for each fall, and a no
  leaves the body as it is. With nobody to come back, it waits, trying every 5 s.
- Their fall isn't a death to the Wall of Names, and their gear never goes to the Reliquary.

**What stops it:** taking the head, destroying the body, or cutting the song out (surgery, 70%; the other 30% die on the
table still Choir, and get up). **What holds it off,** for as long as it lasts (`StaysDead`, `HoldDown`): a cell of the
turned Cells, or a bier of the turned Charnel House ([Chapels](Chapels.md)); the Sultan's hymn within 18 m, and a minute
more once it stops ([Procession](Procession.md)); the Shroud ([Relics](Relics.md)); a drug or gas that keeps somebody
still alive under, as a surgeon's does. Cuffed and locked up they get up all the same, but cuffed and locked up.

Medicine still can't revive a member. While they are Choir the song is the only thing that does.

## How they see it

**A member sees the world as it is sung,** all of it, always ([Sight](Sight.md)). To them it is a bright country in late
summer, and everybody on the road is glad to see them. Nothing tells them it is otherwise, except other players.

- They can open their eyes, by the same button that lets a visitor shut theirs, for as long as they like, and see it as
  it is. It costs nothing. Most will do it once.
- Eyes open they can read what is only there as it is: the dissenters' marks, a loose panel, blood on a floor.
- They see every visitor, and examining one says whether their eyes are shut.
- They hear all of the song. Nothing in it is missing.
- **They can't see or hear [the shelves in the crypts](Crypts.md#as-it-is-sung).** To them it is a clean white cellar,
  and quiet. What they said this round before they joined is down there on a box. Anyone may find it and play it to
  them, and for as long as it plays they see the world as it is.
- They have no place kept for them. They have taken theirs, and somebody else has gone home
  ([Strange](Strange.md#the-exchange)).
- **The laws don't bind them.** Nobody notices a member who moves on the stroke, runs or draws. But the wells, the
  steeple's stair, the One Room and the echoes work for them as for anyone, and they know it: it is their ground.
- With all six chapels gone they see it as it is, like it or not, and so does everyone they brought here
  ([Chapels](Chapels.md#all-six)).

### What they can do with the laws

- **Listen.** Whatever a visitor says aloud is said again a breath later at the point across the world. A member who
  stands there hears their plans.
- **Ask.** Any member may give a call to anyone in a robe. Somebody who can't finish it isn't a pilgrim.
- **Watch the pews.** Every head in the nave turns to whoever has the tune and isn't singing it
  ([Sound](Sound.md#in-the-nave-they-look-at-you)). They never turn to a member. A whole house of heads turned to a dark
  corner of the west aisle are as good as a finger.
- **See that nobody is looking.** What a crew has cut through at a chapel gives only on the stroke, and only once one of
  them has looked at it for two seconds ([Chapels](Chapels.md#breaking)). Members know the second. A flash, smoke, a
  body in the doorway or a shut door, and it is whole again.
- **Wait by an empty place.** Pilgrims go round it and wish it good evening, at the same lamp every seven minutes
  ([People](People.md#the-timetable)). Members see nobody there either. If somebody is walking in it, in travelling
  clothes, that is who it was being kept for.
- **Listen for the answer.** "Here", from a dozen mouths at once, means that somebody close by has just said the word
  ([Laws](Laws.md#the-word)). A member may say it all day and nobody turns.
- **Walk with them.** A member in a robe with their eyes shut is anybody.
- **Offer the seat.** They can lead someone to the place that is kept for them. They may not push.

## The base

Under, the world is theirs. Coming in by the rift ([Rift](Rift.md)) they have:

- 60 minutes at a time where nobody else can follow without one of them at the helm;
- a place to rise whole: a dead member's body flown home gets up unhurt;
- the moorings at the top of the steeple, and a stair from there down into the church ([Steeple](Steeple.md));
- the Slipway for ships, the Cells for prisoners, the Chapter House for the next rise;
- free passage among everything that lives there.

### Leading the garrison

Four verbs on a pilgrim or a beadle (`WGCathedralProcessionSystem.Lead`): "Come with Me", "All of You, Come with Me",
"Wait Here" and "Go Back". A beadle brings the whole squad.

- Up to 6 followers to a member, 12 while there is no Precentor. More than that is one player holding the whole
  garrison.
- They come for 5 minutes, and until that is over the garrison's sharing out ([People](People.md)) goes round them.
- They walk, and whoever leads them may run. One who is more than 26 tiles behind, with nobody near enough to see, is
  brought up to 17 tiles behind. The ground round them is put away once no player is near, and they'd find no way over
  it.

### The pulpit

In the church's choir. A member who stands at it gets a window (`WGCathedralPulpitUiKey`):

- **Send** all free squads to a chapel or the church. 60 s between orders.
- **Search:** squads walk out from a place in a widening ring for 3 minutes.
- **Call in:** the processions go home, the doors shut to them. Robes then stand out.
- What it shows: the chapels' state, the garrison left, pews filled, places the bell has been told of. No live positions
  of visitors: the world knows what it was told, and so does the pulpit.

### The sermon

At the pulpit, only while Up, once each rise: for 60 s whatever a member says there goes out to the whole sector as
announcements, 20 lines at most. Players write their own words. The usual filters and admin log apply.

### Prayer at the altar, planning

See the Chapter House in [Rooms](Rooms.md). The altar itself: a member who prays 20 s there, with a pew's worth to give
(a prisoner or a body brought in since the last prayer), gets 5 minutes off the time to the next rise. 20 minutes at
most each time, and 30 in one wait. Only somebody a player was in counts. A body that has been prayed over is worth
nothing again, wherever it is set down.

### Raids

While Up, the Slipway (`WGSlipwaySystem`) sends one of the ships at its moorings out once in a turn of the hand, 7
minutes, or two with half the pews full, four at most at once, and none while a visitor is at the moorings.
`WGEncounterCathedralRaider` ([Chapels](Chapels.md)), order: the nearest crewed ship within 7 km that isn't Choir and
isn't docked at a station. The world rises at least 5 km from any of those. They board, take one of the crew alive
and fly home. Whoever they take wakes in the Cells.

Players of the Choir with their own ships do the same by hand: a downed person or a body carried to the Cells or a pew.

## What the Choir may not do

Goes in the briefing and the guidebook, in plain words:

- Nobody is converted against their will. They offer; people answer.
- They don't kill where taking will do. A body fills one seat, a convert fills one and flies a ship.

## Tests

- `WGChoirTest` and `WGChoirCapTest` (unit), both under `_WG/Lattice`: how a member dies and gets up, and how many
  there may be. Whoever says yes while something keeps their body down is asked again afterwards.
  `CathedralSystemsTest`: the Wall.
- `CathedralChoirTest`: a member has pilgrims and a squad walk with them, no more than there is room for, and a
  visitor has nobody. Called in, everybody leaves the roads, and half the squads search round a place. There is one
  sermon to a rising, a prayer brings the next nearer, and a plan for it takes two.
- `CathedralCloseTest`: whoever was lost waits outside under their own name until one of the Choir calls them in.

## Open

- There is no limit on how often a member gets up. If fights against them never end, the first thing to try is a longer
  wait each time: 60 s, 90 s, 120 s, back to 60 after 10 minutes alive or a visit home.

# A procession of your own

The Sultan's answer, walked down the road.

**Decided:** a crew can lead its own procession with the Sultan's hymn.

## What players meet

Two people carry an icon with a lamp in front of it down the middle of the road. It sings. The first thing they notice
is their own shadows, swinging round to fall away from the lamp as shadows should.

Pilgrims who hear it stop singing. Their eyes open, and stay open, and they look about them as if they had just been
woken in somebody else's bunk. Some of them turn and follow. In the nave, people get up out of the pews.

It is the loudest thing you can do without firing a shot, and the only one that empties seats for good.

## The icon

`WGSultanIcon`, an item 2 by 3 that must be held in both hands, or set down.

- `WGHymnSource`: `source` as `WGAltarSultan`'s, `range: 18`. `Silent` until it is lit (a verb, needs a flame). Off for
  good if broken (150 damage).
- Held, the carrier walks: speed 0.7, no sprint, no weapon in the hands.
- **From where:** the altar aboard Helios lends one (one a round, asks for a 20,000 deposit); one lies in the Reliquary,
  taken from the last crew who tried; contract crews are given one ([Contracts](Contracts.md)). Three in a round at
  most.

`WGHymnSource` is in Hope and today only plays to players. The new `WGCathedralProcessionSystem` reads any such source
on the world. Her altar on a ship that lands there works the same.

## Where it goes, the song doesn't carry

18 m round a lit icon none of [the laws](Laws.md#where-the-song-doesnt-carry) hold. It is a piece of the ordinary world,
carried at a walk through this one:

- **No stroke.** Everyone on the road stops for the bell, and you go on, and nobody minds.
- Lamps throw shadows. Ash falls straight down. The headstones by the road stay where they are.
- Shut eyes see the dark. The Choir, inside it, see it as it is.
- Statues don't walk. The Long Road is a road, and the doors of the One Room are doors. A die falls as it likes, and a
  clock goes.
- Nothing said, played or fired near it is heard again, and nobody is called by a name that isn't theirs.
- The word catches in the throat again. Nobody says "Here."
- The office isn't heard, and Drift falls as it does anywhere. In the nave no head turns to anyone inside it.

It is the Sultan's own inner sector, where clocks keep time and people wake up as themselves, 18 m of it. Crews will
want to stay inside.

## What it does

Every second, for each lit source, mobs of the world within 18 m:

| Time in earshot | Who | What |
|---|---|---|
| 10 s | Pilgrims | Stop, open their eyes, look. Their suspicion of anyone within 6 m of the icon stops rising |
| 25 s | Pilgrims, once each | 35% follow. The rest go back to what they were at and won't be moved again for 5 minutes |
| 40 s | Those in the pews | Wake one after another, over 24 s, and follow. Each seat empties ([Pews](Pews.md)) |
| All the time | Beadles | Don't attack the carrier or anyone within 6 m of the icon **who has no weapon in hand**, and carry off nobody who lies there. A squad that has noticed them walks level with the icon, 8 m to one side, and waits |
| All the time | Remade | Go for nobody within 6 m, armed or not, and don't come in themselves |
| All the time | Hounds | Go for nobody within 6 m who has no weapon in hand |
| All the time | Players of the Choir | Walk 15% slower |
| All the time | The dead | A member of the Choir doesn't rise while it plays, here or anywhere, and nor does anybody else on the Shard |
| 45 s at an altar | A chapel | Turns ([Chapels](Chapels.md)) |

**The followers** walk behind the carrier in twos, 30 at most. They walk, they kneel when you stop, they board a ship
behind you. They have their eyes open and look at everything.

- They aren't lines of [the timetable](People.md#the-timetable) any more. Where each of them would have walked nobody
  does, for the rest of the rising. A whole file that comes into earshot loses a third of its people and goes on with
  the holes in it.
- A point is kept for each tile that whoever leads has walked, the last 60. Member *i* goes to the point `1.6 * (i / 2 +
  1)` tiles back, 0.7 to one side by turns. That ground has just been walked, so the way to it is straight, and a path
  is asked for only when they are more than 6 tiles off. A file that somebody leads without the hymn walks in the same
  way ([Returned](Returned.md#something-to-do)).
- Brought off the world alive: each is a seat that stays empty, 1 point of standing with the Sultan's people
  (`GrantStanding`), and 2,000. They settle at whatever station you land at: 5 minutes after, out of sight, they are
  gone.
- Each one also walks out of the garrison's count of pilgrims.

## What stops it

- **The bell.** The stroke can't touch it. The alarm drowns the hymn: for its 5 minutes nothing new follows or wakes,
  and followers have a 10% chance each 10 s to turn back. So the Belfry is worth turning first.
- **The Precentor,** in the nave. It conducts against you: the pews need 80 s, not 40, while it lives.
- **A shot** by anyone within 30 m of the icon, a blast there, or a blow struck at one of the world's own from inside
  the truce: the followers scatter, and nobody is held by the truce for 60 s.
- **The Feast of Silence.** Lighting the icon breaks the feast, and all of the world knows where.
- **Choir players.** They can take it off you, stand in the road, or speak from the pulpit: a sermon calls the followers
  back.

## Why it is balanced

Slow (9 minutes from a landing field to the church and back at a carrier's walk, with stops), in the open, in need of an
escort who may not draw, and undone by one shot. It pays less than a raid on the Reliquary. What it does to the pews
lasts all round.

## Tests

- `CathedralProcessionTest`: of thirty people by a lit icon some follow, kneel when it stops and leave at a shot. A
  blast ends the truce as well, and so does a blow struck out of it. Beadles don't touch whoever walks with it unless
  they have a gun in hand: a squad that hunts them walks beside them until the lamp is out, and a Remade keeps away
  (`TheyWalkBeside`). The congregation wakes one by one, except while the Precentor leads. A dead member of the Choir
  within the hymn stays down.
- `CathedralCryptsTest` and `CathedralDissenterTest`: those who come home are counted once each.

## Open

- That the hymn keeps a dead member down hasn't been ruled on. It gives crews something to do about self-revival without
  gore.

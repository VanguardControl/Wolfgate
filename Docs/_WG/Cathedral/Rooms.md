# Rooms

What each part of the church does, and the torn chapel. Where they are is in [Church](Church.md).

A room is here because someone has a reason to go in. All players' text: `rooms.ftl`. What the rooms are made of is in
[Church](Church.md#what-it-is-made-of); what else can be seen in them with your eyes shut, in [Sight](Sight.md).

| Room | For visitors | For the Choir |
|---|---|---|
| Porch | Pay the Toll. Read the wall. Get back what you dropped | |
| Nave | The pews, whoever sits in them, and [the seat kept for you](Pews.md#the-seat-that-is-kept-for-you) | Fill them |
| High altar | The Keystone | Pray for the next rise |
| Choir | The Precentor | The pulpit |
| Font | Lose your Drift, your name and your place | |
| Vestry | Steal robes, leave your shoes | |
| Chapter House | Read where it rises next, and break the table | Plan the next rise |
| Chapel of Ships | Hear lost crews | |
| Cloister | The Wall of Names. Yours, maybe | |
| Scriptorium | The round's dead, in order. What you wrote | What visitors wrote |
| Confessionals | A dead player's words | |
| Reliquary | Gear of the dead, relics | |
| Crypt stair | A way in from below | |
| [The steeple](Steeple.md) | The time, a high place, a way out by ship | Their harbour. The way in |
| Torn chapel (at the edge) | A way out on foot | |

## The Toll

As built: a body on the bier opens the doors for 180 s, a living volunteer holds them open for 2 Drift a second. Two
changes:

- **Not just any body.** It has to be a person's, or one of the Shard's own. Nobody is let in for a mouse.
- The body goes to the Charnel House chapel's biers if it stands, else a pew.
- **A crew that has nobody to lay there and nobody to stand** can wait. The doors open for a procession going in and
  again a breath later as it comes out, and close behind the last pair and the gap after it. With three on the roads
  that is every second breath.

## What you dropped

In the porch, along the wall with the calls on it, are pigeonholes. One has your name over it, the one you were given.

Anything a visitor leaves lying on the ground is there two bells later: the magazine, the torch, the glove, the gun. It
has been wiped. A pilgrim saw it in the road and thought that somebody would be wanting it.

- `WGLostPropertySystem`, once a breath: a loose item last held by a visitor that has lain through two breaths and is out
  of everybody's sight goes into their pigeonhole, up to 30 things for each name. Not a relic, the Keystone, the
  Sultan's icon, a live explosive, or anything in a hull or where [the song doesn't
  carry](Laws.md#where-the-song-doesnt-carry). It keeps a list of what visitors let go of (`DidUnequipHandEvent`) and
  never looks through every item on the ground. It also keeps the roads clear of litter for the server's sake.
- The names over the holes are the ones that are kept ([Laws](Laws.md#4-there-is-always-a-place-kept)), so a crew has to
  know who is who. An empty hand takes out what is yours, and a verb what is somebody else's.
- Things whose owner has gone home stay until the world has been under once. Then they are the Reliquary's.

## The Penitent's Way

**Decided:** visit every chapel and the doors open.

- `WGPenitentComponent` on the visitor holds which of the six chapels have marked them.
- Standing still or kneeling (`Standing` down by choice) for 15 s inside a chapel's rail marks it. The mark is a small
  flame on a status alert, one of six.
- **Walk.** Sprinting anywhere the song carries takes the last mark away, at most one every 10 s. That is law 7, and it
  is told: "You ran. The last chapel has forgotten you."
- **Keep the stroke.** A bell stood through inside a chapel's rail counts for all 15 s of it.
- **Do no harm.** Shoot, shove, steal or break something there and every mark is gone, and for three breaths no chapel
  gives another. Otherwise one mark would be the way out of every hunt, and a crew that stands still to cut a chain
  would be marked by the chapel it is breaking.
- Broken chapels still count. The rail is outside the part that breaks.
- No chapel marks somebody who is being hunted, or 15 s in one would be the way out of every fight.
- With all six the Toll's doors open for that visitor for as long as the world is up, and for whoever they lead by the
  hand (pull). `OnOneWayOpen` asks `IsPenitent(user)` along with `paid`.
- The Choir and beadles leave a penitent alone while they have at least one mark, aren't running and hold no weapon:
  suspicion can't pass 60 ([News](News.md)). That is what the Way buys on the road.
- About 9 minutes of walking plus 6 stops of 15 s, from any road.

## The Font

**Decided:** it washes off Drift, and takes your name for a while. Pilgrims stop seeing a stranger. So does your crew's
radio.

It is the way out of [law 4](Laws.md#4-there-is-always-a-place-kept) as well. Nobody is expecting you any more, and the
second line of prints beside yours stops at the basin.

- `WGCathedralFont`. Empty hand, a do-after of 4 s, broken by moving. One person at a time, no cooldown on the font.
- `_driftMind.Calm(mob, 100)`, then `WGNamelessComponent { Until = now + 10 min }`. Washing again starts it over. It
  ends early when you leave the world, or say your own name, however quietly and whoever is meant to hear it.
- **What nameless means:**

| Where | How |
|---|---|
| Speech and radio | `TransformSpeakerNameEvent`: `VoiceName = "Someone"`, `WgDisguised = true`. Every radio path raises it |
| Looking at them | `SeeIdentityAttemptEvent`: cancel with full coverage, then `_identity.QueueIdentityUpdate(mob)` |
| Suspicion | Set to 0 at every mob that had some, and held under 30 for as long as it lasts |
| Portraits ([Faces](Faces.md)) | Don't match |
| Icons over the head | None. All come through `GetStatusIconsEvent`, on the client, and `WGNamelessIconsSystem` clears them after everybody else has put theirs there |
| Offers of the song | Refused: there is nobody to call |
| The place kept for you | Gone, with its grave, its seat and whoever walked with you. Pilgrims don't call you anything. When your name comes back the place doesn't: you get another, somebody else's |
| The Wall, if they die | Their real name. The dead are not fooled |

- Whatever costs a penitent the marks ends it at once: violence, a shove, a theft, something broken.

## The Vestry

**Decided:** steal robes.

- Racks with a robe and a hood each, filled again only while the world is under. Every pilgrim wears a robe as well, and
  it comes off a dead one.
- The robe is `outerClothing` with no armour and can't go over a hardsuit. That is the price: nobody walks in robed and
  armoured.
- **Shoes.** Pilgrims have none. A robe over boots passes from 6 tiles off and not nearer
  ([News](News.md#what-is-seen)). There is a row of shoes under the racks, toes to the church, with a space at the end.
- What it does is in [News](News.md): conduct is judged as a pilgrim's, until you do what no pilgrim does. The hood is
  an `IdentityBlocker` like any mask.
- Two pilgrims sit asleep on its benches (`WGDozerSystem`). Whoever runs, talks or moves on the stroke near them wakes
  them, and so does whoever touches them. One who wakes asks who's there and goes home, and a squad comes to look. Two
  others sit there the next time the world rises. The door to the close isn't locked.

## The Chapter House

**Decided:** the Choir plan the next rising.

- A table with the sector on it (`WGCathedralChapterTable`, a UI key of its own). Any Choir member can put a pin in it: a
  world to rise beside, and a feast. Two members must agree within 60 s, or one if only one is online.
- Its window draws the sector's worlds. A click picks one, or none: then it rises wherever the dead are.
- The choice is spent on the next rise, good or not. It comes up as near to that world as the rules allow
  ([Rising](Rising.md)).
- **A visitor** who reaches the table can read what is settled. They can also tear the chart up, in 4 seconds. Then
  nobody plans the next rise, whether the world is up or under as they do it, and somebody puts the chart together once
  that rise has come and gone.
- Whoever has been told where it rises next, by [the Cartographer](Strange.md), was told right unless the Choir settle on
  a world. A feast alone doesn't move it, nor does a torn chart that had no world on it.

## The Chapel of Ships

**Decided:** flight recorders play the last words of crews lost this round.

There is no flight-recorder code to build on; only contract text mentions them. New: `WGCathedralShipLogSystem`.

- **Hearing.** On `EntitySpokeEvent` by a player, aboard a grid with `VesselComponent`: keep the first 5 lines and the
  last 10 for each ship, with the speaker's name. The last 10 are this chapel's. The first 5 are on her recorder,
  [under the roads](Crypts.md#the-boxes-that-can-be-taken). No whispers (`IsWhisper`), no radio (`Channel != null`),
  nothing subtle, 120 characters at most.
- **Lost.** A ship is lost when at least one player died aboard this round and then either its grid is deleted, or nobody
  living has been aboard for 5 minutes. So is one that stands on the Shard with nobody aboard as it sinks. The record is
  frozen. If somebody goes aboard her after that she is no longer lost, and one that is sold never was.
- **The chapel.** Up to 12 model ships hang from the beams (`WGCathedralShipModel`), newest first. Touch one: it reads
  the lines as its own whispers, 2.5 s apart, each as "Name: words". Others in the room hear.
- With none lost, the models are blank and say so. No made-up crews.
- The same record feeds the Slipway ([Chapels](Chapels.md)).

Reset at round restart. Players wrote the words, so `wgcathedral box clear <name>` wipes a character's lines, or all of
a ship's, here as well as off the recorders and out of [the kept walk](Strange.md).

## The Reliquary

- Five locked cases (`WGReliquarySystem`). What is in them can be seen and not had. One key opens all five, and the
  Precentor has it on its belt; or break the glass, which is a loud noise with 100 suspicion for everyone in earshot.
- **The key without a fight:** it takes 3 s to work it off the belt with the Precentor conducting. Whoever is near
  thinks a good deal worse of you for it (60), but on the stroke nobody has moved, and nobody sees it. A stroke is 4 s.
- Once the world is under every case is whole and locked again, with whatever was left on it inside. The next Precentor
  has a key too.
- Gear of those who died in the Coda arrives as it does now, one piece a death. **A Choir member's never does**: they
  get up.
- Two of the relics lie among it ([Relics](Relics.md)).

## Confessional, lectern, ossuary, Wall

As built. Two small changes: `_lines` skips whispers, and headstones on the roads use the same names. **For each name on
the Wall somebody stands outside,** in [the close](Land.md#the-close).

## The open book

There are two books in the Scriptorium. One is the lectern's, with the round's dead in it. The other lies open on the
desk by the window, and the ink is wet.

It has in it whatever has been written on this world this evening: every line a visitor has put on paper above ground, a
breath after they wrote it, in one even hand, with the name that was kept for whoever wrote it. The clerk isn't there.
The chair is warm.

- In the Coda a hand can't be trusted to finish a word. Here it is copied out fair.
- **What it is for:** a crew's plan, a list, the numbers of a lock. The Choir know to look. So does anyone who has found
  it, and then it is the only way there is to send word across the world without saying it aloud: write it down, and
  whoever stands at the desk reads it.
- `WGOpenBookSystem`: law 6's own queue ([Laws](Laws.md#the-build)), into a paper of 12 entries at most, 300 characters
  each, oldest out first. Only paper; never a label, a message, a form with a signature on it, or anything written
  aboard a ship, in the crypts or where the song doesn't carry. Logged with the writer's real name. `wgcathedral book
  clear`.

## The torn chapel

**Decided:** a way out on foot. It leaves you at Lantern Post, with everything you carry.

- A roofless chapel by the marsh ([Floors](Floors.md#the-torn-chapel-and-the-one-room)), with no hymn and no lamps. The
  song doesn't carry there ([Laws](Laws.md#where-the-song-doesnt-carry)): shut your eyes and it is dark. A doorway
  stands in the far wall with nothing behind it. It is the only door on the world that nobody made out of a ship.
- Walk into it and stand for 3 s. Then `WGTornDoorwaySystem.Send(mob)`: stop pulls, unbuckle, as
  `WGFieldOfDreamsSystem.Banish` does, and `SetCoordinates` to a spawn point on the `WGAsfLantern` station's grid. If
  they were leading somebody by the hand, in a chair or on a stretcher, or carrying them, in their arms or in a bag, that
  somebody comes too, and isn't sent by themselves. Whoever sits in something that moves, a wheelchair, a bike or a mech,
  goes through in it.
- If Lantern Post isn't in the round or is gone: a spawn point of any other station.
- Works under and up. Works for prisoners who get that far. Not for hulls, NPCs other than dissenters, not even over
  somebody's shoulder or in their bag, or anyone carrying the Keystone: the doorway shows them the wall behind it.
- 10 s between uses, so a crew of six takes a minute with whoever is behind them.
- Its place is not on any map. Dissenters tell you ([People](People.md)), and their marks lead there from the nearest
  road, low on the kerbs, for anyone whose eyes are open ([Sight](Sight.md#marks)).
- Whoever goes through hears the bell behind them, once, however long it is to the next.

## Tests

- `CathedralRoomsTest`:
  - `TheRooms`: robes hang again after a while; the Font takes Drift, name and place, and saying the name gives it back;
    what is dropped is handed in, but not from beside the Sultan's hymn, wiped, and goes to the Reliquary if nobody asks
    for it; six stops open the Toll's doors for whoever made them and for nobody else; a lost ship is remembered by what
    was last said aboard. One shot, and a penitent has walked none of the way.
  - `AsleepInTheVestry`: two sleep there through somebody who walks past, and not through somebody who talks.
  - `TheOpenBook`: what is written on the ground is in the open book a breath later, fair and under the kept name.
- `CathedralDoorwayTest`: the torn chapel takes somebody home with whoever they lead, or carry in their arms or in a bag,
  and in their wheelchair, and neither the Keystone nor a pilgrim.
- `CathedralReliquaryTest`: the cases and their key.

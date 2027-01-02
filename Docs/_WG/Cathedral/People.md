# The people

Who lives on the world and what they do all day. What they notice and whom they tell is in [News](News.md).

**Decided:** its people run it, on Numob. Stop the person and what they do stops. There is no gravedigger.

## Who

| Who | Body | Brain | How many |
|---|---|---|---|
| Pilgrims on the road | `WGMobPilgrim`, any species, robe and hood | Asleep, until they are disturbed ([The timetable](#the-timetable)) | 148 in the timetable, bodies only for those near somebody |
| Beadles | NpcCrew crewmen, `WGCrewProfileBeadle` | NpcSquads, five to a squad | 20 to 90 |
| Hounds | `WGMobCathedralHound` | Family `WGCathedralHounds` | 2 packs of 4 |
| Risen | Remade of the congregation and the Charnel House | The Remade's own | As many as lie dead, 6 to a stroke and [12 about](#a-crowd) at most |
| [Keepers](#the-keepers): ringer, blowers (2), washer, houndmaster, turnkey, shipwright | Pilgrim bodies with a job | Pilgrims' family, one job each | 7 |
| [Lamplighters](#the-lamplighter) | Whoever is nearest on the road | The same | 2 at most, from the timetable |
| [Masons](#masons) | None | None: a clock | Nobody meets them, but for the two who [measure a ship](Strange.md#the-measured-ship) |
| [The Chandler](Steeple.md#the-chandler) | Pilgrim body, a pole and a light | Pilgrims' family, one job | 1 |
| Watchers | Statues | None, until the stroke ([below](#the-watchers)) | 36 |
| Precentor | `WGMobPrecentor` | None: a clock of its own ([How it is built](#how-it-is-built)) | 1 |
| Dissenters | Pilgrim bodies | Pilgrims' family with a dialogue | 7: one to a passage, and one on the roads who hums out of tune. One more at the altar of each chapel that was turned last round |

### How many

`WGCathedralGarrisonSystem` musters squads of five by how many players are on:

```
squads = ceil((5 + playing / 13) * (0.75 + 0.5 * filled) * patrols), at most 18
filled = share of pews with someone in them        patrols = what the evening's feast makes of them
playing = players who have a body
```

At 175 players with half the pews filled: 18 squads, 90 beadles. With 40 on: 8 squads. With nobody on and empty pews: 4.
It is looked at all the time, and a squad that has been mustered is never sent home. Under, somebody new takes the line
of one who is gone every 20 s, the beadles' and hounds' first. **While it is up nobody is replaced,** unless there is [a
crowd](#a-crowd) on it.

Those who walk the roads are 148 whatever the hour, since a line in a timetable costs nothing. The villagers are among
them: some lines begin and end at a cottage.

`WGCathedralGarrisonComponent` on the ground has the squads, where each is sent, and what has been heard where.

### How they move

They all keep one time ([Laws](Laws.md)). It is what makes them look like more than mobs, and it is cheap:

- **In step.** A walking pilgrim's feet land on the half second by the world's clock, left on the even, right on the
  odd. Client only: `WaddleSystem`'s bob, driven by `CurTime` and not by the distance walked.
- **On the stroke they stop,** 68 to 72 s, whatever they are doing. `WGHeldComponent` and `HoldsCourse`; never by taking
  away their leave to move, which ends their jobs ([Laws](Laws.md#the-build)).
- **Eyes shut, eyes open** ([News](News.md#ears-and-eyes)).
- **They make room.** A visitor who stands in a file's way is flowed round, at an arm's length, and the file closes up
  again behind them. Nobody bumps into anyone.
- **They never hurry,** but for the runner.

### The timetable

**Everyone who walks here has walked it before.** Each has a line in a timetable one turn of [the
hand](Laws.md#the-hand) long, six breaths, and does all of it again in the next turn: out of a cottage in the west,
along to the third lamp, a minute on their knees at a stone, past two people coming the other way, home. Stand at one
lamp for seven minutes and the same people pass it at the same seconds. The same two meet there, and one of them says
the same thing, and the other finishes it.

- **Who is in it:** three files of 16 ([The procession](#the-procession)), 60 who walk alone and 20 pairs. By a road
  that is 5 going by in a breath, and nobody at all in sight for a third of the time: 8 seconds of it as a rule, seldom
  more than half a minute. Two who meet and say a call are heard from any one spot about twice in three breaths. That is
  enough to teach a visitor the calls by the time they reach the church, and enough empty road to talk on.
- **Kill one and nobody comes.** At that second there is nobody at that lamp for the rest of the rising. Those who used
  to meet them still say their half, and leave room for the other.
- **Disturb one and they lose their place.** They open their eyes, they do what [News](News.md) has them do, and when it
  is over they are late. After 12 seconds with nothing on their mind they shut their eyes and go to the first place on
  their line that they can be at in time. They stand there until their own time comes by, and step back into it.
- **Returned players aren't in it,** and somebody who has watched one road for two turns can tell
  ([Returned](Returned.md#so-nobody-can-tell)). Nor are those who keep to a place, nor dissenters. So it is a reason to
  wonder about someone and never a proof.

**And there is a line in it for you.** The place kept for each visitor ([Laws](Laws.md#4-there-is-always-a-place-kept))
is a line like any other, and nobody is walking it.

- Pilgrims step round an empty piece of road. They say good evening to it by the name they have been calling you, and
  half of a call, and wait, and go on content.
- **Walk where it is, when it is there, and you aren't noticed.** Within 1.8 tiles of it you count as you do in the gap
  of a file ([News](News.md#what-is-seen)). It goes where a pilgrim would: from lamp to lamp, past the chapels, in at a
  door and out again. Nobody asks who walks. They can see who it is. With the Kennel broken nobody knows whose place is
  whose, and it is no use.
- **It costs what everything costs that helps you pass.** 0.1 Drift a second, over what the organ gives, and it doesn't
  fade while the organ plays. Walk it for one whole turn without leaving it, and the song asks you, as it does in your
  seat ([Pews](Pews.md#the-seat-that-is-kept-for-you)). You have been walking it, after all.
- It can be found by watching where people greet nobody. Shut your eyes, and someone is walking it, in their best
  clothes and about your height. Catch up and look: it is you. As you step into the place they aren't there any more.
- Which line is yours is settled as you set foot there: the one, of the 24 that are kept, that goes by nearest to you in
  the next two breaths. With more than 24 ashore two people have the same one, and will meet on it.
- **It doesn't stay empty for whoever stays.** Someone who dies here, or says yes to the song, is walking theirs by the
  next stroke. It is a hood like any other. To shut eyes it is them, and they are glad to see you. It knows how to walk
  and nothing else.

**The build.** `WGTimetableBuilder.Build(plan, seed)` makes a `WGCathedralTimetable` on the server, off the main thread.
It holds the lines of all who walk (those alone and in twos, the files, 18 squads of 5, 2 packs of 4, then the kept
lines once more for those who have stayed), the lines nobody walks (`Kept`), the spaces in the files (`Gaps`), and who
meets whom when (`Meets`, `Greets`).

A `WGTimetableLine`, shared, has a seed for who walks it, so they are the same 148 people every round on new roads; a
way, with stops of 10 to 75 s; where in the turn it begins; and how far behind and beside the leader they go. `Where`
says where that is at any time, and stands still on the stroke. A client is sent only the line that is kept for its own
player (`WGOwnLineComponent`).

- **A ship on their way is walked round.** Once she lies still, every line that she lies on is taken round her
  (`WGTimetableBuilder.Round`), over ground that can be walked on, and where there is any, over ground with room for two
  beside each other. As soon as they are past her they are where they would have been, so nobody comes late to anything:
  until then they walk up to 1.3 times as fast. Nobody comes out of a line inside a ship. While she loses a wing or is
  built on they go round her as before, and when she leaves they take the road again.
  - Whoever only goes to where she lies, and back, stands before her for as long as that would have taken them, and so
    does a file when she closes the church's door.
  - Beadles with an errand walk round her too. Sent to where she lies, they stand beside her, on the side they come
    from, and one who gets onto her deck steps down again.
  - With a ship on the footpath by the Long Road they go round behind her, never between her and the road. From there
    they would be seen, and a runner is put back.
  - The Convoy is no such ship. It keeps off the roads by itself.
- **When the bell doesn't keep time.** With the Belfry silent nobody stops, and everyone walks a little slower instead,
  so that each breath they are where they would have been: `Where` takes 72 s for what it did in 68, as the hand does.
  When the whole world is held at some other time (a visitor on the rope, a turned Belfry) the table's own clock stops
  for as long, and they are all late together until the world sinks. The files no longer come in with the hand, and
  anybody who has been watching will see it.
- **When only one of them stands,** for a call that nobody answers, they walk their own line as late as they are and
  make up for it by three seconds in ten. Never straight for where they should be: that cuts the corners of the road.
- **Who leaves it for good:** those who die, those who go off behind [the Sultan's hymn](Procession.md), and whoever
  takes a keeper's post. Theirs are lines nobody walks until the world is under, and nobody has been told to go round
  them.
- **The lines aren't taken as they come.** 80 drawn at random would leave a road empty for three fifths of the time and
  up to four minutes at once, since everyone's shortest way is the same few roads. So 1,400 are drawn (home, one to
  three places to go, home, 500 to 950 tiles in all, the rest of the turn shared out among the stops), and the 80 are
  taken that together leave the least road empty, one at a time, the best first. The 24 that are kept are chosen so that
  one of them goes by every landing field's stretch of road in any two breaths: 12 would do it.
- Walking time is 68 s in every 72 and walking is 2.5 tiles a second, so a line is 1,020 tiles long less its stops. It
  ends where it begins: there and back, or right round over the edge.
- **A body only where somebody is near.** `WGTimetableSystem`, every 0.5 s: a line whose place is within 24 tiles of
  someone with a mind gets a body, made from its seed, but never within 14 of anyone or on the widest screen there is;
  one that is 32 from everyone, and isn't hurt or out of its place, has it put away. That is about 6 to a place on the
  roads and 21 when a file goes by.
- **The body has a brain and it is asleep.** With `NPCSystem.ManualSleepRange` the server's own pass leaves it alone, as
  it does the crews of vehicles. `WGTimetableSystem` moves it itself, each tick, after `NPCSteeringSystem` and before
  physics, toward where its line is 0.3 s from now. It raises `SpriteMoveEvent` as each stops and starts, as steering
  does: idle movers are taken off the update list (`WGParkedMoverComponent`), and without that event they would be found
  again up to ten ticks late, where all of them have to start on the same tick after the stroke.
- **What wakes the brain:** their eyes opening, a hurt, a thing handed to them, a hand on them, a dead friend in the
  road, being 4 tiles from their place for 5 s. The line has nobody on it until they step back in. Awake they flee from
  violence and do what job they have. Otherwise they stand where they are and look.
- They step round a visitor in their way without any steering: 0.9 to the free side while somebody is within 1.6 tiles
  ahead of them.

### The truce

`WGPlanetNativeSystem` makes every NPC whose brain starts on a planet a native, and natives never fight each other. So
pilgrims, beadles, hounds and Remade get on without a faction rule. A raider that lands with a crew NPC counts as one
too. Players are never natives, returned pilgrims among them: they are spared by the rules in [News](News.md).

New NPC faction `WGPilgrim`, friendly with `WGChoir` and `WGRemade`. Beadles are `WGChoir`.

## Families and traits

In `people.yml` (pilgrims), `beadles.yml` and `hounds.yml`. Pilgrims are a family of their own with their own root,
`WGPilgrimCompound`, and never fight. A family's tree must be able to run every stage of each job in `expectedJobs`, or
a test fails (`NumobRequirementsSystem.Jobs`).

## Jobs

Each is an `IMobJob` of the category `Duty`, one system to a job. The mob holds its own state in one component to a job.

| Job | Who | Stages | Ends when |
|---|---|---|---|
| `Tell` | Any pilgrim, ahead of whatever else they have to do | Run, Sit | The news is told ([News](News.md#how-it-travels)). Whoever is stopped sits for 5 minutes |
| `Keep` | A keeper | Go, Keep, Sit, Leave | Never by itself ([The keepers](#the-keepers)) |
| `FallIn` | Whoever has lost their place in [the timetable](#the-timetable) | Go, Wait | Their time comes round. The brain goes back to sleep |
| `Light` | [A lamplighter](#the-lamplighter) | Go, Light, Sit | No lamp of their road is out |
| `Snuff` | [The Chandler](Steeple.md#the-chandler) | Go, Wait, Sit | Never by itself |

### The procession

Sixteen lines of [the timetable](#the-timetable) that are one line, each pair 1.6 tiles behind the last and 0.7 to
either side of the middle of the road.

- Three files. **They keep the hand's time** ([Laws](Laws.md#the-hand)): on every second stroke one comes in off the
  edge by the road the hand is lying on.
- **They never turn round.** In by one road, 40 s on their knees at its chapel, round the ring to the great doors, one
  breath in the pews, and out by the road opposite, all the way to its end. There they walk on. The world has no edge
  ([World](World.md#no-edge)), so they are coming in again where they began, and the hand is lying on that road again,
  because the whole way round is one turn: 293 seconds of walking, 40 kneeling, 24 of strokes and 75 in the pews. They
  have been walking for years, all of it in one direction.
- **On one of the six they leave the road** and walk round by a path of their own behind a hedge
  ([Strange](Strange.md#the-long-road)), as everybody does who has a line. It takes eight seconds longer, and they sit
  eight seconds less.
- So three roads are for coming and three are for going, all round. A visitor who falls in with one that is leaving is
  carried off the end of the world and out onto the far side of it.
- **The Toll's doors open for them** (a rule beside the Vigil's in `OnOneWayOpen`: a procession member within 6 tiles).
- **The gap.** Behind every fourth pair there is a space of 2.5 tiles where another pair would be. Nobody looks at it
  and nobody steps into it. A visitor who walks in it is in the procession, robe or none; one in a robe is anywhere
  within 2.5 tiles of the line. Those in front of you will not turn round. If you leave it, the one behind says "Mind
  the step," to nobody.
- One that is killed leaves a second gap, and nobody closes up. When half of a file are gone the rest walk on as they
  were, with the spaces between them.
- From the second rising on, eight more walk where a visitor walked last time, once, by no road at all
  ([Strange](Strange.md#the-kept-walk)).
- **A ship on their way** they walk round, two and two, through the graves if it has to be. With one in the church's
  door they stand before her until they would have come out again ([The timetable](#the-timetable)).
- When the alarm sounds everyone on the road opens their eyes, breaks up and goes home, by the door their line goes in
  at or else to the nearest village, and stays in for as long as it lasts. For that time the timetable is empty, and
  players in robes who stay outside stand out. When it is over they come out where their lines are by then, all of them
  at once, and go on.

### The keepers

Seven people at the chapels who each do one thing, in time with the world, and without whom it doesn't happen
([Laws](Laws.md#8-nothing-happens-by-itself)). They stand at their chapel's work and don't walk the roads.

| Keeper | Where | What you see them do |
|---|---|---|
| Bell-ringer | The Belfry, up one ladder | Hands on the rope, counting under the breath. Lets go at 67.5 s |
| Two blowers | Behind the organ | One arm of the bellows each. Down for the world's breath out, up for its breath in |
| Washer | The Charnel House | Washes the hands and faces of the dead, and shuts their eyes. Everyone in the pews has been through her hands |
| Houndmaster | The Kennel | Goes along the pens saying names |
| Turnkey | The gate of the Cells | Walks the row trying every door, in order, and begins again |
| Shipwright | The Slipway | Has a ship's bell on the bench and is taking the name off it |

- **`Keep`** is a job with no end: at their post the keeper is `Keeping`, and `WGCathedralChapelSystem.Kept(kind)` is
  true. One question for each law. Asleep because nobody is near, they are still keeping.
- **Stopping one, quietly:** take hold of them for 5 s, or stand that long in front of one who is on the way to their
  post, and they let go, sit down on the floor and look at their hands. No suspicion, if nobody else is there. Give them
  something, the same. They don't call out. A minute later they get up and go to the nearest village, eyes open, and
  don't come back this rising.
- **Killing one** does it too, at once, and is heard as any killing is.
- **What stops, stops on the next stroke,** and not before. What a crew has done is felt all over the world at once: the
  wind doesn't get up again.
- **Another comes when the hand next lies over the chapel,** so in anything from one breath to six: a pilgrim steps out
  of their line a breath before, without being told, and walks there. They can be met on the road, and turned back like
  any other. A crew that stops a keeper as the hand is leaving has seven minutes. Six replacements in a rising, over all
  the posts; then nobody comes.
- A returned player can take an empty post and keep it, or keep it badly ([Returned](Returned.md)).

### Whoever is down when the bell strikes

Nobody in the sector dies of a shot alone: they go down, and it is minutes before their brain stops. Out here the
bell is quicker. One of the Shard's people who is unconscious as it strikes doesn't breathe in again. A crew that wants
to save one has until then, or drags them to where [the song doesn't carry](Laws.md#where-the-song-doesnt-carry). Those
who are awake, and a hound that is somebody's own, are spared (`WGLaidStraightSystem.StopTheirBreath`).

### The dead are laid straight

A body lying outside gets seen to at the next stroke that nobody is looking. Its eyes are shut, and it lies straight in
the middle of the tile with its head to the side the church is on. Examine: "Their eyes have been closed for them." A
crew coming back for one of theirs will find them tidied. Whoever is dragged away and left somewhere else is seen to
again (`WGLaidStraightSystem`). Nobody fetches a body while the world is up; a visitor's is in a pew once it has sunk
([Pews](Pews.md#filling-and-emptying)).

### What is left of them goes

The Shard's own dead don't pile up. They lie where they fell for 8 minutes, and then they go where nobody can see it: on
nobody's screen, or as the bell strikes, where nobody looks at them. What fell from them goes too, and whatever was
spilt, in a building as on the road (`WGCathedralRemainsSystem`).

- It is for pilgrims, beadles, hounds and the Remade there. **The body of a player stays,** and so does that of anybody
  a player has been. So do a keeper's, a hound's that is with somebody, and a relic.
- What somebody has picked up is theirs and stays. What was put on a body, or into a bag of its, and wasn't its own is
  left where it lay.
- While somebody drags it, while it is aboard a ship, on a bed, in a bag or under the shroud, a body doesn't go. The
  8 minutes begin again after that.
- No more than 60 lie about. After that the first who fell go sooner, and as little seen.
- One of them who got up again in the [Charnel House](Chapels.md#charnel-house) walks about for as long as a visitor is
  within 40 tiles, and for 2 minutes more.
- The times and the 60 are in the Shard's prototype (`DeadLie`, `MostDead`, `RisenRoam`).

### Whoever falls asleep is put to bed

It is for a visitor who lies down to sleep out here, and for one whose player has gone and left them standing in the
road.

- **At the next stroke that nobody is looking there is a blanket over them.** At the one after that they are gone.
- **They are in a bed in the nearest village, behind one of the doors that won't open.** It opens while they are in
  there. Their boots are side by side by the door and what they had in their hands is on the chair. Nothing is taken.
  Whoever can't walk has [their wheelchair](Chapels.md#cells) by the bed.
- **The crew is told, if it asks.** For two breaths after, the pilgrim nearest to where they lay says to whoever comes
  by: "They were tired. They're at Long Acre." It is the truth.
- **Nobody of this world touches a sleeper.** Squads go by, and a hound that was following them lies down across the
  door. But it is no use lying down in front of somebody who knows you. They wait beside you until you are up.
- **Never to a pew.** A pew is for whoever sat down by themselves.
- **It costs** what everything does that helps you pass, 0.1 Drift a second while they lie there, up to 45. They have
  [the dream](Laws.md#one-dream) like anyone.
- **They wake** and are told: "You're in bed. Your boots are by the door." Which bed, they have to go and see.
- Not somebody in a chair or a bed of their own, not aboard a ship, not where [the song doesn't
  carry](Laws.md#where-the-song-doesnt-carry), not within a minute of being hurt, and not somebody who is down: those
  are [carried to the Cells](Chapels.md#cells). A crew that doesn't want it has to have somebody sit up and look.
- It is a way to cross the world unseen. It takes two breaths, somebody else picks where, and your boots are off.

**The build.** `WGCathedralBedSystem`, on the stroke, over `Visitors`: `SleepingComponent`, or
`SSDIndicatorComponent.IsSSD`, for 72 s. `WGCathedralEyesSystem.On` says whether anyone is looking. The blanket is a
sprite layer. Then `SetCoordinates` to the bed and `TryBuckle`, boots unequipped on the floor, hands emptied onto the
chair. Nobody walks them there, since nobody is to see it.

### The lamplighter

Anyone can put a road lamp out with an empty hand, in 1 s, and light it again with any flame. A shot that is aimed at it
breaks the glass, and that isn't mended while the world is up. Whoever stands within 8 tiles sees who did it: 15
suspicion.

- **Somebody comes to light them.** When [the hand](Laws.md#the-hand) next lies over the road, a breath after the first
  went out at the least, whoever is nearest steps out of their line with a light on a pole, eyes open, and goes from
  lamp to lamp. Stand in front of them or take them by the arm for 3 s, or give them something, and they sit down by the
  road for a minute. With a staff in the other hand they put the pole down for what they are given. The rest of the
  lamps then wait for the hand to come round again.
- **Four in a row make a stretch of road dark** (`WGRoadLampSystem`). To open eyes it is the same as the hand. A squad
  whose round leads there, round a ship or not, stands at the edge of it and looks in until its round comes back that
  way, and a chapel's squad can't get home. One that has been sent for goes in all the same, and so do hounds.
- **Something comes up there.** Once it has been dark for 90 s and a visitor is in it, one of the Remade comes up beside
  the road, off everybody's screen, and another every 3 minutes: one to a road at most and four in all, each from the
  garrison's number. It knows where whoever is in the dark stands. Anybody in the light it leaves alone, unless they
  hurt it, and it carries nobody off. With the lamps lit it is gone as soon as nobody looks. On the evening of [Lamps
  Out](Feasts.md) every road is like that from end to end.

### Masons

Hardly anybody meets them. While the world is under their work goes on as a clock: 45 minutes to a chapel
([Chapels](Chapels.md)), as many chapels at a time as there are [gangs](#a-crowd), and a lamp is whole and lit again as
soon as nobody is near it. A wall, a door or a window that
is gone stays gone for the round.

## The garrison

`WGCathedralGarrisonSystem`. **There is one garrison, and it goes to the loudest place.**

- Posts, in this order for as far as they go round: a squad round the church, one at each chapel, and the rest on the
  roads, out along one to its end and back, and then another. All of it is in [the timetable](#the-timetable).
- **A chapel's squad doesn't stay there.** As [the hand](Laws.md#the-hand) leaves its chapel it goes after it: down the
  road to the close, ten seconds there, and home. It is gone for two breaths, the same two in every turn, and the chapel
  has its watchers and nobody else. A noise calls it off its walk as it would off its post.
- **So there is a right time to come, and it can be seen from the road.** The dark goes by, and then the lantern. A crew
  that wants to be quiet waits in the graves for both of them to pass. One that means to be loud does better to find
  them at home: met at the door they are five, and if they are out they come back on the bell with all the others. With
  25 fighters on the world a loud crew of five breaks its chapel about half as often if it begins while they are away.
- Walking in from a field, a crew meets a squad four times in ten with 25 fighters, one time in two with 50 and three in
  four with 90.
- **Noise** is kept by place: 32-tile squares, a number that fades by 10% a second. A shot adds 1, a blast or a
  flashbang 15, a broken window 3, a dead beadle 5 once somebody has come upon them, a runner's report 10, the bell 30
  at the place it was told of. So does a landing within 30 tiles of a road, 10. The middle of every landing field is
  further off than that.
- Every 5 s squads that have nothing else to do are sent to the squares with a noise of 5 and more, the loudest first:
  one for every 10 of it, half of all squads at the most, whoever is nearest. Beadles know only what they were told: a
  square nobody has reported (no shot heard, no runner, no bell) gets nobody.
- **A squad that has been sent goes.** It isn't called off or sent on by what is heard after, only by a member's order
  ([Choir](Choir.md#leading-the-garrison)). Shared out again as they walk, they spend the whole fight going to and fro
  past the church between a noise and its echo.
- **They come in on the bell.** Squads sent to one place don't go in as they arrive. Each stops 11 tiles short, in the
  road or among the graves, sets its lantern down with a knock, and stands. On the last second of the next stroke all of
  them walk in together. Eleven tiles is just past the edge of a screen, and a lantern on the ground lights nine. So a
  crew that has made a noise hears the knocks, two, three, five of them, and sees white light come in over the edge and
  get stronger with each, with nobody standing in it, and knows to the second when. In orders that is `Move` to the last
  clear cell on the way, and `Move` to the place itself as the stroke ends; they look for 60 s, then go back to the post.
- **The bell is for those who have only heard.** A squad that sees whoever it hunts, or that they hit or shoot past, goes
  after them at once and stays after them out of sight (`WGCathedralGarrisonSystem.Met`): until it has had nobody in mind
  for 8 s, or a minute after it last met them. If it was on its way somewhere it goes in without the bell, and so does
  every squad that stands waiting for a place within 32 tiles of it. Without this rule they stood where they were with
  their weapons up while somebody fired at them from 12 tiles off.
- **The Precentor doesn't make a noise, it calls** ([below](#the-precentor)), and those who are called neither march nor
  wait for the bell. A squad still on its way to the church is called as one with nothing to do.
- One crew meets all of them. Six crews at six chapels meet a sixth each.
- 30 of the congregation at most are awake at once; the rest stand up as those fall.

Each of them has a line in the timetable and gets a body as anyone on the road does, by `SpawnCrewman` with the profile
`WGCrewProfileBeadle`. An NpcSquads squad of theirs is formed as they are first sent somewhere.

**Beadles** carry what is found nowhere else ([below](#what-they-carry)). The one in front is in plate, with a one-handed
weapon and a lantern, **the only white light on the roads** ([Laws](Laws.md#white-light)). It lights six tiles, so it
comes onto a screen two seconds before they do. Behind walk one with a long weapon, one with a heavy one and two with
guns. They bring the butts of it all down on the road every two seconds, together, and are heard before that
([Sound](Sound.md#from-past-the-edge-of-the-screen)). Here and in the code that is called the staves. They walk with
their eyes open, the only ones who do, and aren't envied for it. They challenge before they strike
([News](News.md#the-challenge)).

A squad walks four and one, the one in front with the lantern. **They never run,** in a fight or after one. The hounds
do that. Anyone who can still walk can get away from them, for as long as there is somewhere to go.

**They walk straight at whoever it is,** all five. Those with a blade come up and strike. Those with a gun stand as long
as they have a clear shot, take it with the volley, and come closer when they haven't. None of them takes cover, waits
for a turn or goes round.

- That is the trait `WGBeadleAdvances` of their profile, in place of how a crewman fights. What holds a crewman back is
  switched off on `WGMobBeadleBody`: the leash to where the fight began, one hunter to an enemy, the call to rally.
- As crew they kept to cover: a blade stayed behind a stone from anybody with a gun who was more than 6 tiles off, and
  in 20 s two guns fired once between them. Now all three blades are on somebody 8 tiles off within 4 s, and the guns
  fire eight times.
- **Whoever has a shield comes on behind it** ([`MobShield`](../Numob/README.md)): it is up while he is further off than
  2.6 tiles and sees whoever it is, and down to strike. Shots from the front go into it. Whoever gets round him, or
  tires him out, has him open.

**They fire together.** One volley every 4 seconds by the world's clock, all of them on the world on the same tick, and
not a shot between. The lantern dips a second before. Behind a stone when it dips, up when it has gone by: a crew that
has found the time of it can cross open ground in front of twenty of them.

- `WGVolleySystem` refuses every shot of theirs outside a quarter of a second in each four, and has the gun ready again
  as the next begins. They aim as any crewman of their skill does, with no `hitGap`, or the first to hit would make the
  rest miss.
- **They fire past each other.** A crewman's rounds go through his own anyway, so one of theirs in the way is no reason
  to wait (`shootsPastAllies` of [`MobAim`](../Numob/README.md)).
- They never run because `WGCathedralGarrisonSystem` gives them no pace to run at: 2.4 tiles a second in a fight, and up
  to 3.4 in step, to make good a delay.
- The gun is one of its own, `WGCathedralLongGun`, from `BaseWeaponSniper` with the wooden rifle's looks: one round at a
  time, 45 to somebody with no armour on. **Not `WeaponSniperMosin`,** which can be handed in for a bounty, and there
  would be 36 of them lying about. It sells for 50.

### What they carry

`beadle_gear.yml`. Nobody sells it, makes it or finds it anywhere else, so it is a little better than its like.

**No two squads look the same.** Each place in a squad has a list of outfits (`lanterns`, `longArms`, `heavyArms` and
`guns` of [`wgCathedral`](../../../Resources/Prototypes/_WG/Cathedral/cathedral.yml), the outfits themselves in
`beadles.yml`), dealt out like cards: four squads have all of them between them, and the two gunners of a squad are never
alike. The same man has the same things in every round.

| Who | Has one of |
|---|---|
| The one in front, in plate | Sword and helm. Warhammer and great helm. Morningstar and barred helm |
| The long weapon | Halberd, in a coat and hood. Spear, in a hauberk and kettle hat. Bardiche, in a coat and sallet. Poleaxe, in half plate and sallet |
| The heavy one | Greatsword, in a coat and hood. Maul, in half plate and barred helm. Greataxe, in a coat and sallet. Flail and shield, in half plate and great helm |
| The two with guns, for when somebody is on top of them | Mace, in a coat and hood. Warhammer, in a brigandine and kettle hat. Morningstar, in a hauberk and hood. Longsword, in a brigandine and hood |

All of them come to about the same in a second, near 50, so it is the way one fights that changes and not how hard a
squad is:

| Weapon | A blow | Swings a second | Reach | And |
|---|---|---|---|---|
| Halberd | 32 slash, 20 piercing | 0.95 | 2.5 | |
| Spear | 47 piercing | 1.1 | 2.8 | One at a time. 10% past armour |
| Bardiche | 58 slash | 0.85 | 2.2 | Everybody in front |
| Poleaxe | 30 blunt, 18 piercing | 1 | 2.3 | 20% past armour |
| Greatsword | 62 slash | 0.8 | 1.9 | Everybody in front |
| Maul | 62 blunt | 0.7 | 1.8 | 40 stamina, and 70 to doors and walls |
| Greataxe | 62 slash | 0.75 | 1.9 | 35 to doors and walls |
| Flail, one hand | 28 blunt, 8 piercing | 1.15 | 1.7 | 15 stamina, and twice as hard on a guard |
| Sword, one hand | 34 slash | 1.5 | 1.5 | |
| Warhammer, one hand | 24 blunt, 12 piercing | 1.15 | 1.5 | 25% past armour |
| Morningstar, one hand | 22 blunt, 18 piercing | 1.1 | 1.5 | 12 stamina |
| Longsword | 40 slash | 1.5 | 1.6 | 34 in one hand |
| Mace | 42 blunt | 1.1 | 1.5 | 25 stamina. 34 in one hand |

| Armour | Of a cut, a bullet and a blow it lets through | Covers |
|---|---|---|
| Plate | 25%, 35%, 40% | All but the head |
| Half plate | 30%, 40%, 45% | Body and arms |
| Coat of plates | 35%, 45%, 50% | All but the head |
| Brigandine | 40%, 45%, 50% | Body and arms |
| Hauberk | 30%, 55%, 65% | All but the head |

- What goes with a lantern is for one hand, or he would drop the one to take the other in both.
- It slows nobody down. They have a timetable to keep.
- It holds no air, so it is no use in space.
- **It can't be put into a deposit box.** Whoever wants a set has to come and take one, every round.
- It fits every species: the legs of those who walk on their toes, and a helm with room for a muzzle or a beak.

**What they hear twice.** A shot's noise goes into the count at the place it was fired, and one breath later at half its
size at the point across the world ([Laws](Laws.md#6-what-is-done-here-is-done-again)). They know no better and go
there. While the Organ Loft's blowers are stopped they aren't fooled.

### What a fight should come to

Worked through on the floor plans of all six chapels, with volleys, the lights gathering, parts that give one to a
stroke and have to be looked at first, the statues, and the dead getting up once. It is for a crew whose members each
land about 30 damage a second and step out of the way of a volley. Tune towards it.

| Who | 25 fighters | 50 | 90 |
|---|---|---|---|
| A crew of five or six, one chapel, nobody else about | Take it, four times in five | Driven off | Driven off |
| The same, and one other crew making a noise anywhere | Take it | Take it, four times in five | Three times in ten. The Belfry three times in four, the Loft and the Charnel House never |
| The same, and two others | Take it | Take it | Take it, nearly nine times in ten |
| A crew of ten going from one to the next all rising | Five of the six | Five | Three to five, with two or three of them down at a time |
| Six crews of five, one to each | All six, about 7 minutes after they land | The same | The same, and one crew in 30 is driven off |

- **The second and third lines are the whole design.** Against 50 or more a crew on its own is beaten, and stops being
  beaten when somebody else on the world is shooting at something else.
- **A weaker crew is one crew short.** Landing 20 a second instead of 30, five people alone take one chapel in six from
  25 fighters, and against 50 they need two or three other crews about where the table says one. The shape holds; the
  lines move down by one.
- **The fewest who can do it:** with no fighters left, one person alone breaks any chapel, at one part to a breath: 4
  minutes for the Belfry, a little over 7 for the Charnel House. In the Organ Loft it is far longer, since there the
  statues can't be watched from where the pipes are. Against 25 with two other crews about, four people nearly always
  manage, three about one time in three, and two or one never by fighting.
- **Having to look costs a crew nothing.** The result is the same at a quarter of a second, 2 s and 3 s, since somebody
  is always looking. It costs a lone visitor their eyes for half of the stroke, and that is what it is for. The statues
  cost a crew about one chapel in ten.
- With parts that broke as they were hit, a crew of ten cleared the world in eight minutes and six crews did it in one
  and a half. With squads that came as they arrived, ten people killed all 90 of them, five at a time.
- Sending no more than half or a third of them in one breath was tried too. It changes who wins by next to nothing and
  isn't worth a rule.
- On a quiet server one crew can kill all 24 in its first ten minutes. That is allowed. The statues are still there, and
  the parts still take as long.

### A crowd

None of that holds for 60 people or more. Worked through in the same way, 150 of them have all six chapels down in under
nine minutes, and more beadles or better ones change nothing: what takes the time is the stroke. So four things go by
how many have come (`WGCathedralCrowd`), and on an ordinary evening none of them shows.

| What | Goes by | 30 | 60 | 100 | 150 |
|---|---|---|---|---|---|
| Strokes a chapel has to be held for before [a part goes](Chapels.md#breaking) | One, and one more for every 50 on the Shard | 1 | 2 | 3 | 4 |
| Dead squads that are back on each stroke while it is up | None for 30 on the Shard, then one more for every 20, 6 at most | 0 | 2 | 4 | 6 |
| Chapels the masons mend at once | One for every 25 players with a body | 2 | 3 | 4 | 6 |
| Dead who got up in the Charnel House and walk about at once, at most | 12 for 30 on the Shard, then one more for every 5 | 12 | 18 | 26 | 36 |

With them 60 people take about 14 minutes over the six chapels, 100 about 15 and 150 about 20, out of the 30 it is up.

- On the Shard means alive, on it or in a ship that stands on it, and not one of the Choir.
- A squad comes back when all five of it are dead. It is on its round again where it would be by then, out of sight.
- Their dead are [taken away](#what-is-left-of-them-goes) after a while.
- `Crowd` on the world's `WGCathedralWorldComponent` has it act as if so many were there.

### Hounds

What the Coda made of people's pets. They have the names those animals had: `WGRemadeRisenEvent` for an animal taken
this round gives its name to the next hound, and the rest come from a list ([Voices](Voices.md#names-in-the-kennel)).

- Four to a pack. They run without a sound and in step, and their feet land together.
- They stop on the stroke in mid-stride, all four.
- **They go in together.** Whoever they hunt has them round about first, six tiles off. Then all four come at once: when
  each has its place, and 3 s after they set out at the latest.
- **A stranger is looked at, by all four, and that is all they do.** They never ask. Stand still for them with nothing
  in your hands and not bleeding, and in a quarter of a minute they go on. Walk about in front of them and they don't.
- **Say a hound's name within 10 tiles of it, aloud, and it stops,** sits, and looks at whoever said it for 10 s. Once
  for each hound for each visitor. The names are on their collars (examine, 8 tiles), the houndmaster calls them, and a
  crew may well know one.
- If the owner is there, it stays with them. It follows, it doesn't fight, and it can go home. It isn't well, and it
  isn't hostile.
- With the houndmaster stopped, they don't answer to anything and hunt alone.

### The watchers

The statues of the old station: inside the chapels' doors, in the nave's aisles, at the crypt stair. A kneeling figure
in plate armour, stone, or something with wings.

**They move only on the stroke.** While everyone alive on the world stands still, they stand up and walk: 4 tiles in the
four seconds, by the straightest way, toward the nearest visitor they can see within 10. Then they are stone again,
wherever that is, in whatever pose.

- **What it means:** the four seconds in which nobody else can hurt you are the four in which they come. One bell more
  and it is beside you. Next to someone as a stroke begins, it strikes once: 35 blunt, and a shove of 3 tiles.
- **It stops for eyes.** While a visitor [looks at it](Laws.md#what-nobody-saw) it doesn't move. Off the edge of the
  screen it does. Shut your eyes and you can't see that there is one there at all.
- Stone, it takes a quarter of any damage. On the stroke, all of it: 250. Only a visitor who moves on the stroke can
  hurt it then, and that is noticed.
- It can be pulled over (3 s, two people at once, with nothing in their hands) and then stays down for the rising. That
  is heard as a theft is. One alone finds out that it isn't fixed to the ground.
- **36:** two inside each chapel's door ([Floors](Floors.md#the-chapels)), six in the close round the church, two at its
  crypt stair, two inside the door onto its roof, eight in the passages of
  [the crypts](Crypts.md#below-it-is-the-other-way-round), where it is the only one you can hear and the one you can't
  see, and six in the nave's aisles. Those walk only while the Precentor fights, at every stroke there is in the nave.
  A chapel whose keeper is stopped keeps its watchers; the Belfry's keeper stops all of them, since there is no stroke
  to move on.
- Choir, returned and natives aren't looked at, and nobody who is locked in a cell or [hides](Land.md#somewhere-to-hide).
  A penitent isn't either, unless there is a weapon in their hand.
- **Build.** `WGStrokeWatcherSystem`: four times a second while the stroke is held, each goes straight at whoever it
  picked as the bell was struck, or back to where it belongs. No Numob: it has one thing to do. They are
  `WGCathedralWatcher` as well, so a fallen anchor's Vigil still wakes some of them for good.

## The Precentor

A boss, in the church's choir. It has been conducting since before you came, and it never leaves the church.

You see it from behind: a tall figure in white, arms up. Walk round it and you still see it from behind. It never speaks
to you, only to its own, and it doesn't stop on the stroke, because it is the one who gives it. When your part has the
tune it holds one open hand out behind it, toward you ([Sound](Sound.md#in-the-nave-they-look-at-you)).

**It has two hands, and each leads one side.** The left hand has the pews to the left of the aisle, the right hand the
pews to the right. There are two sides to a choir, and they take it in turns.

| Phase | Begins | What it does |
|---|---|---|
| Conducting | | Doesn't fight. The congregation sleeps. For anyone who runs in the nave, or is heard in it, it lowers the hand on that side, and those near enough to hear open their eyes and look |
| First verse | Attacked, the hymn stops, or it gets too loud in the nave: three shots, or a blast | "Again." One in six of those in the pews stand up, from both sides, and two thirds as many more at the end of each stroke. They move together: a third go for the nearest, the rest flank |
| Second verse | The first hand gives | That sleeve comes down empty. Everyone who is up from its side turns round, walks back to their seat through whatever is going on, and sits. "Again." The hand that is left does the work of two, three times as fast: in the nave the stroke comes every 24 s. On the four seconds of each, everyone there who isn't behind a column **or standing still** is thrown and gets 25 Drift |
| Last verse | The second hand gives | "From the beginning." The nave is as it was: everyone is back in their seat, whole, those you killed among them, and the first verse starts over with both sleeves empty. Then it turns round. There is nobody in the hood |

- **There are two ways to take a hand, and a crew can use both.** Each gives one at a stroke.
  - **Hurt it.** A hand gives as everything does here: once it has had 800 damage and somebody has looked at the
    Precentor for two of the four seconds ([Chapels](Chapels.md)). Until then nothing shows, and what it gets over 800
    is lost. If nobody looks it has both hands again, and always did. Which hand you hit depends on which side of it you
    stand.
  - **Hum on your turn.** The hand it holds out to you stays out, and everyone it leads stops where they are, turns
    round and goes back to their seat. On the next stroke it comes down empty, with no damage done and nobody looking.
    It makes no noise that the garrison hears, and no squad is called at that stroke. If the hand on your side is gone
    already it has the other one for you.
- **So nobody is quick.** It takes two minutes from the first shot, whether five people came or ten. With nothing but
  hums it takes about two as well, and three and a half for somebody by themselves, whose turn comes once in a breath.
- **What it looks like.** On each stroke all of them stop where they are, arms out, a foot off the ground, some of them
  a tile from your face. You have to look past them, at its hands. In the aisles the statues walk on that stroke too,
  and in the second verse they get three times as many.
- **It calls in the patrols.** "Beadles." Two squads as the fight begins, and one more at the end of each of the world's
  strokes but one that a hum has answered, with another for every 25 players on the Shard, for as long as there are
  squads with nobody to fight. They are inside the great doors four seconds later, wherever their round had them, and
  come up the nave at once: nobody who is called by the one who gives the stroke has to wait for it. If somebody looks
  at the doors they come in round about instead.
- **It teaches what it fights with.** A crew that has learnt on the road to stand still for the bell can stand up to the
  second verse with no cover at all.
- **Each hand takes its voices with it.** With one gone, half of the song stops: the two parts that sat on that side.
  With both gone nobody sings. The last verse is fought in silence.
- **There are two ends to the last verse as well.** The robe gives as the hands did: 800, on the stroke. Or this. Nobody
  is singing, but [the heads still turn](Sound.md#in-the-nave-they-look-at-you), at the same moments as ever, to whoever
  has the next part. When they turn to you, hum. All who are up let their arms fall, go back and sit down. The rest come
  in under you, and they sing the last chord, the one that is always left to the bell. While it lasts the nave has the
  light it has [as it is sung](Sight.md), warm to the corners, and everyone sees it with their eyes open. On the world's
  next stroke the robe falls by itself.
- **How a crew finds out that it can be hummed to.** Nobody did from the heads and the hand alone. So:
  - Everyone in the nave has a **Hum** button. It counts down to their turn, and glows for the 16 s that it is.
  - In the fight a line comes up over your own head each time it is your turn, and one over the Precentor when it has
    heard you, with what happens on the next bell.
  - Examining it says how many hands it has left, and when to hum.
  - The guidebook has both ways.
- **What the last hum costs:** 25 Drift, and the next one has your name. It is made under the ground out of the oldest
  name in the pews, unless somebody else gave the last beat. When the world comes up again you can go and look. It is
  conducting, from behind, and examining it tells you who it is.
- Its robe is empty all the way down. What is left on the floor is a robe and a baton made from a ship's aerial, once a
  round [one of its hands](Relics.md), and the key of the Reliquary, unless somebody has had it off its belt already.

Dead: the hymn stops, and the congregation fights as a crowd with no plan. There is another one there the next time the
world rises.

### What it should come to

Worked through on the church's own plan, with the piers for cover, squads coming up the nave on the bell, and the same
people as [in the chapels](#what-a-fight-should-come-to). Tune towards it.

| Who | 25 fighters | 50 | 90 |
|---|---|---|---|
| Five people, 30 to 50 in the pews, nobody else about | Four times in five | Half | One in five |
| The same, and two other crews making a noise elsewhere | | Four in five | More than half |
| Five people, 70 in the pews | Three in five | One in eight | Never |
| Five people, 100 in the pews | One in thirty | Never | Never |
| Ten people, 50 in the pews | Always | Five in six | Half |
| Ten people, 100 in the pews | | Two in three | One in three |

- **The pews decide it.** That is what they are for, and it is why somebody should go through the nave with [the
  icon](Procession.md), or carry bodies out of it, before anybody shoots. With no fighters left on the world and ten
  people in the pews, one person can do it alone. With 20 or 30 it takes two, and with 50 it takes three.
- **These were worked out when a hum only counted in the last verse.** It counts in all three now, so whoever hums does
  better than this. Shooting is as it was.
- **Humming is worth most to the fewest.** With 50 in the pews, three people against 25 fighters get to the end one time
  in four by shooting, and nearly one in two if one of them hums. Four people against 50 fighters: one in seven, and one
  in three. For five or more it makes next to no difference, but for what they see.
- It is for people who land about 30 damage a second. At 20 it comes down by a line and more: one time in three against
  25 fighters, and next to never against 50.
- With damage alone to stop it, 1,200 of it and a phase at each third, five people were through all three verses in 26
  seconds, and the second lasted eleven.

### How it is built

`WGCathedralPrecentorSystem`, on a clock of its own. It isn't on Numob: it goes nowhere and picks no target, and
everything it does falls on a stroke. `WGPrecentorComponent` has the verse, which hands are gone, and what each has had.

- **The hands.** Damage to it is cancelled and counted for the hand on the side it came from, half to each if nobody
  knows. So it has no health of its own for a gun to find. On a stroke, whichever has had enough gives once somebody has
  looked at it for 2 s, one to a stroke. If nobody looked, it is whole again.
- **The hums** (`WGCathedralPrecentorSystem.Hummed.cs`). `WGHummedEvent` is raised for a hum on one's turn. In the first
  two verses it marks a hand (`LeftSoothed`, `RightSoothed`), which gives as the next stroke begins, and in the last one
  it starts the close. `WGCathedralNave.Offers` says which hand it has for somebody, here and for the picture of it.
- **The button** is `WGActionCathedralHum`, given by `WGCathedralPewSystem.Hum` to whoever is in the nave and taken again
  as they leave. Its cooldown runs to `WGCathedralBreath.NextTurn`. `WGHumGlowSystem` is the glow. The emote does the
  same as the button.
- **Its back.** The sprite has one direction and `noRot: true`, so it is drawn for the viewer's screen and not for the
  way it faces. Each sleeve is a layer, up or hanging.
- **The nave's own stroke.** In the second verse there are three strokes to a breath in the nave, the last 4 s of each
  third, and every third one is the world's own. The ground's layer says so (`Quick`), and beadles, congregation,
  statues and hands all ask `WGCathedralStrokeSystem.HeldAt`. Whoever moves on one, after the first 0.75 s and with
  nothing between, is thrown and gets 25 Drift. Whoever is in the nave hears the bell for each, and sees the lamps dip
  before it, as they do for the world's.
- **How many stand up** is worked out as each verse begins: one in six of those who sit there, 20 at most, and two
  thirds of that again after each of the world's strokes, 30 up at once at most.
- **They are told where everybody in the nave is** every 3 s for as long as they are up. By themselves they see 10 tiles,
  and the choir is 28 from the last rows.
- **It forgets nothing in a hurry.** Only 10 minutes with nobody in the nave give it both hands back.

## Dissenters

Pilgrims who want to leave. One in each crypt passage, behind a loose panel, one on the roads who hums out of tune, and
one at the altar of each chapel that was turned last round.

- `WGStranger` with a dialogue (`WGStrangerDialoguePrototype`), started by the visitor or by them if someone unhunted
  comes within 3 tiles.
- They will hide up to 4 people in their cell (nobody searches it), tell one of: the way through the passage, the torn
  chapel's place, or which cell a prisoner is in.
- Ask one to come along: they follow (`MobCommand.Follow`), walking when you walk. Home alive (any station's grid that
  isn't the world), they pay 40,000 to the crew who brought them and tell you **one true thing**: when it rises next to
  within 5 minutes, or the spot if the Chapter House chose it, or the feast.
- They are cowards, not traitors. None of them ever turns you in.
- The one on the roads hums so that nobody notices them. On the Feast of Silence nobody sings, so they don't hum either.
- A beadle who sees one within 8 tiles calls out and comes for them, at a walk, for 12 s. One he reaches is taken back:
  they shut their eyes and go home. 20 s after the first call there may be another.
- **They have opened their eyes and can't get them shut again.** So they see the world as it is and nobody else they
  know does. They walk a little out of step, they say "I", and at the bell they stop because they are afraid to go on.
- Where they live the song doesn't carry ([Laws](Laws.md#where-the-song-doesnt-carry)), and their marks show the way
  there to those who look at the ground ([Sight](Sight.md#marks)).
- **Someone set free by the exchange** ([Strange](Strange.md#the-exchange)) is one of these in every way that matters.
  So is a pilgrim who has been played [their own recorder](Crypts.md#what-they-are-for). Two of the six passages'
  dissenters know which shelf one of those stands on.
- They live where they do to be near the shelves. They come down to listen.

## Tests

- `WGCathedralTimetableTest` (unit, 8 worlds): everybody is there, nobody moves on the stroke, and a turn later
  everyone is where they were. A file steps in off the edge by the road the hand has just lain on, and has room for
  two more. A chapel's squad is home when the hand is on it. Hounds run four together. Stand anywhere by a road and
  people pass, and it is never empty for long.
- `WGCathedralCrowdTest` (unit) and `CathedralCrowdTest`: what changes with how many have come, a dead squad is back on
  the stroke, each of them carries his own, four squads have all the outfits between them, and nothing is dropped for a
  gun.
- `CathedralSquadFightTest`: all five of a squad go for whoever it hunts and fire past each other, a shield is up on the
  way and down to strike, and the lantern stays in its hand. One that is fired at from further off than it can see comes
  without the bell, and so does one that stands waiting near by.
- `CathedralRemainsTest`: a dead squad lies there while a visitor is by, and is gone with its gear and the blood once
  they have left. A player's body, a thing somebody picked up and one that wasn't the squad's stay. Who got up from a
  pilgrim goes once nobody is near, and who got up from a player doesn't.
- `CathedralTimetableTest`: they come out of nobody's sight and keep to their lines, one who is taken from their place
  goes back to it, and the server's cleanup leaves them be. Nobody walks the lines of the dead while the world is up,
  and somebody new does once it is under, the beadles' first.
- `CathedralFullWorldTest`: a sleeper is put to bed in a village with everything they had, and can open the door that
  others can't.
- `CathedralHoundTest`: they stop for their name, once, hunt whom one of them hunts, and follow blood.
- `CathedralLampTest`: four lamps out make a stretch dark, something comes up there for whoever is in it, a squad
  stands before it, and somebody lights it when the hand lies over the road.
- `CathedralPrecentorTest`: whoever is heard in the nave is looked at, the third shot has them on their feet, first
  the one hand goes, then the other, then the robe, a stroke each and only while somebody looks. It is enough to come in
  on one's turn, once for each hand and once for the robe, and nobody has to look. The statues in the aisles are only
  stone between the nave's strokes. Two squads are in the nave within seconds of the first blow, and another after the
  next of the world's strokes.
- `CathedralPewTest.APlaceKept`: the button counts down to one's turn, glows on it, and is gone outside the church.
- `PreyTest` (module Remade): what the Shard wakes takes a pilgrim for a friend, and leaves one who is down where they
  are.
- `CathedralChapelTest.AKeeperStopped` and `TheTwoInsideTheDoor`, `CathedralLawsTest` (the statues),
  `CathedralFolkTest` (their looks) and `CathedralLoadTest` ([Plan](Plan.md)).

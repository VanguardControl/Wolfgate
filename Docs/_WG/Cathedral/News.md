# News, haste and violence

What the world notices and how word gets round.

**Decided:** it punishes haste and violence, and it is still a thing people can fight. Nobody on it knows what they
haven't seen, heard or been told.

## What players meet

A file of people comes toward you along the road with their eyes shut. You stand aside, and they go past close enough to
touch. Nobody turns. So you go on, a little faster, and behind you a step breaks its time. You look back. One of the
hoods has two points of light in it.

You can stop where you are, and wait, and they go out. If you run there are six. Then one of them lifts an arm and
points at you, and another one turns and starts to run, the only person on this world who is allowed to. You can catch
that one. If you don't, a bell rings, and then everybody knows.

## Ears and eyes

**Pilgrims hear. Beadles see.** ([Laws](Laws.md#3-they-walk-with-their-eyes-shut))

- A pilgrim walks with shut eyes. To them you are what you sound like. No robe, a rifle, a hardsuit's lights: nothing.
- When one has heard enough, their eyes open. From then on they see you like anyone. If there is nothing wrong to see,
  they shut them again.
- Beadles have theirs open all the time, and the Precentor. So does the ringer, whose window looks down two roads.
- So **a crew that walks and doesn't talk needs no disguise on the road,** only somewhere to be when a lantern comes.
  That is the first thing to be learnt here and the thing the world wants to teach.

## Suspicion

Each watcher holds a number from 0 to 100 for each visitor it has noticed.

`WGWatcherComponent`, on pilgrims, beadles and the Precentor, holds what each of them makes of each visitor.
`WGCathedralVisitorComponent`, on each visitor, holds how they carry themselves (`WGConduct`, worked out anew every half
second), the name of the place that is kept for them, and what they have been asked and have answered.

`WGCathedralNewsSystem` runs every 0.5 s and walks visitors, not watchers. For each visitor: the watchers near enough
hear them, and those with open eyes see them if `WGCathedralNewsSystem.Sees` says so. **A beadle's reach is 10 tiles,
and that of a pilgrim whose eyes have opened 7;** while the world is shut, 7 and 5. That is no further than a player
sees ([Plan](Plan.md#what-a-player-can-see)). Numob is asked only whether they can be seen (`SeesVisitor`), which makes
nobody an enemy. Walls and cloaks are in it, and light isn't. Through a wall somebody is heard half as far.

### What is heard

By everyone, eyes shut or open.

| What you do | How far | How much |
|---|---|---|
| Walk | Not at all | |
| Run in shoes | 10 tiles | 12 a second |
| Run barefoot | 5 | 12 a second |
| Walk in a hardsuit, magboots or armour that clanks | 8 | 4 a second |
| Speak | 8, or 20 through the megaphone in a suit | 15 a line, one line in 3 s at most: a word is let pass, the third line isn't. A right answer counts the other way ([below](#what-helps)) |
| Say a line back as a Harpy can, read a gauge out as an IPC can, knock on your shell as a Chitinid can | 8 | As much as a line |
| Whisper, or talk on the crew channel | 2 | 5 a line |
| Sign | Not at all | It answers a question as well as a word does |
| Honk a horn, in the hand or on what you ride, or squeeze a toy that squeaks | 8 | As much as a line. On the stroke, as a scream |
| Scream, howl, raise a warcry, blow a whistle, or give the alarm as a Rodentia or a Resomi can | 14 | 35, one in 3 s |
| Howl for your pack, as a Canine can | 60, as a gun | 35 |
| Sound the horn of a ship on the ground | 60, through walls too | 35 |
| Move or speak on the stroke | 14 | 35, at once: every eye near opens. Once a stroke, and the first half second is free |
| Drive | 30 | 15 a second |
| Sound the horn of a tank or an APC | 30, through walls too | 35 |
| Shove somebody of the world | 3 | 40, at once |
| Flash them | Whoever is flashed | 70, at once. Until it wears off they see nobody |
| Break a window, a door, a wall, a lamp or furniture, by a blow or a throw | 14 | 60, at once, for whoever's it was |
| Fire a gun | The gun's own reach (`MobGunHeardEvent`: 60 tiles, 15 if `Quiet`) | 100, at once, for whoever fired |
| A blast, a flashbang | 60. Every eye opens and looks there | 100, at once, for whoever's it was, from those within 14 tiles of them |
| Break a chapel | The whole world | 100, at once, for everyone seen near it |
| Hurt somebody of the world | 14 | 100, at once |

After a blast they take 20 s longer than after anything else to shut their eyes and go back to their line, and no beadle
tells them in that time that it was nothing. It belongs to whoever threw it, shot it or set it off
(`WGFightStatsSystem.WhoseBlast`), and so do the pieces it throws about, what falls out of it and what it sets off. What
goes off under somebody's foot, a mine or a wire, is nobody's. It is the same with a flash: a lamp that dazzles is held
against whoever has it in their hand, and one on the floor that goes off as somebody comes by against nobody.

### What is seen

Only by those whose eyes are open. Whoever wears a cloak that hides them from other NPCs is hidden from these as well:
nobody greets them, asks who walks or comes after them. What they do is heard all the same, and
[a hound](People.md#hounds) goes by its nose.

| Conduct | A second | Notes |
|---|---|---|
| Robe and hood, barefoot, walking | −4 | As if they weren't there |
| Robe and hood over shoes, walking | −4 beyond 6 tiles, +2 nearer | Somebody looks down |
| Robe and hood without what [the feast](Feasts.md#what-you-see) has everyone wear | −4 beyond 6 tiles, +2 nearer | A hand to the mouth, a mask, a light in a bowl |
| **Eyes shut,** walking, more than 6 tiles off | −4 | Whatever they wear ([Sight](Sight.md)) |
| In a procession, robed | −10 | [People](People.md#the-procession). In the gap, robe or none |
| In the line that is kept for you, at its time | −10 | [People](People.md#the-timetable). Robe or none. A beadle nods |
| A light of its own colour, not amber | | Seen from 14 tiles ([What you bring](Brought.md#your-light)) |
| No robe, walking | +3 | 10 s to a stranger, 23 s to hunted. 0 in the dark beyond 6 tiles: in [the hand](Laws.md#the-hand), or where [the lamps are out](People.md#the-lamplighter) |
| **Standing still,** nothing in the hands | −2 to a pilgrim or a hound, +1 to a beadle | Robe or none, and −4 as ever in a robe with nothing amiss. A pilgrim whose eyes have just opened shuts them again in 10 s. A beadle comes to ask; hounds can't, so they lose interest |
| Running | +12, robed or not | `InputMover.Sprinting`, moving, and by themselves. Whoever is carried, dragged or thrown neither walks nor runs. In line it counts as a walk where all of them hurry round [a ship](People.md#the-timetable) |
| Weapon in hand | +17 | Any gun, any melee weapon of 10 damage or more, a beadle's too. A lantern is fine |
| Hardsuit or armour | +6 | |
| Bleeding | +5 | |
| At the wheel of something with an engine | +15 | [What you bring](Brought.md) |
| In a mech | 100, at once | |
| Being an animal | 0 | Nothing is seen or heard of it until it hurts somebody |
| Carrying a body | 0 | The faithful do |
| Penitent with a mark, walking, unarmed | Never above 60 | Whatever they say, and whoever hears it. Violence takes the mark first ([Rooms](Rooms.md)) |
| Nameless | Never above 25 | [Rooms](Rooms.md) |
| Known face | Never below 40 | [Faces](Faces.md) |

Out of sight and hearing it falls 2 a second, 4 in Alms ([Feasts](Feasts.md)). Whoever comes upon one of theirs who is
down or dead stops there and puts 40 on the nearest visitor within 14 tiles. Each is found once, and not while they are
[out of sight](Land.md#somewhere-to-hide).

### What helps

| | For each one in earshot |
|---|---|
| A right answer ([Voices](Voices.md#call-and-answer)) | −30 |
| Kneeling when they call | −15 |
| Standing still through a stroke, with everyone within 14 tiles who has noticed you | −15 |
| A tune that ends on the bell ([What you bring](Brought.md#your-music)) | −30 |
| Something handed over (`MobOfferEvent`: food, a drink, a candle, a flower, cash) | −40, once each, for that one or their squad. A beadle who is after you takes nothing |

### What it comes to on the road

The rates were chosen for these sums. A patrol met head on has you in sight for four seconds. Whoever stands by a
chapel's door has you for eight as you walk up to it and in.

| At a walk, while the world is open | Past a patrol | In at a chapel's door | So |
|---|---|---|---|
| Empty hands, no robe | 12 | 24 | Nobody asks, unless you dawdle at the door. **A crew that puts its guns on its backs can walk to the church as it is** |
| In a hardsuit | 36 | 72 | Asked who walks. In the door, hunted |
| Bleeding | 32 | 64 | Asked, both times |
| A gun in the hand | 80 | 100 | One patrol is enough |
| Robe over shoes | 5 | 10 | Somebody looks down, and up again |
| Running past a pilgrim | 34, and barefoot 16 | | One pair of eyes for each one you pass |

A crew who are asked have been told the answer all the way there. What spoils a quiet evening is a gun in the hand, and
it takes seconds to learn.

### What they do

| Value | A pilgrim | A beadle |
|---|---|---|
| Under 30, unnoticed | Eyes shut, singing | Walks on |
| 30 to 70, a stranger | **Eyes open.** Stops singing, stands still, turns, looks. Shut again under 15 | Comes over and [challenges](#the-challenge) |
| 70 and over, hunted | Points, and the news starts | Attacks |

### The challenge

"Stand. Who walks?"

There is a right answer, and it is the name of the place kept for you ([Laws](Laws.md#4-there-is-always-a-place-kept)).
Pilgrims have been calling you by it all along the road. Say it aloud, in any sentence, within 8 s.

| Answer | What happens |
|---|---|
| The name kept for you, or your own if it is on the Wall | "Walk on, { $name }." Suspicion to 0, and this squad won't rise above 30 over you for 5 minutes |
| Anything else said | "There's nobody called that." +30 |
| Nothing | "You have a name. Say it." +20, and 8 s more. After that, "This one isn't kept," and they are on you |
| You move off | +30, and they come after you |
| You run | Hunted |

- One name for each. A crew where one has listened and the rest haven't can be told: anyone may call out somebody else's
  name for them, and it counts.
- A nameless visitor is never asked. A penitent with a mark is asked and may answer "Penitent." If they say nothing, or
  the wrong thing twice, it is "Walk on, penitent." all the same, but the squad keeps its eyes on them at 60.
- One challenge at a time for each squad. They don't ask twice in 5 minutes.
- A squad that has noticed somebody stands at its posts, where it was when it did, until it fights, is sent off or goes
  back to its round. Noticed on the stroke, it stays as it stands and asks when that is over.

### Who isn't judged

Choir members, returned players and natives are never in `Known`. A Choir player who hits a pilgrim isn't hunted, but
the beadles within 10 tiles turn and stare, and the other members on the world are told who it was.

## From suspicion to a fight

Numob decides who is an enemy; this only rules on it. Beadles and hounds have `MobRules` with `OnSight`, players are
hostile to their faction, and `WGCathedralNewsSystem` answers `MobJudgeHostileEvent` for every watcher:

| Who | Ruling |
|---|---|
| One of the Choir, a returned player, a visitor with nobody in their body | `Ignore` |
| A visitor under 30, or down, or asleep | `Ignore` |
| A visitor by [a lit icon](Rooms.md), with no weapon in hand | `Hold` |
| A visitor under 70, or anybody [on the stroke](Laws.md#2-on-the-stroke-everyone-stands-still) | `Hold` |
| Any other visitor | None: they engage |

Once a squad's number for somebody reaches 70, all of the squad are told where they are (`Report`, kept for a minute). A
pilgrim whose number does starts the news.

## How it travels

1. **Point.** The pilgrim stops, turns, and points at the visitor. Every pilgrim within 4 tiles opens their eyes and
   makes as much of them.
2. **Tell.** One of those who know, the one furthest from the visitor, takes the job `Tell`. They run, at 4.2 tiles a
   second, to the squad they can be at soonest within 60 tiles, else to the Belfry. The rest stand where they are and
   look, until they have been calm for a while. One runner for each visitor at a time.
3. **Told.** A beadle: the whole squad gets a `Report` at the place the runner **saw** them, not where they are now.
   Noise at that place rises by 10. They come at a walk. Whoever they find there starts at 50 with them: enough to be
   [asked](#the-challenge), not enough to be struck.
4. **The bell.** Whoever ran to the Belfry climbs for 8 s and rings it: three blows as hard as it will take, two stopped
   by hand and the third let ring, and not in time. If a returned player has the ringer's post, they are told instead,
   and it is theirs to ring. The stroke at the end of each breath is the same bell, struck softly.
   **The alarm is the only thing on this world that is off the beat.** Then for 5 minutes:
   - every squad knows the places told, noise 30 at each;
   - **every eye on the world is open;**
   - every watcher that sees any visitor without a robe starts them at 50;
   - the office stops and [the alarm is sung in its place](Sound.md#the-alarm), everyone on the road goes home, and the
     sleepers in [the crypts](Crypts.md) hear twice as far;
   - **every light of the world's own is red and at half its strength,** lamps, windows and wells, so it is seen by
     whoever didn't hear it, and from space as well ([Orbit](Orbit.md)).

   No second alarm for 5 minutes after. With the Belfry broken there is nothing to ring, and nobody runs there.

**Catching the runner.** Hurting or killing one ends the news but is itself seen. They stop for whoever stands right in
front of them, and 2 s of that, or taking hold of them, ends it without a sound: they sit down and shake for 5 minutes.
Hand them something (`MobOfferEvent`: food, a candle, cash) and they forget you.

Runners cry out as they go, at speech range: "Awake! One awake on the Zeta road!" Other visitors hear it too. Awake is
the worst word there is here.

**On the stroke the runner stops as well,** in the middle of the road, for four seconds, with the word in their mouth.

## Blood

`FootPrintsSystem` and puddles are here already. What is new is reading them.

- `WGCathedralHoundSystem.Blood`: for each bleeding visitor, a point every 3 tiles on the ground, kept 5 minutes, at
  most 60 to a visitor. Points under water (the marsh) aren't kept.
- A pack within 20 tiles of a point follows them newest-ward, 2 points at a time, without a sound, and is as any pack
  when it sees them ([People](People.md#hounds)).
- Bandaged, the trail stops where they did it. Bleeding into the marsh loses the hounds.
- No Kennel, no trails read.

## Ways to fight all the same

This must not be a stealth level with a failure state. Loud is a plan:

- Beadles come to the noise, so noise somewhere else empties a chapel.
- The garrison is finite and doesn't refill. A crew that kills forty has forty fewer in the way of everyone.
- The alarm lasts 5 minutes and then they have to see you again.
- With the Belfry down and the runners stopped, a firefight at one chapel stays there.
- **The dark comes round to every road** once in seven minutes, and lies across the close as it does.
- **They stop for the bell and you needn't.** Four seconds in every breath to reload, cross, or be gone.
- **They come in on the bell too** ([People](People.md#the-garrison)). Each squad sets its lantern down with a knock,
  just out of sight, and stands. You can count the knocks, and you know when. Be gone by then, or be ready. Shoot at one
  and it comes at once, and so do those that stand round the same place.
- **They never run, and they fire together,** every four seconds. You can walk away from any of it but the hounds.
- **Every shot is heard again** across the world a breath later ([Laws](Laws.md#6-what-is-done-here-is-done-again)).
  Fire at one side, then attack the other.

## Showing it

Players must be able to read why. No bars, no icons.

- **Eyes.** Two points of light in a hood. Each is one person who has heard you, and they can be counted to the edge of
  the screen. They are a layer of their own, unshaded (`WGPilgrimLayer.Eyes`), and show while
  `WGPilgrimComponent.EyesOpen` is set.
- Before that: a pilgrim about to open theirs (20 and over) stops humming, in the middle of it. The road goes quieter
  round you, and all but silent once everyone near has stopped. Beadles stop at 20 too, although their eyes are open
  already.
- **Your own torch.** Amber while nobody minds you, its own colour while anyone does ([What you
  bring](Brought.md#your-light)). The rest of your crew see it too.
- Hunted: the point, the cry. Popup once: "They know you're awake."
- Robes that stop working say why: "You ran.", "They saw the gun."
- To the Choir, who see faces, an open-eyed pilgrim is one who has stopped smiling ([Sight](Sight.md)).

## Edge cases

- **Mechs and vehicles** from visitors: vehicles are +15 and heard at 30 tiles. A mech is hunted on sight.
- **A sentry gun, or a drone that shoots,** is somebody from its first shot on. It is known and hunted as anyone is who
  fires, and no more asked for a name than a vehicle is. What it does is held against whoever stood beside it when it
  was set down: the marks they had are gone, and its dead are theirs ([Faces](Faces.md#the-tally)), also if it has been
  packed up by the time they die.
- **A vehicle with an inside of its own** (an APC, a tank) stands for whoever is in it: it is what they see, hear and
  hunt, and what is done from inside is laid to it. Nobody asks it for a name. Whoever gets out is as well known as it
  was, and what they had made of somebody goes in with them. With one of the Choir aboard it is theirs.
- **A player who is an animal** isn't asked for a name, and nobody minds how it goes or what it says. What it does to
  somebody counts.
- **A ship's guns** don't fire below orbit, here as anywhere.
- **A visitor who joins the Choir** is dropped from every `Known`.
- **Mobs the server has put to sleep** (nobody near) notice nothing. Runners stay awake: `NPCStayAwakeEvent`. The
  pilgrims of [the timetable](People.md#the-timetable) hear and count although their brains are asleep, since this
  system does it for them. Their eyes opening is what wakes the brain.
- **Known is trimmed** when a visitor leaves the world.

## Tests

- `WGSuspicionTest` (unit): past a patrol met head on, past an open pair of eyes, who hears what from how far, and
  when a line names somebody.
- `CathedralNewsTest`:
  - `NoticedOnTheStroke`: a squad that notices somebody while the bell rings stands as still as the others, and asks
    once it is over.
  - `WhoWalks`: the kept name satisfies them, said or held up on paper. Another is asked for again, then attacked. A
    penitent is asked and never attacked, whatever they say. The Choir is never asked.
  - `TheyFireTogether`: every shot falls in a volley.
  - `NewsTravels`: a pilgrim who wonders about somebody stops humming before they open their eyes, and hums again once
    it was nothing. With enough suspicion they run to tell a squad, which comes. A held one tells nobody. The bell
    opens every eye. Beadles stop humming too, and once there is nobody left to mind they all take it up again.
  - `WhatTheySay`: a beadle has a word with somebody who runs, once, and has one of its own with open eyes shut them.
  - `TheyComeInOnTheBell`: squads sent to a noise stand short of it until the bell and go in together as it ends.
- `CathedralViolenceTest`:
  - `AGrenadeAShoveAndAWindow`: every eye in earshot opens at a grenade. Nobody knows whose it was if they were far off
    by then, and the dead are held against them. Those beside whoever sets off a flashbang do know. A mine is nobody's.
    A shove is minded, and so is each kind of thing that is broken by hand. Both cost a penitent the marks and give
    somebody without a name theirs back.
  - `AHornAWhistleAndAFlash`: a horn is a word and a whistle a scream, both come back from across the world, and a pen
    does neither. Beadles who are flashed know by whom, and see nobody until it wears off. A Canine's howl is a scream,
    and the one for its pack is heard far beyond that and comes back as well.
  - `WhatFliesOff`: a grenade that throws pieces is heard, one that only opens isn't, and whoever is hurt by either
    knows whose it was. A lamp in the hand is somebody's flash and one on the floor nobody's.
  - `AGunThatStandsByItself`: a sentry gun is known by its first shot and hunted, and what it does falls to whoever set
    it up, also once it is gone.
- `CathedralNoticedTest`: pilgrims who have noticed somebody stand where they were and look at them. Of those who hunt
  somebody only the one who runs to tell leaves.
- `CathedralCloakTest`: with a gun in their hand and a cloak round them somebody stands before a squad, and nobody
  minds, asks or greets them. A hound knows that they are there.
- `CathedralHornTest`: a warcry, and the horns of what somebody rides, of a ship on the ground and of a vehicle with a
  crew, are heard as far and count as much as the table says, and come back from across the world. So do two races'
  alarms and a knock on a shell. A megaphone carries a word further, and what is signed isn't heard.
- `CathedralStrokeTest`: they take one thing from each visitor, a runner can be bought off or stood in front of, and a
  body is found once, whoever is nearest being taken for whoever did it.
- `CathedralHidingTest`: in a bag somebody isn't seen, and no statue strikes them. A body down a well is found once it is
  out of it. A beadle who saw somebody get into either has them out again, from under a lid too.
- `CathedralEdgeTest.StavesAndNames`: clients are told of staves they can't see, before they come down.

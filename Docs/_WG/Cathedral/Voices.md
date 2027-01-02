# Voices

Everything anybody says on the world, and why. The words that are used now are in the Fluent files
(`Resources/Locale/en-US/_WG/Cathedral`), where many have been made plainer since. Change them there.

## How they talk

- **Calm and whole.** Full sentences, 4 to 14 words. Nobody here is in a hurry, frightened or mysterious on purpose.
- **About small things.** Bread, beds, cups, stairs, being on time. The wrongness is what is left out: nobody asks a
  question they don't know the answer to, and nobody says "I think".
- **They were crews.** They talk about ships, watches, berths and relief, as people do who had never lived on ground
  before.
- **They agree.** Two pilgrims never tell you different things. If one says the bread is warm, it is always warm.
- **They never name what they serve,** say who is missing or explain a law. Asked, they answer something else.
- **Not:** thee and thou, prayers, blessings, gods, riddles, threats, laughter, rhyme, "forever", "eternal", "soul".
- Only beadles give orders and only runners shout. The Precentor has two lines.
- Dissenters talk differently, and it is the first thing you notice. They say "I", "maybe" and "sorry", and lose their
  thread.

## Call and answer

Law 5 ([Laws](Laws.md#5-there-is-a-part-where-you-join-in)). The same twelve in every round, so whoever learns them has
them for good. Answers are 3 to 6 words, since people type them while walking.

| | Call | Answer |
|---|---|---|
| 1 | Who keeps the lamp? | It is kept. |
| 2 | What is the hour? | The same hour. |
| 3 | Is there room? | There is always room. |
| 4 | How far is it? | As far as you walk. |
| 5 | Did you shut the door? | There was no door. |
| 6 | What did you leave behind? | Nothing that was mine. |
| 7 | Who comes after you? | Whoever came before. |
| 8 | Are you cold? | Not since. |
| 9 | Were you asleep? | I was listening. |
| 10 | What does it want? | It wants for nothing. |
| 11 | Whose voice is that? | It is ours. |
| 12 | Where does it end? | It goes round. |

**There is a thirteenth, and nobody answers it.** "Who is missing?" When it is said, both pilgrims stop, wait the length
of an answer, and walk on. A visitor who says the name of the place kept for them has answered it, and it is as if they
had sat down in their seat ([Laws](Laws.md#4-there-is-always-a-place-kept)): the song asks them. Nothing tells anyone
this.

**And there is a word they answer to.** Say the name of the Coda aloud, and everyone in earshot says "Here."
([Laws](Laws.md#the-word)).

Answered right: "Walk on." Half right, by kneeling: a nod. Not answered: nothing at all, and they stand a moment longer
than they should.

## On the road

NPC pilgrims to nobody in particular, every 20 to 60 seconds, and the same line all over the world in the same second.
These don't count as something happening to anyone. Three in ten are lines this round's dead really said
([Returned](Returned.md#murmurs)). The rest are the 30 lines `wg-cathedral-road-1` and on in `voices.ftl`: ships, beds,
bread, a sister who writes, a brother who is out looking. They are things people would say aloud, not sayings. A line
isn't said twice within 10 minutes.

A few are only said where they are true:

| Line | When |
|---|---|
| There are { $count } of us on this road. | Everybody within 15 tiles, you as well, and one more. It is the only line whose words aren't the same all over the world. Everyone's number is right but for one |
| They were tired. They're at { $village }. | To a visitor, near where [somebody of theirs fell asleep](People.md#whoever-falls-asleep-is-put-to-bed) |
| Mind, it's coming over. It's only the steeple. | 4 to 8 seconds before the hand is over you |
| It'll be over the Cells by now. They'll be asking. | While it is |
| Mind the ones who are waiting. | On the close |

## By name

The place kept for a visitor has a name, and pilgrims use it: from the third breath after landing on, by one who hasn't
said it before, whenever nothing else has been spent on that visitor in the breath ([Laws](Laws.md#one-thing-a-breath)).

| To someone given another's place | To someone whose own name is on the Wall |
|---|---|
| { $name }. You're late. | { $name }. You're back. You weren't gone a moment. |
| There you are, { $name }. We'd started. | We told them you'd come back for your things, { $name }. |
| Your bed's made up, { $name }. | { $name }. It was quicker for you this time. |
| We kept your cup, { $name }. | You left the door open last time, { $name }. |
| { $name }. And still in your travelling clothes. | Same place as before, { $name }. |
| Mind your step, { $name }. It's opening. | |
| We told them you were only slow, { $name }. | |

## Beadles

| When | Line |
|---|---|
| Challenge | Stand. Who walks? |
| Right name | Walk on, { $name }. |
| Any other name | There's nobody called that. |
| No answer | You have a name. Say it. |
| Wrong a second time | This one isn't kept. |
| They attack | Out of step. / Hold still, it's nearly over. / Come and sit with us. |
| They lose somebody | Gone on ahead. Keep walking. |
| They have them again | There. |
| One of them falls | There's a place. / Close up. |
| To someone running | There's no hurry here. |
| To a pilgrim with open eyes | Shut your eyes. It's nothing. |
| To a crew with [the hymn](Procession.md) | We'll walk with you. / We can wait. It'll stop. / Mind the lamp. It'd be a shame if it went out. |

## Those who stand in the close

They don't speak. Look at one ([Land](Land.md#the-close)):

| Who | Text |
|---|---|
| Any of them | { $name }. Waiting to be asked in. |
| Someone who died this round | { $name }. Only just here. |
| One of your own | { $name }. That one is you. |

## The runner

The only one here who is allowed to run. What they shout is the worst word there is on this world:

- Awake! One awake on the { $road } road!
- Awake by the { $chapel }!
- They're awake! They're awake in the yard!

## The keepers

| Who | Says |
|---|---|
| Bell-ringer | Not yet. / Not yet. / Now. (Said under the breath, in time, and always right) |
| Blowers | In. / And out. |
| Washer | Other arm. / There. You'd not know. / This one thanked me. |
| Houndmaster | Calls the hounds by the names they had: { $pet }. { $pet }. Good. |
| Turnkey | It's only shut. It isn't locked. / Nobody's ever asked for the key. / Through a door bolted from the inside, each time the hand comes over: Ready? / No hurry. |
| Shipwright | She'll fly. She doesn't know yet what happened to her. |
| Lamplighter | That one again. / Somebody's been here in a hurry. |
| Mason | Hull plate, starboard side. It cuts well. |

**The Precentor** never speaks to anyone. It says "Again." whenever it breaks off, which is at each phase and each time
a visitor falls in the nave, and once, at the start of the last phase, "From the beginning."

## The Chandler

Walks down the steeple putting out its candles ([Steeple](Steeple.md#the-chandler)). The number that is left, at each
one, whether anybody is there or not. Then, to someone who walks down with them, one of these. None twice in a rising.

- You can carry the pole for a bit. Not by that end.
- I did the stores, before. Rope, lamp oil, biscuit. It's the same work.
- That one's always slow to go.
- It's more steps down than up. Don't run, that's all.
- I don't look out. I've seen it.
- They'll all be home by the time I'm down.
- People ask me how many are left. Nobody asks me to stop.
- You'll want to be away before the bottom one. Or you won't.
- Somebody has to do the last one. It's me, so that's all right.

| When | Line |
|---|---|
| One was put out before its time | Not yet, that one. |
| One was lit after it | That one's done. |
| Made to sit down | What was I at? |
| A ship ties up at the top | Somebody's in. |
| The last candle | Nothing |

## Dissenters

One of them, in the cell behind the panel. The dialogue (`wgStrangerDialogue`):

> **You're awake.** Sorry. Sorry, come in, shut that. They don't look in here. They can't see the panel.

| You say | They say |
|---|---|
| Who are you? | I was a cook. On the, on a hauler. I think it was a hauler. I've stopped shutting my eyes. It's awful out there. Is it always that colour? |
| How do we get out of here? | There's a chapel with no roof, right at the edge. There's nothing behind the door. Go through it anyway. Somebody marked the way, low down, look at the kerbs. |
| Is one of ours being held? | In the Cells. { $cell }. There's a bar in every one of them that comes out. They don't tell you that. I'm telling you that. |
| What happens at the bell? | You stop. Please stop. If you stop they go right past. |
| Come with us. | Now? Like this? ... Yes. Yes. Don't run. I'll keep up if you don't run. |
| We can't take you. | No. No, that's all right. I've got the bread. |
| (The word is said near them) | Don't. Don't say that here. They'll think you mean them. |

The one who sits by the road has no panel and no cell to speak of: "You're awake. Sorry. Sorry, stand this side of me,
would you." And, asked anything: "I hum, and they go past. I don't think it has to be the right tune."

Aboard a ship that has left: "It's gone quiet. Maybe it was only ever quiet." Home: "I don't know how to sleep in this.
There's nobody breathing."

## On the shelves

What the recorders in [the crypts](Crypts.md) say. They are people from forty ships on ordinary days. Three rules:

- Nothing on them is odd, sad or a warning. If a line would give a shiver by itself, it is the wrong line.
- They are all disagreeing with somebody, or about to, or with themselves.
- Some stop in the middle. The recorder had come round to where it began.

1. That's my chair.
2. No, the other left.
3. Who's had my spanner? It had tape on it.
4. I'm only saying, if we'd gone Tuesday.
5. Seven. No. Hang on. One, two,
6. You can't put that in soup.
7. You can put anything in soup.
8. It does that. It's always done that.
9. Is that a light or a reflection?
10. Three sugars. Three. I've been on this ship a year.
11. I don't hate it. I just don't want it on my plate.
12. What's this one do? Don't touch it. What's it do, though?
13. I'd come back as a cat.
14. You wouldn't last a day as a cat.
15. You snore. You do. I've got a recording.
16. Read that back to me. I was hoping you'd remember it.
17. My sister says hello. She says some other things as well.
18. I'm not cross. Do I sound cross?
19. Happy birthday to you, happy, no, start again, he was early.
20. That's not how it goes.
21. I can hear you chewing from here.
22. Whose turn is it? It's always mine, apparently.
23. I had a dog like that. Well, smaller. And brown.
24. Say it again, slower, and pretend I wasn't listening.
25. If it's stuck, hit it. Not there.
26. I've got a good feeling about this one.
27. You said that last time.
28. Can we have something on that isn't singing?
29. I'm telling you, it was a whale.
30. Left a bit. Your left.
31. Swap with me. I'll do Thursday. Go on.
32. It's not a loan if you don't give it back.
33. I don't want to talk about it. So what happened was,
34. There's a draught. There can't be a draught.
35. I'll have the window.
36. We're not lost. I know roughly where we are.
37. Who wrote this? I can't read this. Oh. I wrote this.
38. One more hand and then bed.
39. I've never liked that picture.
40. Right. What have we forgotten?

**The six from the roads.** Three lines on the box, and what its owner says at the second.

| | On the box | Then |
|---|---|---|
| The joker | Knock knock. Go on. Knock knock. / It's funnier if you do the voice. / You're laughing. I can see your shoulders. | That's me. I used to be funny. |
| The grumbler | It's cold, this. / I said it would be cold. / I'll eat it. I'm not saying I won't eat it. | It was, though. It was cold. |
| The singer | La la, no. La. No. / I know it's flat. I like it flat. / You don't have to listen. You're in the next room. | I've been getting it right for years. I hate getting it right. |
| The one with the plant | You've got a new leaf. Look at you. / I don't talk to it. I talk near it. / Who's watered this? | Who's been watering it? |
| The one who bets | Ten says it's raining when we get there. / Fine. Twenty. / That isn't rain, that's condensation. | He still owes me twenty. |
| The one who writes home | Dear Mum. No. Dear both. / Tell them the food's good. It isn't. / I'll finish it tomorrow. | I never finished it. |

## Notices

What everyone is told is a few words in large letters, with no heading and nothing under them
([Rising](Rising.md#warnings)). The rest is plain, for people deciding what to do: digits, no voice.

| When | Text |
|---|---|
| It is coming | **It is coming.** |
| It is there | **It is here.** |
| It will sink | **It is leaving.** |
| The same, to those on it | **You have 5 minutes.** |
| It didn't come | The bells have stopped. |
| All six chapels gone | The singing has stopped. |
| On the ground, a minute before | The bell doesn't stop. |
| It sinks, to those on it | The sky goes black. |
| At the helm, before entering its orbit | The { $planet } comes and goes. Anyone still on it when it sinks goes down with it. |
| At the rift, no Choir at the helm | The rift won't open for your pilot. It only opens for the Choir. |

## What you are told, once each

Small text over your own head, never a window. Each comes the first time it matters, and never again that round. None
comes within 4 seconds of the last (`WGCathedralHintSystem`), and the Choir get none.

| When | Text |
|---|---|
| You first stand on the ground | Shut your eyes. |
| Your first stroke with someone in sight | Everyone's stopped. |
| Your torch turns | Your light's gone the colour of the lamps. |
| You moved through one and were noticed | You're the only one moving. |
| The first pair of eyes to open | That one heard you. |
| Hunted | They know you're awake. |
| You first shut your eyes | Oh. |
| You first come among those who stand in the close | They make room for you. |
| You first see who is walking your line | They walk like you do. |
| You said the word, and it didn't catch | The word comes out whole. |
| You stop playing, off the bell | They're waiting for the rest of it. |
| Your turn, in the nave, from the nearest sleeper | This bit's yours. |
| Your own words come back | That's what you said. Word for word. |
| The Long Road, sixth time | You've passed this stone before. It's the same name. |
| The Long Road, twentieth | Walk. |
| Your own name on a stone | That's you. |
| A robe that has stopped working | You ran. / They saw what you're holding. |
| You take hold of the ringer's rope | It pulls. |
| You get through a chain, a bolt, a gate | You're through it, but it's still standing. |
| It falls | It gives way. |
| You come back, and it is whole | There isn't a mark on it. You were sure somebody had cut this. |
| All six chapels gone | It's stopped. |
| Waking in a bed you didn't get into | You're in bed. Your boots are by the door. |
| Waking from sleep, by the rising | You dreamt of a table laid for nine. You were the last to sit down. (One of five, `beds.ftl`.) |
| Your things in the pigeonhole | It's been wiped clean. |

## Papers

Found in cottages, cells and the pockets of the dead, on `WGLostWorldsScrap` like the others. Each is in one hand.

**A letter, folded small.** "Dear Ana, I have had all your letters. They are in a box under the bed and I know there are
eleven, because I count them. I can't read them here. You have to open your eyes to read and I have got out of the way
of it. I expect you are asking when I'll be home. Please don't send any more. I can tell when one comes and I don't like
how much I want it."

**A page from a mason's book.** "North wall, courses 1 to 9: *Perdita*. Courses 10 to 14: *Long Acre*, port side only.
Lintel: a keel, no name found. Door: cargo hatch, *Sixpence*. Well: airlock, inner. We have had to stop at course 20
until something else is lost."

**A bill of fare.** "Bread. Bread for those coming. Bread for the one who isn't here. The table is laid for one more
than there are, and if someone sits there it is laid again."

**The washer's register.** "Forty-one today. Thirty-eight were quiet. Two asked for the time. One thanked me, and I have
thought about it since, and I have asked to be moved to the lamps."

**A note under a loose stone.** "To whoever finds this. Your hands will be cold and you'll want to go back out. Don't.
Count the bells. When you've counted a hundred and nobody has come, someone will. That was me. I came for the last one.
I'm sorry I was late, I had to walk."

**A lamplighter's note.** "Lamp 9 on the Delta road is out again. Nothing wrong with it. It's out whenever I come and
lit when I look back. I have put it down as lit."

**A page from a flight log, from no ship on any list.** "0400. Landed to look for the other ship. 0410. Found the other
ship. It's been here for years. 0412. It's ours. 0415. The captain says we'll take off and not speak of it. 0416.
There's a cup of tea on the console in there and it's hot."

**A letter that was meant to be found.** "Mum. I'm all right. I know what it'll look like when they bring you this. I
had a good look round before I decided, like you'd have told me to. It isn't what they say. There's a bed and there's
work and nobody's on their own. I was tired before, and I'm not tired now. If somebody comes and says they can get me
out, please say no. I love you. I'm not cold."

## Names in the Kennel

The hounds have the names of the animals the Coda took this round, off their collars. When there are too few, these:
Biscuit, Major, Tuppence, Old Jack, Button, Soot, Mrs Pell, Rivet.

**There is also a cat.** It isn't one of the pack and nothing hunts it. It sits on the wall and watches the road, and
its collar says HARROW. (A log in the lore book: "Okafor says there never was a cat. I remember the cat.")

## Tests

- `WGCathedralVoicesTest` (unit): there are twelve calls with their twelve answers, no two alike, and nobody says a
  line of more than 90 characters (`voices.ftl` and `news.ftl`).
- `WGPlainWordsTest` (unit): what an accent makes of an answer can still be made out.

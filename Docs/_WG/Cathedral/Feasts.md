# Feasts

**Decided:** each rising keeps one feast. It takes the place of the bell's hours.

## What players meet

Whoever lands is told in a few words what is different: "Everyone has a paper face." Each is one rule for the whole visit
that changes how a crew would do it. Nothing says so beforehand ([Rising](Rising.md#warnings)), and crews that have seen
one before know what to bring.

**Each bends one of [the laws](Laws.md).** So the feasts aren't seven more things to learn: whoever knows how the place
works on an ordinary evening sees in one look what is different tonight.

## The seven

| Feast | The rule | The law it bends | Good for | Bad for |
|---|---|---|---|---|
| **Silence** | Nobody sings and nobody speaks. Any word aloud, a player's too, is heard at 25 tiles and gives 40. **The stroke makes no sound.** It has to be seen coming: the light, the ash, everyone stopping. Two who meet on the road stop, wait the length of a call and the length of an answer, and go on. In the nave the heads turn to you at your turn as they do on any night ([Sound](Sound.md#in-the-nave-they-look-at-you)), and there is no tune. Radio still works | 2 and 5. No calls are given | Signs, whispers, planning | Talkers. Cries for help |
| **Lamps Out** | Every lamp and window is dark and no light comes up from below. You see as far as your own light goes, and they 6 tiles at the most. A lit torch is seen at 20, off the edge of your own screen. **With your eyes shut the lamps are all lit,** and the road is as bright as ever. The [steeple](Steeple.md) alone goes on burning | 3 | Sneaking. Whoever dares shut their eyes | Finding anything. Breaking a chapel: a part has to be looked at from 3 tiles, not 10. Remade come up on every road, as they do where [lamps were put out](People.md#the-lamplighter) |
| **Masks** | Everyone goes masked, and masked people are let be: a mask counts as a robe. **No one asks who walks,** and nobody is called by any name | 4 | Coming as you are, with a mask | Knowing who is who. Members don't show each other either |
| **Open Graves** | Every sarcophagus and grave stands open. **The stones go up on the first breath and don't come down.** The dead walk the graveyards and the crypts, never the roads, and go past whoever lies in a grave | 1 | The roads, which have half the beadles. Hiding: every grave is open | The crypts |
| **Ashes** | Ash falls thick, and **it isn't called home again:** it lies where it falls. Sight 6 tiles, prints stay in it till the world sinks, hounds follow anyone's, not only blood. **One line of prints is being made by nobody,** a step at a time: yours ([People](People.md#the-timetable)) | 1. The wind only goes out | Hiding from guns. Following somebody | Going back the way you came |
| **Alms** | The pilgrims give and ask. Suspicion falls twice as fast, and **every right answer is worth two.** Give one something and they'll do you one turn: send whoever is after you the wrong way, unless you're in sight, or show you the way to a chapel. For 3 minutes nobody wonders about you, whichever it is. The doors ask no Toll | 5 | First visits. Dissenters | Thieves: taking anything is 100 suspicion |
| **Names** | **They call everyone by their own name,** and the names of the dead as they pass. The right answer to a beadle is your own name, and then they have it. Nobody can be nameless. Portraits hang for everyone who has ever hurt them. Cross [the close](Land.md#the-close) and each of those who stand there says theirs as you pass, quietly, from bare ground | 4 | Finding a friend | Known faces, and people who would sooner not be |

## What you see

**Each feast can be told from one screen of road,** within a minute of landing, with nothing said:

| Feast | On any road | With your eyes shut |
|---|---|---|
| **Silence** | Every pilgrim walks with one hand held over their mouth. The beadles too | A hand to their lips, as people do outside a room where a child has gone to sleep |
| **Lamps Out** | Nothing past the end of your own light. The beadles carry no lantern: you hear [the staves](Sound.md#from-past-the-edge-of-the-screen), and the ash jumps at the end of your light, and that is all you get. No lamp says where [the hand](Laws.md#the-hand) is | An ordinary evening |
| **Masks** | Paper faces in the hoods, all of them made with care and all a little too large. Look at one: "A paper face. It is meant to be { $name }." **They are the faces of whoever is ashore tonight,** in turn, so a crew learns from them who else has come. Now and then it is yours | The same people, holding the masks in their hands by the string, on the way home from something |
| **Open Graves** | No stones by the roads. Every grave is open and lit, both sides of the road, all evening. In a yard the stones stay, since people hide behind them, and a grave lies open at the foot of each | A bed made up in each, with the sheet turned down |
| **Ashes** | The ground is pale, the air is thick, and you can see six tiles. The road is trodden with bare prints, all one way | Blossom, coming down like snow, and it lies where it falls |
| **Alms** | Each carries a bowl in both hands with a stub of candle burning in it, so a file is a line of lights. By one lamp in three lies something that somebody has left: a loaf, a cup, a tin | Baskets, and long tables by the road |
| **Names** | The names on the stones are alight, amber, and go up with the stones as the world opens. One is white, and it is [yours](Laws.md#white-light), spelled right | The paper lanterns have names written on them. Everyone you meet wishes you good evening by yours |

- One layer on a pilgrim does four of them: a hand, a mask, a bowl with a light, or nothing. It goes on whoever belongs
  to the world, and on a visitor in a robe it doesn't, **so on three nights of the seven a robe alone fools nobody
  within 6 tiles.** Hold a hand to your mouth (an emote), carry a light, wear any mask.
- The windows of the church and the chapels take the feast's colour as well.

Never on this list: anything that shuts players in, takes control away, or needs a certain species.

## How one is chosen

`WGCathedralFeast.Next(used, chosen, seed)`, pure:

1. The Chapter House's choice, if made ([Rooms](Rooms.md)).
2. Else a random one not used this round.
3. Else, all used, random but not the last.

The first rise of a round is never Lamps Out or Names. Between rounds the last three are remembered and left until last
([Memory](Memory.md)).

## The build

- Prototype `wgCathedralFeast` (`feasts.yml`): its lines, the colour of the windows, and a short list of what it
  changes. Whatever is left out is as on an ordinary evening.
- `WGCathedralFeastSystem.On` is the live one, or null. **Other systems read its numbers; no system checks for a feast
  by its ID.** A new feast is then YAML, a line of Fluent, and at most one new number.
- On Silence nobody who belongs there says anything, whatever for: `WGTimetableSystem.Say` keeps to it for all of them.
  Those who have left them speak, and so do those the song doesn't reach.
- What everyone has with them, `worn`, is one layer on the shared robe: a hand over the mouth, a paper face, or a bowl
  with a light. Whose face a mask is comes from who is ashore and the pilgrim's number, by the name others would see.
- A visitor puts the same layer on by doing the same thing: the emote that hushes, which stays on until they speak or
  use that hand; any mask; any burning light in the hands.
- It begins as the world is up and ends as it sinks. Ashes brings a weather of its own. Lamps Out is a darker sky and
  the lamps off. To shut eyes the light stays as it always is.

## Text

`feasts.ftl`: name, the rule in a sentence or two, for the Choir as they choose the next one in the Chapter House, and a
line told to each visitor on arrival.

## Tests

- `WGCathedralFeastTest` (unit): none comes a second time until all have been, and one that was asked for is kept.
- `CathedralFeastTest`: every number a feast can set is read by something (reflection over the fields against a list
  in the test). In a robe one still needs the hand, the mask or the light on Silence, Masks and Alms. `WhatEachDoes`
  goes through every evening but the ashes, which are in `CathedralHoundTest`.
- `CathedralFullWorldTest`: on Open Graves something gets up in a graveyard for whoever is there, and leaves them
  alone once they lie in a grave.

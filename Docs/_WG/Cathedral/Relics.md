# Relics

**Decided:** relics with a price.

## What players meet

Something worth taking, that costs you all the while you hold it. You can sell it, use it, or keep it, and as long as it
is out in the sector the world leans toward you.

## The rule they share

`WGRelicComponent` and `WGRelicSystem` (`Relics` in the module):

- **It weighs on you.** `WGDriftSource` (exists) does this: by nearness, more when carried. 0.5 to 1.5 a second in the
  hand, up to 60.
- **It pulls.** On the sector map, each relic counts as 2 deaths where it lies when the world picks its spot
  ([Rising](Rising.md)). Six relics in one station's vault bring the world to that station's doorstep, 5 km off. That is
  a threat players can make on purpose.
- **It wants to go home.** When the world has sunk, a relic still on its grounds is back in its place. One off it stays
  off.
- **It keeps time.** Wherever it is, in a vault or on a mantelpiece, on every stroke of the world's breath it sounds one
  low note, once, and is quiet for 72 seconds ([Laws](Laws.md#1-it-breathes)). It is the bell's own note, the last one
  of [the office](Sound.md#how-a-setting-is-made), with nothing before it. It does it while the world is under, too.
  That is how you find somebody's hidden one, and how somebody finds yours. It doesn't hum between strokes: a thing that
  sings all the time is a noise, and one that sounds once in 72 seconds is waited for.
- One of each in a round.

## The eight

| Relic | Does | Price | Where |
|---|---|---|---|
| **The Bell's Tongue** | Struck once a minute: every machine door within 10 m opens. On the world, struck, it is the stroke: everyone within 20 m who belongs there stands still for four seconds | Everyone within 40 m hears it, the bell answers if the world is up | Belfry |
| **The Houndmaster's Whistle** | Animals and hounds within 15 m leave you be for 30 s | Blows only while you're hurt | Kennel |
| **The Shipwright's Nail** | Driven into a hull: a breach within 5 tiles closes itself, one every 30 s | The hull is the one that lies at the Mirror Dock from then on ([Strange](Strange.md#the-mirror-dock)) | Slipway |
| **A Reed of the Throat** | Speak through it: radio with no radio, on any band, through any jamming | Each use 8 Drift. It keeps your voice: NPC pilgrims speak in it | Organ Loft |
| **The Unburnt Shroud** | Laid over the dead: they don't rot and don't rise | Whoever sleeps under it living wakes with 60 Drift | Charnel House |
| **The Gaoler's Ring** | Opens any handcuffs, and every lock close to it | Anyone can open yours | Cells |
| **The Precentor's Hand** | Point with it in your hand: NPCs of the world do as you say once a minute (hold, go) | It goes on conducting. For 16 seconds of every breath it is held out, open, to whoever is nearest ([Sound](Sound.md#in-the-nave-they-look-at-you)). On the stroke your own hand opens and drops what it holds | Precentor |
| **The Page Torn Out** | A name on it can't go on the Wall this round. Write one | The world knows whose name it is. They are a known face ([Faces](Faces.md)) | None |

Four are placed each round: two in the Reliquary's cases, which are [locked](Rooms.md#the-reliquary), and two in their
chapel. The Page is only ever found in a case, and the Hand only where the Precentor falls. Taking one with a pilgrim
watching is 100 suspicion and noise 5.

## What they look like

**Decided:** real things, not emblems of things. Every one is an item somebody could have made and carried, taken from
art that exists and given the Shard's colours.

- **The Bell's Tongue** is a long iron clapper with a pitted head, as long as a forearm.
- **The Whistle** is a finger bone, bored through.
- **The Nail** is a rove nail as long as a hand. Driven, only its head is left.
- **The Reed** is a thin wooden pipe with a wire bent back over its mouth.
- **The Shroud** is folded linen, and laid it has the shape of whoever is under it.
- **The Gaoler's Ring** is iron, with five keys that stand off it like thorns.
- **The Precentor's Hand** is a forearm in gilded metal with bone inside, at the size of an arm. It was once a hand as
  big as a head, and looked like a toy.
- **The Page** is torn on all four sides and written on in lines too small to read.

Nothing on one glows by itself, and none has a mark or a sign on it. What each is made of and who made the art is in its
`meta.json`.

## Selling

A price between 30,000 and 90,000 at the ordinary exotic-goods buyer, once each. Sold, it leaves the round and **stops
pulling**. Selling is the safe choice, and keeping is the interesting one. Contracts ask for named ones
([Contracts](Contracts.md)).

## Edge cases

- **Admin or cleanup deletes one:** gone for the round.
- **Lathe scans, duplication:** no `PhysicalComposition` worth anything, no research value.
- **In cryo storage with its holder:** returned to its place. The Precentor's Hand has none, and is left at the pod.
- **The Nail in a hull that is wrecked:** it can be pulled out of the wreck.
- **The Nail left in a hull:** it puts right 40 things and stops, until it is drawn and driven again.
- **The Reed and a headset:** what is said through the Reed isn't sent a second time by the headset.
- **The Tongue on station doors:** not on bolted doors (`DoorBoltComponent.BoltsDown`), not on doors with the tag
  `HighSecDoor`, not on blast doors and shutters, and not where the door's `AccessReader` asks for `Armory`. Vault
  airlocks have no tag of their own: `DoorElectronicsVault` only sets an access. So the rule is by access, and on a
  station grid any door whose access isn't the crew's own ship is left shut.
- **The Ring and other locks:** doors, lockers and crates, by the same rule. Never a cyborg's or a warhead's.
- **The Precentor's Hand** stops whoever belongs to the world, but no beadle in a fight, and lets go of one who gets
  into one. It is found in a sleeve that has hung empty since its own verse ended.
- **Hurting somebody who stands still for the Tongue or the Hand** ends it for everybody it stopped, as on
  [the stroke](Laws.md#1-it-breathes).

## Tests

- `CathedralRelicTest`: each has its price, its Drift, a name and a description, and works off the Shard as well.
  There is one of each. Four lie where they belong, and the Tongue struck there is the stroke itself. The Hand lets
  go of a beadle who is fought and keeps the others, until one who stood still is hurt.
- `CathedralReliquaryTest`: the cases are locked until somebody has the key, and breaking one is heard.
- `WGCathedralRisingTest` (unit): where the next rise comes.

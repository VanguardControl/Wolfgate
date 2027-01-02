# Work before it rises

Contracts for the world.

**Decided:** there is work posted before it rises: rescue a named prisoner, photograph a chapel, bring a dissenter home.

Read `Content.Server/_WG/Contracts/README.md` first. Contracts are `wgContract` prototypes with an objective class; the
board, the pay, the crews and the timers are there.

## What players meet

As the bells begin, four or five jobs go up on the boards, all for a place that will be there for half an hour. A crew
with nothing to do has a reason to go and a thing to bring back.

## When they are posted

- On `WGCathedralPhaseEvent` to Tolling: 1 contract for each 20 players with a body, 3 to 8, from the pool below, each kind
  at most twice.
- They can be taken until it starts Sinking. Time limit: until 5 minutes after it sinks, so a crew carried off with it
  can still finish by coming home through the rift (+20 minutes for anyone who was on it).
- Not done when the time is up: called off. Nobody loses a deposit or standing, since the world isn't the crew's fault.

`WGContractSystem.PostOffer(ProtoId<WGContractPrototype> id, WGContractHolder? reserved)` posts one by its ID now, and
returns null if the round can't give it. `Withdraw(contract.Id)` takes one down. Both are public, in
`WGContractSystem.Admin.cs`.

## The pool

On the board each has a plain title, such as "Photograph the Belfry".

| Contract | From | Objective | Pay |
|---|---|---|---|
| **Bring them home** | Caelestinus Marshals | A named NPC prisoner, in a cell. Alive on any station, with a crew member by them | 90,000 to 130,000 |
| **A likeness** | Sevastopol | A photograph of a named chapel's altar, taken on the world | 35,000 to 42,000 |
| **The same door twice** | Sevastopol | Two photographs of one altar: one as it is, one as it is sung ([Sight](Sight.md#photographs)). They want to know whether both of you came back from the same place | 65,000 to 75,000 |
| **One who wants to leave** | The Stellar Blessing | A dissenter who hides in the crypts. Alive on any station, with a crew member by them | 70,000 to 85,000 |
| **An empty seat** | The PDV's quartermaster, for the Sultan's people | 10 followers off the world by procession. An icon is lent | 110,000 to 130,000 |
| **The bell must not ring** | TSF, on the Halcyon | Break or turn a named chapel, with a crew member at it | 95,000 to 115,000 |
| **A thing they keep** | The anomalous laboratory | A named relic, handed in | 110,000 to 150,000 |
| **How she was lost** | The port of Caelestinus, for her owners | The recorder of a named ship lost this round, from [the crypts](Crypts.md#what-they-are-for). Posted only if there is one | 42,000 to 50,000 |
| **The body of somebody** | The Stellar Blessing | A named visitor who died there and was left behind, to a morgue on any station, or alive if a doctor gets them up on the way. Posted only if there is one | 55,000 to 65,000 |

Bonuses as elsewhere: no deaths. One of its own: **nobody hunted**, +25%, if no member of the crew ever reached 70
suspicion.

When a **player** has been brought to the Cells, a "Bring them home" with their name on it goes up at once, paid by the
Marshals: 60,000 to 80,000, once for each character in a round. A prisoner is told so. It comes down if they get out
before a crew has taken it, and is called off at no cost if they join the Choir. Those of the Choir are never sent for,
nor is anybody who walked in and shut the door. Whoever is sent for can't be one of the crew that takes it. A job about
a chapel that has been broken or turned comes down, and is called off for a crew that didn't do it.

## The objectives

Six classes in `Content.Shared/_WG/Contracts/WGContractCathedral.cs`, all kinds of `WGContractShard`, and one partial
that runs them, `WGContractSystem.Cathedral.cs`:

| Class | Done when |
|---|---|
| `WGContractBringHome { Kind, Mob }` | Whoever was sent for stands alive on a station, with one of the crew within 10 tiles. With `Dead`, they lie in a morgue there |
| `WGContractLikeness { Both }` | The photograph is handed in at the contractor's station. With `Both`, one of each sight |
| `WGContractSilence` | The chapel is broken or turned while one of the crew is within 24 tiles of it |
| `WGContractRelic { Relics }` | The relic is handed in at the contractor's station |
| `WGContractRecorder` | The ship's recorder is handed in at the contractor's station |
| `WGContractProcession { Count, Lent }` | That many have been brought to a station behind one of the crew's icons |

- **Who counts** is the contract's own crew, as everywhere.
- **Those who wait** answer to the crew that was sent and to nobody else: "Follow me", "Wait here". They have a name, a
  face of their own, and carry `WGContractCaptiveComponent { Contract }`.
- **Photographs:** the server can't judge a picture, since the photographer's client draws it. What it knows is the
  square that was aimed at. `PhotoCameraSystem` raises `WGPhotoTakenEvent` as a photo is printed. If a chapel's altar is
  in the square, the photo gets `WGChapelLikenessComponent { Chapel, Sung }`, and whoever examines it is told; `Sung`
  is whether the photographer's own eyes were shut ([Sight](Sight.md)).
- **Where it is:** the contract names the chapel and gives no position. The roads are signposted.
- **A new objective class** has to be shown and has to end. `ContractPrototypeTest` fails for a class it doesn't know,
  and `CathedralContractTest` for an offer with no objective line.

## Text

Each brief is a few plain sentences: who, where, what to bring. No flourish, digits for numbers. The Contracts module's
own rules hold.

## Tests

- `CathedralContractTest`: each kind can be posted and has its text, nobody is sent for a prisoner or a lost ship's
  recorder while there is none, a prisoner answers to the crew and to nobody else, two likenesses that are alike count
  once, and a job that somebody else has done is called off.
- The contract tests over all prototypes (text exists, reward in range).

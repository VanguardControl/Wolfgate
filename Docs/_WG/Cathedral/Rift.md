# The rift

The way in and out while the world is under.

## What players meet

The deepest part of the Coda, where nothing agrees with anything: two clocks on one bulkhead, a name on the radar that
reads differently from the next seat. Then, for no reason, it clears. The static goes. The clocks match. Whoever was
talking to you from inside the wall has stopped. That is how you know you are near it.

One rift. A ship that holds inside it for three seconds is carried to the pocket, where the world hangs in front of a
pale star. If nobody of the Choir is flying, the rift does nothing and the crew is told, now and then: "The rift won't
open for your pilot."

**Decided:**

- It is there from the start of the round, deep in the Coda.
- Only a ship with a Choir member at the helm may go in. Any ship may leave.

## Where it is

`WGCathedralWorldSystem` looks every 10 seconds for a sector with a Lattice whose Rests have settled, and places one
gate there (`PlaceGate`). There is one in a round.

- 100 to 118 km from the centre, any bearing.
- At least 20 km from every Rest, as they keep from each other, and 5 km from any grid.
- 60 tries, then whichever of them was furthest from any Rest, with a warning in the log. A round with a Lattice always
  has a gate.

`WGCathedralGate` is a point with nothing to see. It is pinned (`ForceParentSystem`), and no cleanup takes it. Its rift
asks for no toll and is `#C9A15A` on a scanner, so it isn't one of the violet ones. The distances are in the
`wgCathedral` prototype.

### It is quiet round the gate

Within 2 km of it everything agrees ([Laws](Laws.md#what-is-wrong-with-it)):

- Readouts and names on the radar aren't garbled, the scope has no snow on it, and Drift's hallucinations don't come.
  `WGCathedralWorldSystem.Agrees` is asked, as on the ground, and `WGDriftComponent.Quiet` tells the client
  ([Sight](Sight.md#the-build)).
- **Drift itself rises as it does anywhere that deep.** It only stops showing, on the gauge as well. A crew that takes
  the clear water for safety and waits there will feel wonderful until they are asked a question.
- **The word comes out whole there** ([Laws](Laws.md#the-word)), for the only time off the world, and nobody answers to
  it. A crew will take a while to notice what they have just said.
- The rift holds the Fermata, one chord that never resolves. In the pocket it does.

## What it uses of the Rests

It is an ordinary rift of the [Rests](../../../Content.Server/_WG/Rests/README.md) with a pocket of its own behind it.

- `WGRiftComponent.Kind` says which kind of pocket that is. Other rifts leave it out, and theirs is rolled.
- `WGPocketPrototype.MinWrecks` and `MaxWrecks` are 0 for this one: there is no salvage there. Elsewhere it is 3 to 5.
- `WGRiftAttemptEvent` is raised on a rift once a ship has held in it long enough, before the toll is looked for. A
  handler may turn her away and say why. This is where the helm is looked at.
- `WGRiftCarriedEvent` is raised once she is on her way, with every hull docked to her.

## Who is at the helm

`WGCathedralWorldSystem.ChoirAtHelm(HashSet<EntityUid> group)`, over the ship and everything docked to her:

For each `ShuttleConsoleComponent` on a grid of the group, each of its `SubscribedPilots`: alive, and either with
`WGChoirMemberComponent`, or an NPC in faction `WGChoir`. An NPC pilot is on that list like a player:
`WGPilotDutySystem` takes the helm through `_console.AddPilot`.

| Case | Answer |
|---|---|
| Choir player flying a stolen navy ship | In |
| A crew holding a Choir pilot at gunpoint | In. This is the way in for a bold crew |
| Choir player aboard but not flying | Out |
| A Choir hull flown by anyone else | Out |
| A ship docked to a Choir ship | In with her. `PullThrough` already carries the group |
| Choir member at the helm, dead or unconscious | Out. They must be flying |
| Pilot lets go in the last second | Out. It is asked when the dwell is up, not when it starts |
| AI core or drone pilot | Out |

## Leaving

The way back is `OpenRift(..., back: true)`, made by `EnsurePocket`. It asks nothing of anyone. Ships come out 300 to
450 m from the gate, over 100 km from home, where no jump drive works.

- `OnPocketFtlAttempt` already keeps drives dead in the pocket.
- While the world is up its pocket still stands. A ship that leaves orbit then always comes out in the sector, next to
  the sector body, and has no need of the rift ([Rising](Rising.md)). So while it is up the rift lets Choir ships into
  the pocket, and from there into orbit; the way out is the sector.
- A crew with no ship: the torn chapel ([Rooms](Rooms.md)).

## The harbour

A Choir ship coming in ties up at the top of the [steeple](Steeple.md#the-way-in-and-the-way-out), in the world's orbit,
and her crew walk down into the church. The door there keeps the rift's own rule: inward for a member's hand, outward
for anyone.

## Tempo

`Dwell` stays 3 s. `Grace` stays 45 s. A Choir raider can be home and gone again in under a minute, which is wanted.

## Edge cases

- **The rift is guarded by the band itself.** Hunters who camp outside sit in the worst of the Coda: Drift to 100, no
  drives, the hazards. That is enough. Don't add defences.
- **Admins and tests** pass `force: true`, which skips the helm.
- **A Choir member is freed of the song mid-pull:** the jump goes on. They're in the pocket and can leave.
- **Round with no Choir players:** the Choir's NPC ships still use it. Nobody else gets in until the first rise.
- **`KeepHome`** puts the rift back if a grid drags it. The gate is pinned the same way (`ForceParentSystem`).

## Tests

- `CathedralRiftTest`:
  - `TheGateStandsInTheDeep`: the gate stands in the deep Coda, clear of every Rest, and its rift asks for nothing.
  - `QuietRoundTheGate`: by its gate the Coda plays no tricks on anybody and the word comes out whole. Further off it
    is as bad as ever.
  - `OnlyTheChoirGoIn`: only a living hand of the Choir's at the helm takes a ship in, and the pocket behind it is the
    Shard's.
- `WGRestTest`: ordinary rifts ask their toll and roll their kinds, and never this one.

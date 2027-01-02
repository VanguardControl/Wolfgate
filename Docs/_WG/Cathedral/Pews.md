# The pews

How the Choir keep score.

**Decided:** the pews are the score.

## What players meet

120 seats in the nave. Early in the round most are empty. Every prisoner, body and convert the Choir bring home has a
seat, with a name on it. How full it is decides how strong the world is, and anyone who walks in can see it.

At the end of every row is one more seat, on the aisle, and nobody is ever in that one. One of them has a plate with the
name the pilgrims have been calling you.

## The seat

```csharp
[RegisterComponent] public sealed partial class WGCathedralPewComponent : Component
{
    public WGPewSitter? Sitter;     // null: empty
    public ContainerSlot Body;      // a player's body, kept whole
}
public sealed record WGPewSitter(WGPewKind Kind, string Name, NetUserId? User, TimeSpan Since);
public enum WGPewKind : byte { Old, Taken, Body, Convert }
```

- `Old`: the congregation the round starts with, 30 of them, or by what the [last round](Memory.md) left. They have the
  names of people who have died there, as far as there are any.
- `Taken`: an NPC prisoner who joined.
- `Body`: somebody dead. A player's body goes in the slot whole, gear and all.
- `Convert`: a player who answered the song. The seat is theirs, empty with their name on it, and a candle on it burns.

A sitter that is Old, Taken or Body is shown by a `WGCathedralCongregant` on the seat. Only the Precentor has any of them
stand up, and never a body.

## Who they are

48 people, each of them somebody: a face, hair or fur, a height, a robe, their best and what they worked in (`folk.yml`,
`wgFolk`). 19 are human. The rest are reptilians, vulpkanins, tajarans, dwarves and moths. A seat has a number
(`WGFolkComponent.Number`) and the number says who sits there, so the same person is in the same seat all round. Whoever
sits beside, behind or before them is another, and no two neighbours share both a species and a colour of robe.

- **Everybody else is one of the same 48:** whoever walks the roads, stands in the close or minds a candle. On the road
  only their looks are their species': the body under the robe is a human one, without accents or abilities.
- **They are drawn as the game draws anybody.** `WGFolkSystem` dresses a body on the client once, with the clothes'
  own prototypes, and everyone with that number wears a copy. No picture of a person is kept as a file.
- **As it is,** all of them are shaved, washed white in the face, and in a robe and hood of undyed cloth: ash, clay,
  peat or wool. Soot is the beadles'. 17 of them have a cape over it in another of the four, and 10 a cloak down to the
  hem. Only people and dwarves have a cloak, since a tail would come through it, and moths have neither.
- **On the roads** half of them have something with them as well (`road` of `wgFolk`): a staff, a satchel with a candle
  in it, a bundle with a slice of bread, or a hat over the hood. In the nave they don't. A staff is no weapon to anybody
  here, whoever carries it.
- **As it is sung,** the same person sits in the same seat in their best, with their own hair and colours. Empty seats
  have theirs too: that is who is still to come.
- **They sit as players sit.** Facing up the screen the back of the bench is drawn over them. Facing the other three
  ways they are drawn over it. Which it is goes by the screen, since a player's view may lie any of four ways.
- **When heads turn** it is the head alone, with the hood on it, for those who sleep, and the whole body for those in
  the song.
- One that stands up keeps its number, its face and its robe, whether it wakes as Remade or joins the procession.
- Those who walk the roads, stand in the close and mind the candles are the same 48.

## The seat that is kept for you

Law 4 ([Laws](Laws.md#4-there-is-always-a-place-kept)). 24 of them, `WGKeptSeatComponent { For }`, one at the aisle end
of every row. They don't count.

- A visitor who comes into the nave gets the nearest one that isn't somebody else's. Its plate has the name kept for
  them. When they leave the world it is free again. With all 24 kept for somebody, whoever comes next has none until
  they sit down in one.
- As it is sung the lamps in the nave burn white as far as it, as those on the road do on the way to your grave.
- **Sit down in it** (buckle) and it is comfortable. Everyone in the row moves up to make room, one after the other. For
  as long as you sit there with nothing in your hands to shoot with, no one on the world suspects you of anything. After
  15 s the song asks (`WGChoirSystem.Offer`), and here a yes is a yes. Say no and you may go on sitting; it asks again
  after a breath. Get up whenever you like.
- **It asks only who sat down by themselves.** Someone buckled in by another (`BuckleAttemptEvent.User`), cuffed or
  unconscious is never asked. An offer stands for 5 minutes, and `Offer` would add a second one: ask only when none
  stands.
- Say yes, and you move one along. Then the seat on the aisle is empty again, with another name on it, and [someone else
  gets up](Strange.md#the-exchange).
- **It is also a way in.** A crew that needs four minutes near the Precentor with nobody looking has four minutes, and
  each of them has to say no four times.

## Filling and emptying

| Fills one | |
|---|---|
| A player joins the Choir anywhere in the sector | `WGChoirJoinedEvent` |
| An NPC prisoner joins in the Cells | [Chapels](Chapels.md) |
| A body is brought home | Set down in a pew by a member |
| A visitor dies on the world and nobody takes them away before it sinks | Pilgrims carry them in |
| Somebody who stands [outside](Land.md#the-close) is asked in | By a member at the great doors who says their name, once in each rising. `Old` |

| Empties one | |
|---|---|
| A body is lifted out: 5 s, empty hand | Quiet. The visitor has the body |
| A Taken sitter is woken by the Sultan's hymn or shaken for 10 s, by anybody but the Choir | They follow you out like a dissenter. Look at one and "Their hands won't keep still" |
| A player leaves the Choir (excision, admin) | |
| An Old sitter is woken by the hymn | [Procession](Procession.md) |

**Killing one that sits doesn't empty the seat for long:** it is filled again as soon as the world is under. Waking and
taking them is what counts. That is the punishment for violence where it matters most.

## What it does

`Filled` is a share from 0 to 1. One number, read by others:

| What | At 0 | At 1 |
|---|---|---|
| Garrison ([People](People.md)) | × 0.75 | × 1.25 |
| The hymn from the church, down to a third | 90 tiles away | 145 |
| Raiders that fly out together, of the 4 there can be | 1 | 2, from half full on |
| Each rise lasts | as the clock says | + 10 min |
| Who stands up in [the Precentor's fight](People.md#the-precentor) | nobody | 20 at each verse, and 14 more at each stroke |

**It doesn't run away with the round.** A fuller church sends out more raiders, stays up longer and kills more visitors,
and all of that together brings in three to five more in a rising for every 30 seats already filled. One good procession
takes out a dozen. Left alone the church ends a round at 40 to 80, by how many have a body; fought over, at 20 to 50.

**All 120** does nothing special and ends nothing. **Decided:** there is no ending. In practice the last seats are the
hardest: 30 at the start, and with 17 converts and a good night of raids, 70 to 80 is a very strong round.

## Where it is shown

- In the nave, by looking.
- From space: the more seats are filled, the brighter the outermost line of the ring round the world glows
  ([Orbit](Orbit.md)). Everyone sees it.
- A slate in the porch with the count in chalk.
- To Choir members at the pulpit and in the round-end summary.
- `wgcathedral status`.
- At round end, two lines: how many, and the names of players' seats. Left out if it never rose and no player sits there.

## Edge cases

- **A player's body in a pew while they're a ghost:** they can be revived as usual once taken out. The seat doesn't stop
  decay, and at 281 K the church isn't cold enough to. If they return as a pilgrim or a member, the seat stays as Body.
- **Deleted bodies** (gibs) don't fill.
- **Full:** the oldest `Old` sitter gives up the seat.
- **The round's Wall** already names them; the seat's plate uses the same name.

## Tests

- `CathedralPewTest`: seats fill by what happens, whoever sits down in the kept one is asked, whoever comes in on
  their turn has said the right thing, and a prisoner who gave in is shaken awake.
- `CathedralProcessionTest.SeatsEmpty`: the congregation wakes one by one, except while the Precentor leads, and the
  seats stay empty.
- `WGCathedralMemoryTest.Seats` (unit): what is left of it in the next round.

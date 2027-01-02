# Memory between rounds

**Decided:** it remembers. A chapel broken last round starts the next in scaffolding.

## What is kept

| What | Effect next round |
|---|---|
| Chapels broken when the round ended | Start Broken with the work half done, in scaffolding: 22 minutes of the masons' time, so mended before the first rise unless something is broken again |
| Chapels turned when the round ended | Start standing, with one gold candle on the altar |
| Pews filled | A quarter of what was over 30 carries on: 80 filled gives 42 at the start. Never more than 50 |
| The last three feasts | Left until the others have been used |
| Known faces | At the first rise the portraits are of the last round's worst, three at most, by name. Characters are the same people from round to round |
| The Precentor's name | The same one, until killed. It may be a visitor's ([People](People.md#the-precentor)) |
| The last thing said in the round room under the church | One line and who said it, played back by [the box that is recording](Crypts.md#the-one-that-is-recording) until somebody says something newer there |
| Ships left on it when it sank, six at most | Their names on the kerbs by one road and in the north wall, with a date ([Strange](Strange.md#the-measured-ship)) |
| Everyone on the Wall | One pair of hollows each in [the close](Land.md#the-close), and one person standing there as it is sung |
| Whoever [came home](Strange.md#the-exchange) | Off the Wall for good, and out of the close. Kept with the Wall's own table, not here |

Kept small on purpose. A round must be playable by those who weren't there last time, and nothing here ever adds up over
more than one round, but for the crowd in the close. That only grows, and does nothing.

## The table

One table of short facts, read once: `WolfgateCathedralMark`, with the round, when it was written, a kind and a value of
128 characters at most. The kinds are `chapel-broken`, `chapel-turned`, `pews`, `feast`, `face`, `precentor`, `said` and
`ship`. `WGCathedralMemory` turns them into what a round begins with, and back.

- `ServerDbManager.Cathedral.cs` reads and writes it. The migration is `WolfgateCathedralMarks`, for both databases.
- **Written** when the round ends (`GameRunLevelChangedEvent` to PostRound), one batch, replacing any for that round. A
  crashed round writes nothing, and the one before it is used.
- **Read** when the gate is placed: the highest round lower than this one, if it is at most 7 days old. Reading is
  async; the world is built an hour later, so there is time. Anything unknown or missing is skipped.
- Rows of rounds before the last 50 are deleted as new ones are written.
- **Two servers on one database** (`_WG/SideServer`): only the main one writes, and both read. The next Shard would take
  the other server's round for its own last one. The Wall of Names is of both.

## Admins

`wgcathedral memory` shows it, `wgcathedral memory clear` empties it. There is no setting to turn it off: an empty table
is an ordinary round.

## Edge cases

- **Test and dev servers** share nothing. An empty table is an ordinary round.
- **A name deleted or renamed:** the portrait keeps the name as text.
- **The line that is kept** is one a player said aloud, 90 characters at most, after the chat filter. `wgcathedral
  memory` shows it with who said it, and `box clear <name>` takes it out.
- **All six chapels broken:** with 25 or fewer players in bodies four are still broken when it first rises. With more than
  50 there are [masons enough](People.md#a-crowd) to have mended all of them.

## Tests

- `WGCathedralMemoryTest` (unit): what is written down is read back and no more of it than is kept, a line that says
  nothing does nothing, and a quarter of what was over the ordinary number of seats carries on.
- `CathedralMemoryTest.ItRemembers`: what was broken is being mended, what was turned has its candle and somebody who
  hums, the church is fuller, and marks older than a week are gone from the database.
- `CathedralTwoServersTest`: a side server's round isn't remembered, and its dead are on the Wall.

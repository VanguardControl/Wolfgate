# Crossing

Somebody walks from Wolfgate to Wolfden or back, with all they wear and carry. Both servers share one database (module
`SideServer`).

- **The record** (`wolfgate_crossing`, `ServerDbBase.Crossing.cs`) holds a person from the moment they leave until the other server has them: the packed body
  (`WGShardSystem.Pack`), its number, the character and the planet. Only the server that holds the account writes one.
- **Nobody is lost or doubled.** Until the record is written nothing has happened. From then on a file of the server they left no longer
  counts for that body (`WGGoneOver`). If the other server dies before it has them in a file, its next run unpacks them again. Whoever never
  gets over is unpacked where they left.
- **Room:** each server writes how many players it has, how many it takes and its address beside its sign of life. Whoever is on their way keeps
  their place for two minutes (`WGLookOver`).
- Rollback: the record is part of the panel's round snapshot, as it holds belongings.

Nothing in the game leads over yet.

<!-- WOLFGATE-GENERATED START -->
<!-- WOLFGATE-GENERATED END -->

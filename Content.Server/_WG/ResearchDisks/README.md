# ResearchDisks

The research disk case, `WGResearchDiskCase`: a hand-held case for research point disks. It holds 20.

- Click the floor with it to sweep up the disks nearby, up to 10 at a time, or click a disk to take that one.
- Click an R&D server with it to hand in every disk inside at once. One popup gives the number of disks and the total
  points. An empty case used on a server sweeps the floor around it instead.

It takes research point disks only. Technology disks, which unlock a recipe, stay out, so a click can't use one up by
accident. The protolathe and the salvage techfab print it, and salvage vendors sell it.

Entry point: `SharedWGResearchDiskCaseSystem`, on the server's `InteractUsingEvent`. The sweep is the ordinary
`areaInsert` of `StorageComponent`. The sprite is the coordinates disk case's, `Objects/Misc/diskcases.rsi`.

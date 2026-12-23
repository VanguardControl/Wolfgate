# Vigil

Keeping still to sense others come near. `WGVigilComponent` on a mob holds how far it reaches, how long its owner keeps
still first, what gives others away, and how the owner is told. Avali listen with it (`WGActionAvaliEarsUp`).

- Senses: running feet, voices above a whisper, and machines that hum. Walking, sneaking and standing still are silent.
- Tell: `Ripples` around the owner, `Words` with a direction, or `None` for a system that handles `WGVigilSensedEvent`.
- With `ByEar`, no air means no sound, the deaf can't, and a gunshot or blast in range ends it and deafens for 5 seconds.
- With `EyesShut`, the owner is blind meanwhile.
- Start it with an `action`, or with `WGVigilSystem.TryStart` from another system. A step, a hit or a fall ends it, which
  raises `WGVigilEndedEvent`.

Nobody is ever named. The place is off by up to a tile, and the server sends no entity. Ghosts, admins out of sight and
anyone cloaked or phased never show. While nobody keeps a vigil, each sound is dropped at once and nothing runs.

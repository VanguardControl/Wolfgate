# RaceHarpy

What Harpies can do that other races can't. Each part is a component on `MobHarpy`. All of it needs them awake, uncuffed and on
their feet or wings, and what they can't do at the moment tells them why.

## A perch in the open

The right-click verb Land on top works on what the `Perch` module calls furniture (lockers, closets, vending machines) and on
boulders, for a Harpy that is flying within reach. `WGOpenSkySystem` wants nothing over the spot: no roof, no floor of the
level above, no vessel and no cavern. The sitting is the `Perch` module's, with one-handed guns allowed. A hit of 5 damage or
a shove knocks the Harpy off, and it lies there for two seconds.

- Toggle flight on a perch takes off at once. `WGSkyPercherSystem` is shared, so the client predicts no wind-up.
- It hops down, and takes off, where it was when it landed. If that is no floor to stand on, it is a free tile beside the perch.
- A boulder with `WGPerchSpot` can be climbed by a Felinid too. Trees and railings are no perches: a tree is drawn over people, so
  it would hide whoever sits in it, and a railing is drawn at the edge of its tile.

## The repertoire

Learn its sound, a verb on what makes one, takes three seconds next to it. Make a sound and Forget a sound are verbs on the Harpy
itself. A player holds six for the rest of the round, in whatever Harpy body, and waits five seconds between two.

- The allowed list is data: `wgMimicSound` prototypes in `Resources/Prototypes/_WG/RaceHarpy/repertoire.yml`, each with the
  entities it is learned from. What is made after such an entity counts too. Leave out anything that could pass for danger:
  guns, bombs, alarms, announcements, xenonids.
- `wg.harpy.blocked_sounds` takes sounds off the list while the server runs, by ID, with commas between them.
- A sound is made as the emote `WGHarpyMimic`, so a mute, a mime's vow or a gag silences it, and it plays as every emote does.
  Everyone within three tiles reads who made it, and the admin log keeps it.

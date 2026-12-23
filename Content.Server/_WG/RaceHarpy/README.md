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

## Say it back

The action repeats the last line someone said within seven tiles in the last two minutes, once, with 30 seconds between lines. It
plays in the voice the line was heard in, so a voice mask stays a voice mask.

- The chat line has the Harpy's name, and "repeats what someone said" in place of the verb. It never says who that was: the
  Harpy may have heard a disguised voice. Only the admin log has the first speaker.
- What isn't kept: whispers, which is also how radios are used and how they speak, anything a device says, a language the Harpy
  doesn't understand or one that isn't spoken, a line said behind a wall, a window or a closed door, and a line of more than 80
  characters. The line stays in the language it was said in.
- `ChatSystem.WgSayBack` sends it. It isn't speech, so no accent changes it, no microphone, recorder or other Harpy picks it
  up, and it can't loop. It counts against the chat rate limit, and a mute, a gag or thin air stops it.

## Riding the wind

An action for a Harpy in flight. It uses the wind `WolfWeather` already has: the wind of the ground below, from 2 up, which is any
storm and no rain. In the air above a planet the wind is that of its surface.

- Hovering costs no stamina, by putting off the drain (`CEZFlightSystem.WgHoldUp`). It is no rest either: none comes back.
- `WGWindRiderSystem` pulls the rider along at up to 1.25 tiles a second, half of walking speed. Flying hard against it wins.
  It is shared, so the client predicts it.
- It ends by itself without open sky (`WGOpenSkySystem`), in a hardsuit, in clothing as slow as heavy armour, with a person in its
  arms, or when the wind drops. The Harpy then flies on at the usual cost.
- Any hit ends the flight. The check looks at `WolfmedBodyHitEvent`, since `DamageChangedEvent` on a player's body doesn't
  interrupt flight.
- Lightning falls near players on the ground's map. A rider in the air above rolls the same odds here, with the storm's own
  damage and stun.
- Orbit has no flight, so the wind leads neither into space nor to another world.

## Lullaby

Sing them a lullaby is a verb on someone within two tiles who lies on the floor or in a bed, while the Harpy plays a song with its
own voice and has nothing in its hands. The listener is asked through `PlayerAsk` every time, and can be of any race that feels
pain.

- The song takes 20% off the pain the listener has at the moment (`PainSystem.WgHoldRelief`), whatever else is dulling it. It is
  set again twice a second and never adds up, speeds no recovery, and is gone when the song ends.
- After ten seconds the listener gets an alert. A click on it is what sends them to sleep, and any hit wakes them, also after the
  song. A drug that forces sleep still does.
- It ends when the song stops, when either is hit or moves half a tile, when the listener gets up or dies, and when the Harpy picks
  something up or starts a do-after. IPCs and Protogens, who share the singing action, don't have it.

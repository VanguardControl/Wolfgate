# Psionics v4: the Undertow

Claude's proposal for a new psionics system, 2026-12-07. Kiki asked for an entirely new system after v3: impactful,
frightening powers (silence a voice, kill machines, stop bullets, summon, teleport), drawing on the Force, Mass Effect
biotics and classic psionics, and a real look at what the engine can do if we push it. This replaces v3's abilities and
its mana model. It keeps v3's rulings where they still fit (listed in section 1). Brainstorm only: nothing here is
decided unless it says so.

Revised the same day after Kiki's notes: psionics is one self-contained module (section 11), and a second page on the
wheel, the **Undercurrent**, holds roleplay powers for players who opt in under Adult content (section 6).

Revised again on 2026-12-10 with Kiki's answers to every open question: section 14 records them, and where it differs
from an earlier section, section 14 wins. The build follows it.

Game facts were read from Wolfgate `main` at `33ba9180f` (2026-12-04). Where I name a file, I opened it or a survey of it
confirmed it exists. Effort guesses are guesses.

## 0. The short version

- **One rule drives everything: draw in silence, spend in the storm.** A psion can only touch the field while still
  and quiet. What they draw, they can carry into a fight and spend there, fast, before the noise strips it off them.
  A prepared psion walking into a gunfight is a loaded weapon. An unprepared one is a person with no armour.
- **Power is counted, not metered.** The gauge is still v3's hexagon, but now each lit edge is one **Hold**, a state you
  drew from the field and are keeping coherent. A full-depth psion holds six. Powers cost one to six Holds.
- **The field is a place: the Undertow.** A dark layer under the world where the fleet's lattice runs. Psions can look
  into it, sink into it (unseen by the living, untouched by bullets), and push other people down into its depths.
- **Six new disciplines**, each one thing the fleet already is: **Hush** (silence), **Null** (the death of machines),
  **Stasis** (stillness: stopped bullets, frozen bodies), **Kinesis** (the weight of the deep: the Force, biotics),
  **Fold** (tunnelling: teleportation) and **Echo** (the observer: minds, fear, summoning).
- **Feared, not unfair.** Hostile powers on people are allowed now. Each one lasts seconds, has a tell everyone learns
  (the world goes quiet around a psion about to act), and has a counter anyone can carry: noise. Still no mind control.
- **A second page for roleplay: the Undercurrent.** A switch flips the wheel from Powers to small, private effects:
  tinted edges, phantom touches, feelings, and thoughts that seem the other person's own ("You think a walk would be a
  good idea"). Any psion can use it, on people who turned it on under Adult content. It suggests; it never controls
  (section 6).
- **The engine can do almost all of it.** Each player can be shown a different world and hear a different world.
  Bullets are physics bodies you can stop and send back. Beams are traces you can cut short. Ghosts are a pool of
  players for summons. A second map is a pocket dimension. The hard limits and the workarounds are in section 10.
- **One self-contained module.** Everything lives in `_WG/Psionics`. It learns from other forks' code but never calls
  it, avoids upstream edits wherever there is another way, and tests every point where it meets the rest of the game,
  so a Monolith merge cannot quietly break it (section 11).

## 1. What carries over from v3, what goes

| v3 | v4 |
|---|---|
| Four depths, six specialisations, one to full depth and one to half | **Kept.** A finished psion still holds four abilities from the primary and two from the secondary. |
| Null, the director: noise gauge, live variables, panel, make or remove psions, acts on her own, no authority in the Coda | **Kept** whole (section 9). She gets more to do. |
| No powered implants; silent prosthetics are fine | **Kept,** and now it cuts both ways: chrome is also armour against psionics (section 8). |
| Players pick their ability colour; art is greyscale; the interface stays fleet blue | **Kept.** |
| The Grip: smooth, intuitive, Jedi-style, grows with depth | **Kept** as Kinesis's first power. |
| Doors, Option 2 (operate, with a slow force as a Null switch) | Folds into the Null discipline as an alternate. |
| Coherence as one bar, light and heavy requests | **Replaced** by Holds (section 3). |
| Six cantrips before the organ, cantrips grow | **Dropped.** Every depth is a full ability. A latent gets the core powers only. |
| Rule: weak in a fight by design | **Overturned.** Dangerous in a fight if prepared; noise limits how long. |
| Rule: other people, willing or beneficial only | **Overturned** for bodies and senses. Kept for minds: no mind control, no puppeting a living player. Minds only through the Undercurrent, by consent, as suggestion (section 6). |
| Rule: speech is not noise | **Kept.** Roleplay is never punished. |
| The six specialisations and 24 abilities | **Replaced** (section 5). |

## 2. Splitting from the Choir

Kiki's first worry: the Choir and the fleet both read as "listen, get strange powers". The fix is in the verbs.

| | The Choir | The fleet |
|---|---|---|
| What reaches you | A song | Nothing. A silence deep enough to be felt. |
| What you do | Listen, then join in | Go still, then hold |
| What it costs | Your body: you rise Remade | Your noise: you are made quiet |
| What it is made of | Flesh, corruption, the Monolith | Cold geometry, frozen cores, the void between |
| Colour | Violet and red | Black, and the psion's own colour on fleet blue |
| Where it is strongest | The Coda | Wherever it is quietest |

So in v4 **nobody hears the fleet.** A psion is someone whose tissue can go quiet enough for the field to pass through
it. The core verb is **Be Still**, never "listen". I would rename v3's Listener quirk to **Latent** (or Still Mind),
and keep every psion line of text free of songs, hymns, voices and notes, which all belong to the Choir. The fleet's
words are *still*, *hold*, *quiet*, *deep*, *null*.

## 3. The loop: draw in silence, spend in the storm

### Holds

Mock-up: `holds_concept.png` (the gauge's states, a wheel, and one fight drawn as Holds over time).

- Your gauge is a hexagon. **Each lit edge is one Hold.** You can see at a glance how loaded you are, and so can
  nobody else.
- How many edges you can light is set by your primary depth: **2, 3, 4, then all 6.** The last step is the big one on
  purpose. A latent without the organ holds 1.
- **Drawing.** Stand still (**Be Still**, the centre of the wheel) somewhere quiet and edges light one by one. A dorm or
  an empty chapel lights one every few seconds, a busy corridor slowly, an engine room never. Sunk in the Undertow
  (section 4) you draw fastest of all, and so you do in hard vacuum: the game already says sound needs air (speech
  in vacuum drops to a whisper, `Content.Server/_WG/Speech/ChatSystem.Vacuum.cs`), and the fleet lives in a void with
  no noise at all. A psion stepping out of an airlock in a suit to reload is a scene worth having.
- **Spending.** Every power costs Holds, 1 to 6. Spending is instant and **works anywhere, however loud.** That is the
  change that makes a psion dangerous: the noise stops you drawing, not acting.
- **Decoherence.** Holds carried through noise slip away. In a hard gunfight an edge goes about every ten seconds; near
  a running engine about every thirty; in quiet, never. You cannot sit on a full hex forever in a loud place, so a
  psion's fight is short and violent, then they have to get out and go still again.
- **Overdraw.** You can spend up to two Holds you do not have. Each borrowed edge costs blood: a nosebleed, a hit of
  brain damage through Wolfmed, stamina, and a large jump in Null's attention. At two below zero you black out for a
  few seconds. Borrowed edges are paid back first: after an overdraw, the first edges you draw only clear the debt.
  This is the desperate move, and the one Null punishes.

Why this and not a bar: a bar refills on its own, so psions get stronger by waiting. Holds make preparation a choice
(where do I go still, for how long, before I walk in?), make fights readable (count the edges), and fit the fiction:
a qubit is held coherent in silence and lost to noise.

### The tell: the silence before

Psionics is loud in the way the fleet is: by taking sound away.

- **Drawing:** the world goes faintly quieter for anyone within a few tiles of a psion who is drawing. People learn to
  notice it.
- **Spending:** a short hole in the sound (a quarter to half a second) for everyone within about seven tiles, and the
  hex shimmer in the psion's colour on whatever the power touched.
- **Capstones:** a full second of silence for everyone within fifteen tiles as it lands.

Players will learn one rule without being told it: **when the room goes quiet, run.** That is the fear, and it is also
fair warning. The client already does this kind of thing: the Lattice's Silence hallucination cuts every sound for one
player and plays back what they missed (`Content.Client/_WG/Lattice/WGDriftSoundSystem.cs`).

### Attention

v3's attention ladder stays: headache, nosebleed, "Be still…", then Null's own responses. Overdraw and capstones climb
it fast. v4 adds a top rung, **the Stilling**: Null shuts the psion out. Their hex goes grey and cannot be drawn for a
few minutes, and for the first of them their own voice is gone too. Null is not angry. She is making them quiet.

## 4. The Undertow

The quantum dimension. Under every place in the sector there is a twin of it in the Undertow: dark water with no
surface, and running through it the lattice of the fleet's field, hex on hex, faintly lit. Noise up here is weather
down there. Psions can do three things with it.

### Look

A free toggle while still. The view drains to black and fleet blue, sound falls away to a low pressure, and you see:

- **Other psions,** wherever they are within sight, each in their own colour, sunk or not.
- **Minds,** if you have Echo's Read: every living person as a small light through the walls, out to about ten tiles,
  coloured calm, afraid, hurt or dying.
- **Noise** as weather: running engines boil, gunfire leaves ripples spreading out from where it happened, an alarm is
  a pulsing storm. A psion can see where the quiet is and go there.
- **Echoes:** where something violent happened in the last few minutes, the water is still disturbed. Where someone
  died, their shape stands for a while in the pose they fell in. A gift for investigations, and horrible.
- **Wells:** a room that has been quiet for a long time pools stillness. It shows as a soft glow, and drawing there is
  faster. A ship crew that keeps a quiet room (no machines, sound-damping panels) makes its own Well. Psion crews will
  build chapels.
- **What lives there:** other psions who are sunk, Anglers (section 5, Echo), and the pressure of the fleet's scout when
  it is near.

### Sink

Step half out of the world. It costs one Hold to go under.

- Non-psions cannot see you. Psions can, as a dark shape rimmed in your colour.
- Bullets, beams and people pass through you; you pass through people and creatures. **Not walls.**
- You cannot touch anything in the world. To act you surface, which takes half a second and shows the tell.
- You hear the world as through deep water: sound muffled, speech only a murmur. Sink is for moving and reloading, not
  for listening in on people unseen, which was v3's worry about remote listening.
- Standing still while sunk is the fastest draw in the game. Moving costs Holds as you go.
- Noise pulls you up. A gunshot nearby drags you towards the surface, and an explosion or a Clatterbox (section 8) throws
  you out, stunned.

This is the ambush, the escape and the place to reload, but it is never safe: anyone with a gun can force you out by
making noise, and every psion in the room can see you.

### The Deep

A pocket of pure Undertow on its own small map: no light source, no sound at all, faint hexes underfoot, and once in a
while something vast and slow passing below. Fold's **Exile** sends people here for a few seconds. Nothing in the Deep
can hurt you. It is the worst ten seconds of most people's round.

### How it is built

Not a copy of the map. Copying grids is expensive and goes stale.

- **Same map, own layer.** Sunk psions and Undertow things sit on their own visibility layer that only psion eyes see.
  The game already does exactly this for Shadekin phasing (`VisibilityFlags.NullSpace` in
  `Content.Shared/Eye/VisibilityFlags.cs`; `Content.Server/_Starlight/NullSpace`, `Content.Shared/_Starlight/NullSpace`).
  It swaps the body's layer, gives a stealth shimmer, collides with nothing but special blockers, cannot touch the
  world, ignores blasts, pressure and heat, drags whoever it is pulling in with it, slides to a free tile on the way out,
  and is thrown out by a stun. A `BluespacePulseOnTrigger` device already forces everyone nearby back out, which is a
  Clatterbox. **None of it is switched on**: the code and actions are in the repo and nothing grants them. Xenonids have
  their own layer too (`VisibilityFlags.Xeno`). Sink is our own version of that system with walls
  made solid again, on a layer of its own (section 11).
- **It cannot be cheated.** The server only sends a player the entities their eye's layers cover, so a sunk psion or an
  Angler never reaches a non-psion's client at all, and neither do their footsteps. A modified client cannot reveal what
  it was never sent. Stealth, by contrast, only hides a sprite that is still sent, so Sink should use the layer and only
  borrow the shimmer.
- **The look is a screen overlay.** A shader grades the view to black and blue and draws the hex lattice in world space.
  Minds through walls are drawn the way the thermal goggles already draw bodies
  (`Content.Client/_White/Overlays/ThermalVisionOverlay.cs`).
- **The sound is the client's own mix.** The Coda song and the Lattice's Silence already set the master gain and fade
  music for one listener.
- **The Deep is a second map** made once per round, with a small dark grid. The game already sends people to maps of
  their own and back: the Field of Dreams (`WGFieldOfDreamsSystem.Banish`), the admin chess-dimension smite, and
  Polymorph, which keeps the original body on a paused map. Psionics makes its own the same way.

## 5. The six disciplines

*There are seven since 24 December: Mend, medical aid, is in section 14 with a kind power for each of these six.*

Each discipline is one of the fleet's natures, which is also the lore answer to "why can a psion do that?". The fleet
grants small requests that look like itself. Silencing a voice is the fleet's own preference. Killing a machine is its
contempt for noise.

Format: depth, name, cost in Holds, what it does. Then counters, and the hooks: where the game already does something
like it. A hook is proof and a reference; the module writes its own version (section 11). Each discipline also lists
alternates, so you can swap any of the four.

### Hush: silence

The fleet's own discipline. The one people will fear first, because it takes away the thing every player relies on.

| Depth | Power | Holds | What it does |
|---|---|---|---|
| 1 | **Hush** | 1 | One person you can see loses their voice for about 12 s. Nothing they say reaches anyone: not speech, not a whisper, not their headset. Those nearby see "*Their lips move. No sound comes out.*" Emotes, writing and PDA messages still work. |
| 2 | **Stillwater** | 2 | A bubble of absolute silence, three tiles across, for 15 s. Nothing inside makes a sound for anyone, inside or out: voices, footsteps, gunshots, alarms. Speech and radio do not leave it. Psions inside draw as if sunk. Every shot or blast inside cracks it, and enough cracks shatter it early. The ambush, the escape and the mid-fight reload. |
| 3 | **Severance** | 3 | Cut one person, or one room, off from the world for 45 s. Their radio, PDA and any comms console they touch send nothing and receive nothing; headsets only hiss. Nobody hears them call for help. |
| 4 | **Dead Air** | 6 | The fleet's silence falls on everything within about ten tiles for 20 s. All sound stops for everyone in it. No voice carries, no radio leaves, nothing rings or roars. Every psion inside draws at full speed. Everyone else feels the wrongness of it: slowed, aim shaking. When it lifts, everything that was missed plays back at once. |

- **Alternates:** **Throw Voice** (speak, or make a sound, from a spot you can see; your own voice, never someone
  else's name), **Deafen** (one person hears nothing for 10 s; the client's master gain to zero, as the Lattice's
  Silence does).
- **Counters:** short durations; emotes and writing; chrome halves it; Stillwater breaks under fire.
- **Hooks:** `SpeakAttemptEvent` (cancellable) and the upstream `MutedComponent` for voices; `RadioSendAttemptEvent` and
  `RadioReceiveAttemptEvent` (`Content.Server/Radio/RadioEvent.cs`) and the radio jammer for comms;
  `ListenAttemptEvent` for hearing; the client mix for sound. An RMC deafness system is already ported
  (`Content.Server/_WG/RMCCore/Deafness`).

### Null: the death of machines

The fleet's contempt for noise, turned outward. v3's Technopathy, made frightening.

| Depth | Power | Holds | What it does |
|---|---|---|---|
| 1 | **Snuff** | 1 | One powered thing you can see goes dead for 30 s: a light, a camera, a door's motor, a turret, a console, a radio, an energy weapon's cell. Silent, unlike an EMP. Only a flicker in your colour as it dies. |
| 2 | **Jam** | 2 | Every gun within four tiles of a spot you can see refuses to fire for 4 s. Ballistics jam and need clearing; energy weapons flicker dead. The click-click moment. |
| 3 | **Blackout** | 3 | Everything powered within seven tiles dies for 20 s, silently: lights, doors, consoles, turrets, energy weapons, cameras. Chrome seizes as it does under an EMP. Borgs and synthetics stagger and lose their modules. |
| 4 | **Dead Ship** | 6 | Lay a hand on any machine aboard a ship and its whole grid loses power for 20 s: thrusters, gyroscopes, guns, shields, lights, doors. Refused on stations and anchors, and refused while the ship's engines are burning, because a lit engine is too loud for the fleet to reach. |

- **Alternates:** **Override** (v3's Operate with the slow force: work doors and machines at a distance, force ordinary
  doors as slowly as a wire hack), **Null Body** (every implant, augment and powered device on one person dies for 60 s;
  a synthetic body collapses for a few seconds; the anti-chrome capstone).
- **Counters:** lit engines protect a ship; ballistic guns can be cleared; unpowered doors can still be prised; a Null
  psion is flesh and has no chrome of their own to fall back on.
- **Hooks:** `EmpPulse`, which fourteen systems already react to, and its disabled state; `GotEmaggedEvent`, which 26
  systems react to and the revenant's Malfunction already uses; the Shadekin Shadegen aura that puts out lights in a
  radius; the ninja's battery drain; the Augments module's EMP lock; the radio jammer; `ShotAttemptedEvent` (cancellable)
  for guns, through a new component so there is no clash with its 20 existing subscribers. Silent means calling these
  without the EMP's sound and sparks.

### Stasis: stillness of motion

The Matrix, Kylo Ren's held blast, Mass Effect's Barrier and Stasis.

| Depth | Power | Holds | What it does |
|---|---|---|---|
| 1 | **Catch** | 1 | For two seconds, the next shot at you stops a hand's breadth away and hangs there, then drops. Beams splash on a single hex and die. A reaction, so timing is the skill. |
| 2 | **Barrier** | 2 | A shell of hexes in your colour for 20 s that soaks a fixed amount of shot and thrown damage, flaring where it is hit, cracking, then shattering. |
| 3 | **Hold** | 3 | Freeze one person or object you can see for 4 s. They cannot move, act or fall, and nothing can hurt them while held: bullets stop at their skin. It is control, not a kill combo. On a dying person it lasts a minute and stops the bleeding and the clock: the medic's psion. |
| 4 | **Stop** | 6 | A dome four tiles across for 10 s. Every round that enters stops dead and hangs in the air, rimmed in your colour; every beam splashes on the dome; anything thrown freezes. When it ends you choose: let it all fall, or **Return**, and every held round flies back the way it came. |

- **Alternates:** **Ward** (v3's pane of field blocking a doorway), **Stasis Lock** (freeze a door, a lift or a blast
  door as it is for 20 s).
- **Counters:** melee walks straight through Catch, Barrier and Stop; explosions crack them fast; Hold protects the
  target as much as it traps them.
- **Hooks:** bullets are physics bodies with velocity, so a system can zero them, hold them and throw them back; beams
  are traces, and the ship shields already cut a beam short where it crosses a field (`WGShipShieldHitscanTraceEvent`,
  raised in `HitscanBasicRaycastSystem`) and absorb rounds at a perimeter with a hex visual and impact ripples
  (`Content.Server/_WG/ShipShields`). The deflector there even slows rounds instead of stopping them. At the size of a
  person, the Zaslon hand shield in Augments already stops shots, beams and blows in its front arc, decided in shared
  code so the shooter's own client stops its predicted bullet at the shield (`SharedWGHandShieldSystem`); the reflex
  booster makes a bullet miss through `ProjectileReflectAttemptEvent`. Catch and Barrier are those, all the way round, and
  Mono's personal shield already soaks damage before it lands (`Content.Shared/_Mono/PersonalShield`).
- **Hold** works as Goob's stasis does: `InsideStasisComponent` blocks movement, speech, emotes, use, attacks,
  pickups, pulls and being interacted with, cancels all damage, and comes with a screen-border shader for the frozen
  player (`Content.Shared/_Goobstation/ChronoLegionnaire`, `Content.Client/_Goobstation/ChronoLegionnaire/Overlays`).
- **Stop** is Mono's BlackFlash technique, applied to rounds: it zeroes a body's velocity and spin every tick until a
  release time, then throws it (`Content.Shared/_Mono/BlackFlash/BlackFlashSystem.cs`). Store each round's velocity and
  shooter as it is caught; on Return, throw it back and make the psion its shooter, as `ReflectSystem` already does when
  it turns a shot round. Two catches to handle: the ported RMC gun prediction hides the real round from its shooter and
  flies a local copy (`Content.Client/_RMC14/Weapons/Ranged/Prediction/GunPredictionSystem.cs`), so a caught round must
  be marked `IgnorePredictionHide` and its copy removed, or the shooter sees their bullet sail on; and very fast rounds
  are resolved by raycast, so a dome has to sweep their path each tick as the ship shields already do.
  A round also reaches ahead of its own middle (a bullet by 0.4 of a tile, a rocket by 0.45), so a worn field takes it by
  the nose, or it would touch the body, and a rocket go off, before the field had it. Caught, it touches nothing.

### Kinesis: the weight of the deep

The Force and biotics. The fleet lives at the bottom of something, and this is its pressure.

| Depth | Power | Holds | What it does |
|---|---|---|---|
| 1 | **Grip** | 1, then a slow drain | v3's Grip, as Kiki ruled it: hold an object at the cursor, swing it, flick it to throw it. What it can carry grows with depth. From the first it also takes anybody who is down, whatever put them there, to get them out (Kiki, 2026-12-24). |
| 2 | **Pull** | 2 | Yank a person to your feet, knocked down; or tear the weapon out of their hands and into yours. |
| 3 | **Lift** | 3 | Raise a person off the floor for 4 s, helpless. Then let them down, or spend 1 more to **Slam** them into the floor or **Throw** them. |
| 4 | **Crush** | 6 | The weight of the abyss on one person or a two-tile patch: pinned flat, blunt damage climbing every second for as long as you stay still and keep them in sight (up to 8 s). Floor cracks round them, the edges of their screen go dark. Any hit on you breaks it. The Force choke. |

- **Alternates:** **Shove** (a cone push that throws everything loose and staggers people), **Well** (Mass Effect's
  Singularity: a point that drags everything loose, people included, into itself for 6 s).
- **Counters:** line of sight; the Crush breaks if the psion is hit; buckled or magbooted targets resist pulls.
- **Alternates (cont.):** **Haunt**, the poltergeist: three loose objects near a target lift and go for them for 10 s.
  Upstream's Animate spell already turns objects into flying hostile mobs (`Content.Shared/Magic/Systems/AnimateSpellSystem.cs`).
- **Already in Wolfgate:** the MODsuit's Kinesis module is telekinesis as gear: grab on mouse down, release on mouse up,
  the cursor streamed to the server, which steers the object (`Content.Shared/_WG/Modsuits/Modules/ModKinesisSystem.cs`,
  `Content.Client/_WG/Modsuits/ModKinesisInputSystem.cs`). The Grip is that input in an empty hand. Like Zaslon and
  Barrier, it is a deliberate mirror: chrome and the field reach the same fantasy by different roads.
- **Hooks:** the tether gun holds its target on a physics mouse joint to an anchor the client moves, which is what
  makes it smooth (`Content.Shared/Weapons/Misc/SharedTetherGunSystem.cs`); `ThrowingSystem`, routed so the ThrowSweep
  module still stops throws passing through walls; the Explosion module's shove, which already throws mobs and items
  away from a point with cover checks (`Content.Server/_WG/Explosion/ExplosionShockwavePushSystem.cs`); upstream's
  RepulseAttract for a radial push or pull; the gravity well's pulse for Well; BlackFlash's hitstop for Lift.

### Fold: tunnelling

Teleportation, framed as the field being everywhere at once.

| Depth | Power | Holds | What it does |
|---|---|---|---|
| 1 | **Blink** | 1 | Step to a spot you can see, up to six tiles, through people and gaps. Never through walls or glass. |
| 2 | **Entangle** | 2 | Mark one thing you touch or see (free). Later, for 2 Holds, swap places with it while it is within twelve tiles: an enemy into your ally's line of fire, an ally out of danger, you out of a locked room via the crate you marked. |
| 3 | **Exile** | 3 | Push one person within three tiles into the Deep for 10 s. They vanish with a soundless implosion. Then they come back where they stood, knocked flat and shaking. |
| 4 | **Gate** | 6 | A pair of rifts between where you stand and a **Seam** you pressed into the world by hand earlier: a thin place, invisible to the living, that marks where to surface, anywhere, even aboard someone else's ship. Anyone can walk through for 20 s. A ship burning its engines or under alarm refuses it. |

- **Alternates:** **Tunnel** (step through one wall tile; never a hull or a reinforced wall), **Recall** (from anywhere
  on the same grid, surface at your Seam).
- **Counters:** line of sight; Exile has a short wind-up and short reach; lit engines and alarms protect ships from
  Gates; Seams can be found and closed (psions see them in Look; a scanner could too).
- **Hooks:** the magic Teleport spell (Blink to a seen spot), the ninja dash's line-of-sight check and White's blink
  with its wall clamp; the magic `VoidApplause` spell, which already swaps the caster with a target (Entangle); the
  Jaunt polymorph, three seconds as a body that passes through walls (Tunnel); upstream item recall; portals and
  `OnAttemptPortalEvent` to veto them (Gate). For Exile, the
  Field of Dreams already does the hard part: a hex-floored pocket map made the first time it is needed, and a public
  `WGFieldOfDreamsSystem.Banish(mob, time)` that holds a player there and sends them home
  (`Content.Server/_WG/FieldOfDreams`). The Deep is our own darker, silent sibling of it.
- **Drift's navigators** fit here best: a navigator is someone who feels where the field folds. Nothing needs holding
  open for them yet.

### Echo: the observer

Minds, fear and summoning. The fleet watches; observation changes what is watched.

| Depth | Power | Holds | What it does |
|---|---|---|---|
| 1 | **Read** | 1 | In Look you see every mind out to ten tiles, through walls, coloured by how it is: calm, afraid, hurt, dying. That comes free. Spend 1 to mark one person and see their light wherever they go for a minute. |
| 2 | **Unobserved** | 1 | Where nobody is looking, you can be anywhere. While no living eye has you in sight, step to any spot within eight tiles that no living eye has in sight either and that you could walk to without passing a door, with no shimmer and no sound. You only move between the places nobody is watching. Turn the corner and they are closer. |
| 3 | **Dread** | 3 | The fleet looks at one person through you for 20 s. The Undertow bleeds into their world: hex seams in the walls, a shape under the floor, their own heartbeat and nothing else. Their aim shakes and they drop what they hold. |
| 4 | **Summon** | 6 | Call an **Angler** up out of the Undertow: a deep-sea fish in black hexagon plates, with needle teeth, one eye and a lure in your colour. A ghost takes it through the normal ghost roles window for three minutes, bound to you: it cannot stray past fifteen tiles from you, it passes through people, only psions see it until it strikes, and its touch is cold and silencing. With no ghost in ten seconds it follows you by itself and turns on whoever hurts you. When it dies it comes apart into hexes. |

- **Alternates:** **Echo of the Dead** (raise the last moments of someone who died here: their shape, and their last
  words spoken again; the Remade already keep a corpse's last lines in `WGLastWordsComponent`), **Motes** (small
  hard-light lights in your colour that light the dark and see for you), **Afterimage** (a walking copy of you while you
  sink away; close to the Kagemusha holo decoy in Augments, so only if it is made clearly different).
- **Unobserved** is the one I would fight for. It is the purest quantum idea in the set (you are only real where you are
  observed) and the most frightening thing a psion can do, and it does no damage at all.
- **Counters:** Dread and Anglers are seconds and minutes, not the round; chrome blunts Dread; Anglers are killable and
  leashed.
- **Hooks:** the thermal overlay for Read; for Unobserved, an occlusion check from every living player in range (the
  game's sight is all-round with walls blocking, so "unobserved" means out of everyone's line of sight) and the
  Kagemusha decoy's flood fill, which already finds landing tiles that stop at walls, doors and airtight tiles; the Lattice's
  hallucinations, shown to one player only (`WGLatticeHallucinationEvent`), Paracusia's client-only false sounds, and the
  Remade's stress effects (shaking aim, dropped items) for Dread. For the Angler, upstream's Guardian is nearly the whole
  thing: a spirit bound to a host, on a leash, withdrawn into the host when recalled (`Content.Server/Guardian`); the
  bible familiar shows a summon offered as a ghost role, and the Rat King gives NPC servants orders through their AI
  blackboard.

### The core every psion has

**Be Still** (draw), **Look**, **Sink** and **Overdraw**. These are the wheel's middle and the gauge, and they are what
a latent gets before the organ.

### Combinations worth building towards

Some pairs a player will discover, and that the designs above already allow:

- **Stop, then Throw:** a primary Stasis psion with Kinesis as secondary freezes a volley, then flings the held rounds
  harder than Return does.
- **Stillwater, then draw:** a Hush psion makes their own quiet in the middle of a firefight and reloads inside it.
- **Entangle, then Snuff:** mark the enemy's gunner, swap with them, kill their gun.
- **Exile and Unobserved:** the target is gone for ten seconds, and when they come back you are not where you were.
- **Severance and Dead Air:** nobody in the room can hear anything, and nobody outside it knows.

## 6. The Undercurrent: roleplay, with consent

Section 5 is for conflict. The Undercurrent is the other half: small, private effects a psion can share with someone who
has said yes. Mind control lite, as Kiki put it: suggestions and urges, never control. A switch on the wheel flips it
from **Powers** to **Undercurrent**. Every psion gets the whole page whatever their discipline, latents included, and
it costs no Holds.

Mock-up: `undercurrent_concept.png` (the flipped wheel, what the other person sees, and the Consent tab).

### The rules

- **Both people opt in.** It only reaches people who have turned on its toggle under Adult content in the Consent tab,
  and only a psion who has Adult content on can open the page. Nobody else is affected and nobody else sees anything.
- **Suggestion, never control.** Nothing here moves a character, speaks for them or emotes for them. A thought is a line
  they can ignore. An urge comes with a button they can press to play along, and nothing happens unless they do.
- **One click to stop.** While anything is active they have a **Shake It Off** button: it clears everything from that
  psion at once and quietly shuts them out for the rest of the round. The psion only learns that the person is out of
  reach. Turning the toggle off ends everything instantly.
- **Not a weapon.** Nothing can start on someone who has been in a fight in the last half minute, and everything ends
  the moment either of them is hurt or fires. A tint never reaches past the outer edge of the screen, and a thought
  never looks like a system message or like speech.
- **Free, but paced.** No Holds, no silence tell, and Null pays it no attention: ripples are beneath her notice. Each
  effect has a short cooldown per person, so nobody can flood a screen.

### The toggles

Three new toggles, indented under **Adult content** in the Consent tab. The tab already indents anything with
`requires` and greys it out while the toggle above is off, so this part is data only:

```yaml
- type: consentToggle
  id: WGPsionicUndercurrent
  name: Psions may reach my mind
  description: Lets psions who also have Adult content on use the Undercurrent on you, such as tinted edges, phantom touches, feelings and thoughts that seem your own. Nothing takes control of your character, and you can shake it off at any time. Needs Adult content.
  sortKey: 0-adult-3
  requires: GenitalMarkings

- type: consentToggle
  id: WGPsionicSuggestions
  name: Including thoughts and urges
  description: Lets them plant thoughts and urges, in their own words. You can always ignore them.
  sortKey: 0-adult-4
  requires: WGPsionicUndercurrent

- type: consentToggle
  id: WGPsionicAskFirst
  name: Ask me before a new psion reaches me
  description: The first time a psion reaches for you in a round, you choose whether to let them.
  sortKey: 0-adult-5
  requires: WGPsionicUndercurrent
  defaultOn: true
```

`GenitalMarkings` is the stored ID of the Adult content master switch (kept so old rows survive), so these follow it
exactly as the two anatomy toggles do.

### The page

- **The switch.** Above the wheel: **Powers | Undercurrent**. The wheel remembers which page it was on. On the
  Undercurrent page the cells are rimmed in the psion's own colour instead of fleet blue, so nobody mistakes one page
  for the other. With reduced motion the flip is instant.
- **Reach first.** The centre cell is **Reach**: settle your attention on one person you can see. The other six act on
  them until you let go or they move out of range. If they asked to be asked, the first Reach of the round shows them
  a small card naming you, with **Let them**, **Not now** and **Never this round**.
- **No list of who said yes.** Reach on someone who hasn't opted in, has shut you out or is in a fight fails the same
  way every time: *Your reach finds nothing to hold.* Nobody learns another player's consent settings from it.

### The powers

| Power | What they feel | What the psion picks | Pace |
|---|---|---|---|
| **Reach** (centre) | Nothing yet, or the card if they asked to be asked. | One person in sight. | One person at a time |
| **Tint** | The edges of their sight take on a colour: steady, a slow breath or a heartbeat. | A colour (their own or any), the pattern, faint or clear. | Up to two minutes; held still under reduced motion |
| **Thought** | A thought surfaces as if it were their own: *You think a walk to the observation deck would be a good idea.* | Their words, in a frame. | One every 30 s; needs the thoughts toggle |
| **Urge** | A small pull, with a button to go along with it: *You feel like humming.* | One from a list: hum, smile, sit down, stretch, yawn, blush, look at you, follow you. | One every 30 s; needs the thoughts toggle |
| **Feeling** | A mood washes over them, with a light touch on the screen to match: warmth turns the edges amber, sleepiness dims them. | Warmth, calm, giddiness, curiosity, longing, unease, sleepiness, safety, homesickness. | One every 20 s |
| **Touch** | A sensation with no hand behind it. | A brush on the shoulder, fingers through the hair, a squeeze of the hand, a chill down the spine, warmth between the shoulder blades, a tap on the nose. | One every 10 s |
| **Thread** | For a while they know which way you are: a soft glow on the side of their screen that faces you, brighter as you come closer. | How long, up to five minutes. | One at a time; they can cut it |

Thought frames, all in Fluent: *You think … would be a good idea.* *You can't stop thinking about …* *Somehow, … feels
right.* *You suddenly remember …* *You find yourself wanting …* Or the psion's own words, up to about a hundred
characters, in the same italic thought style and never in quotes. It reads as a thought, not a voice, which keeps the
fleet's rule that nobody hears it (section 2).

- **Alternates:** **Glimpse** (a picture behind their eyes for a few seconds, from a fixed set: stars, deep water, the
  hex lattice, snow, candlelight), **Motes** (small lights in your colour drifting round them, which only they see),
  **Linger** (for a few minutes their thoughts keep drifting back to you: *You catch yourself thinking about Mara
  again.*).
- **Discipline is flavour, not a gate.** Every psion gets every power; their discipline only changes how it looks. A
  Null psion's Tint flickers like a failing light, a Fold psion's Thread jumps instead of sliding, an Echo psion's
  thoughts trail a faint echo of their last word. That is one field on each power's data, nothing more.

### What they see

- Thoughts, urges, feelings and touches arrive as italic lines in their chat, in the psion's colour, with a small hex
  mark: never in a system colour and never in quotes. Hovering the mark names who sent it, so it stays subtle but is
  never anonymous.
- Tint, Thread and Feeling's touches are an overlay on their screen only.
- **Shake It Off** sits by the chat while anything from a psion is active.

### Moderation

- Every use is admin-logged with its words, so a report can be checked in seconds.
- Admins can take the page away from one psion.
- Typed words go through the chat sanitiser: no markup, no links, a length cap.
- A player without Adult content on never sees the page and never receives anything from it.

### How it is built

- **Consent** is the existing system: `HasConsent` on the server for every use, for both people. To end effects the
  moment a toggle goes off, listen for `EntityConsentToggleUpdatedEvent` on a psionics component on the person. The
  Genitals module already subscribes that event on `ConsentComponent`, and a second subscriber to the same pair crashes
  the server at startup.
- **Lines in chat** go to one player in an existing channel with a colour override, as the examine card and the
  contracts board already do (`ChatMessageToOne`). No new chat channel, so no edit to the chat code.
- **Tint and Thread** are one screen overlay in the module, driven by a component sent only to its owner
  (`SendOnlyToOwner`, as on `PacifiedComponent`). No other client even learns that a tint exists. For Thread the
  server sends a direction about once a second, so it works when the psion is out of view.
- **Urges** run the emote on the server only when the person presses the button, through the ordinary emote path, so
  it is shown and logged like any emote they type.
- **The page** is client UI. The server checks every request (consent, sight, range, combat, cooldown), so a modified
  client gains nothing.

## 7. What makes a psion feared

The fantasy: if you let a psion prepare, they will wreck you. If you rush them loudly, they are a person with no armour.

- **Everything they do is real and immediate.** No "small requests". A Hush lands now; a Stop stops every round.
- **The silence tell.** People learn to dread the room going quiet. Fear needs warning to work, and this is the warning.
- **They are rare.** Null keeps their number in check, and depth four should take real time.
- **They are unknowable.** A psion's hex is invisible to others, so nobody knows how loaded they are. That doubt is
  most of the fear.
- **They are known by colour.** A psion's colour becomes their signature, and a reputation follows it: "the green one".

And the lines that keep it fun for the people on the other end:

- **Seconds, not minutes.** Every hostile power on a person lasts seconds. Fear comes from the moment, not the duration.
- **Bodies and senses, never minds.** A psion can silence you, blind you to everything but dread, lift you, crush you,
  exile you. They cannot make you say or do anything. The Undercurrent (section 6) is the one place a psion touches a
  mind: only with consent, and only as suggestion.
- **Everything has a counter that does not need a psion** (section 8).
- **Everything is admin-logged,** as the Signals already are.

## 8. Counterplay for everyone else

**Noise is everyone's weapon against psionics,** and that should be visible in the world.

- **Being loud.** Gunfire, alarms, running engines and blasts strip Holds and stop drawing and sinking. Rushing a psion
  with guns blazing is a real tactic.
- **Clatterboxes.** A cheap grenade that clatters and shrieks for 20 s. Within six tiles psions lose Holds fast, cannot draw
  or sink, and anyone sunk is thrown out, stunned. Security and mercenaries carry them.
- **Chrome is armour.** A person with powered implants is loud to the field. Hush, Dread, Hold, Lift, Exile and Crush
  last half as long on them. Synthetics (borgs, IPCs, the synthetic toggle) are too loud to grip at all: those powers
  fail on them. But Null hits chrome and synthetics hardest. So the augmented merc is the natural psion-hunter, and Null
  is the psion's answer. Neither simply wins.
- **Damping restraints.** Cuffs or a collar that hum. A restrained psion cannot draw or spend. How a psion is held
  prisoner.
- **White-noise generators.** A ship machine that makes the whole hull loud: no psion can draw, sink, Gate in or Dead
  Ship it while it runs, its own crew's psions included. Ships choose to be quiet (psion-friendly) or loud
  (psion-proof), and the choice costs power.
- **Drugs.** WolfChem already has haloperidol and psicodine for bringing a mind down. A dose that dulls the draw (no
  new Holds for a few minutes) is the medical counter, and the thing a psion fears finding in their drink.
- **Other psions.** They see the sunk, read the Undertow's weather, and can make their own Stillwater against a Hush
  psion's.
- **Consent where it matters.** Wolfgate already gates mind-touching powers behind a consent toggle (the cortical
  borer's `WGCorticalBorerEntry`, on by default). Dread and Exile are the two I would put behind one, so a player who
  does not want that kind of horror in their round can opt out without anyone knowing.

## 9. Null, the director, in v4

Everything in v3's section 6 stands (accounts, variables under `wg.psionics.*`, the panel, the response list, the
safeguards, the rulings). What changes:

- **Per psion:** Holds and capacity, not Coherence; time sunk; overdraw debt; attention.
- **New variables:** draw rate per noise level and in Wells; decoherence rate per noise level; overdraw limit and its
  costs; tell radii; every power's cost and duration; whether ship-scale powers (Dead Ship, Gate) are allowed at all.
- **New responses:** the Stilling; "the fleet looks through you" (a rare gift: a full hex at once and black eyes for a
  minute, paid for after with a long Stilling); the scout moving, which shifts where the field is strongest, so "the
  field is strong over Crocus tonight" is something Null can make true.
- **Noise first.** Null hears gunfire and blasts as the Remade Director does. But the Remade Director already subscribes
  `GunComponent` + `GunShotEvent` (`Content.Server/_WG/Remade/Director/WGRemadeDirectorSystem.Hearing.cs`), and a second
  subscription to that pair crashes the server at startup (AGENTS.md, engine traps). So the first step is a small
  **Noise** module: lift the Remade's hearing into one shared ledger of noise per place, raised as one broadcast event,
  and have both directors read it. Engines, alarms, white-noise generators and Clatterboxes feed it too. Speech never does.

## 10. What the engine can do, if we really play

The short answer: **almost everything in the brief has already been done somewhere in this repo**, usually by a
fork layer for some other purpose. That makes it proven, not borrowed: the module writes its own versions (section
11), and the right-hand column is where to read how.

### The table

| You want | Possible? | How | Already in the repo |
|---|---|---|---|
| Stop a bullet in the air, then send it back | **Yes** | Rounds are physics bodies: zero the velocity every tick (or pause the entity, which physics skips), then throw | Mono BlackFlash hitstop; `ReflectSystem` turns shots round and takes over as shooter; `SetEntityPaused` in the Remade Signals |
| Stop a bullet on the shooter's own screen, with no lag | **Yes** | Decide the block in shared code so the shooter's client predicts it | Zaslon hand shield (`SharedWGHandShieldSystem`) |
| Stop a laser | **Partly** | Beams are instant traces, so you cut them short at a field; you cannot hold one in the air | `WGShipShieldHitscanTraceEvent` in `HitscanBasicRaycastSystem` |
| Silence one voice | **Yes** | Cancel speech; block radio send | `SpeakAttemptEvent`, `MutedComponent`, `RadioSendAttemptEvent` |
| Garble speech for some listeners only | **Moderate** | Needs a hook inside `ChatSystem`'s per-listener send | The language system already sends each listener a real or obfuscated line; the Deafness port adds per-listener hooks |
| Deafen one person | **Yes** | Their client's master gain to zero; refuse what they would hear | Lattice Silence (`WGDriftSoundSystem`), `ListenAttemptEvent`, ported RMC deafness |
| Silence a place for everyone | **Yes** | Server stops speech and radio leaving it; each client mutes sounds whose source is inside it | `WGDriftSoundSystem` already finds every new sound on the client |
| Make the world sound like it is under water | **Yes** | EFX reverb preset, pitch and occlusion on every world sound, for one player | WolfChem's `WGDrugAudioSystem` ("Underwater", "Psychotic", muffled through a wall) |
| Kill one machine, a room, a ship | **Yes** | Power is per device and per grid | `EmpPulse` (14 listeners), `GotEmaggedEvent` (26), the Coda's ship-wide APC flutter (`WGCodaFlutterComponent`) |
| Freeze a person | **Yes** | A component that blocks every action and all damage | Goob `InsideStasisComponent` with its screen shader |
| Telekinesis at the cursor | **Yes** | Stream the cursor, steer the held body | The MODsuit Kinesis module; the tether gun's mouse joint |
| Lift, pull, throw a person | **Yes** | Throwing, a physics joint, a hitstop, or no gravity for one body (`IsWeightlessEvent`) | `ThrowingSystem`, BlackFlash, RepulseAttract, gravity well grenades |
| Blink, swap, phase through walls | **Yes** | Teleport with line of sight; swap; a wall-passing body | Magic Teleport and `VoidApplause`, ninja dash, White blink, Jaunt |
| A dimension only psions can see and enter | **Yes**, and cheat-proof | A visibility layer; the server never sends hidden things to anyone else | Shadekin NullSpace (dormant), revenant ghost layer, Remade Signals, xenonid layer |
| A pocket dimension to throw people into | **Yes** | A map of its own, made when first needed | Field of Dreams `Banish`, chess-dimension smite, Polymorph's paused map |
| Show each player a different world | **Yes** | Visibility masks, client-only effects, per-player overlays | Lattice hallucinations (client-only), Remade glimpses, Paracusia |
| See minds through walls | **Yes** | A world-space overlay that draws bodies over walls | White thermal vision |
| A summon that a dead player plays | **Yes** | A ghost role, bound and leashed; NPC orders through the AI blackboard | Guardian, the bible familiar, Remade Signals, MobCaller |
| See through another's eyes | **Yes** | Move the camera, keep the view subscribed | Xenonid watch (`XenoWatchSystem`), Rat Overwatch |
| Particles | **No, fake them** | No engine particle system; short-lived client sprites and trails | InteractionParticles, Goob's trail system (a Blink after-image) |
| Fear | **Yes, as effects** | There is no fear stat; build it from hallucinations, sound, aim shake | Lattice Drift effects, Remade dread and stress |
| Tint the edges of one player's screen | **Yes** | A screen overlay on their client alone | Goob stasis's screen-border shader |
| A thought that reads as their own | **Yes** | A private line in chat, in a colour, to one player | The examine card and contracts lines (`ChatMessageToOne`) |
| An urge they can accept | **Yes** | A card with a button; the server runs the emote only when it is pressed | New UI; the emote itself is the ordinary path |
| Mind control | Possible | Borer-style parked mind | Cortical borer. **Ruled out**, and I would keep it out; the Undercurrent is the consented, cosmetic version |
| Stop time | **No, fake it** | One tick rate for everything: no per-entity time. Freeze the bodies, the rounds and the sound instead | Goob's TimeStop was never ported; stasis and hitstop cover the fantasy |

### If we really play

The showpieces, each one buildable from the table:

1. **The bullet wall.** A Stop dome full of hanging rounds, each rimmed in the psion's colour, then every one of them
   going back the way it came. Hitstop, a stored velocity and a reflect, with the ship shields' hex ripple at the size of
   a person.
2. **The silence that eats a room.** Dead Air: every client mutes every sound from inside, speech and radio stop at the
   edge, and when it lifts, everything that was missed plays back at once (the Lattice Silence already does the
   playback).
3. **The Undertow view.** The world graded to black and fleet blue, the hex lattice drawn across the floor, minds as
   lights through the walls, gunfire as rings spreading on dark water, every sound underwater. One overlay, one audio
   preset, and the noise ledger the server already keeps.
4. **The frozen frame.** A player caught in Hold sees their own screen stop: the last frame held, grey at the edges,
   until it lets go. A screen-space overlay is handed the screen texture every frame, so keeping one and drawing it
   again is plausible. It needs a short spike to prove.
5. **Exile.** A soundless implosion, ten seconds of black water and hexes and something enormous passing underneath,
   then back on the floor where they stood. The Field of Dreams already does the round trip.
6. **Unobserved.** One occlusion check from each living player nearby, on use only. The cheapest power in the set and
   the one people will talk about.
7. **Dead Ship.** A boarding psion lays a hand on a console and the whole hull goes dark, using the same per-APC power
   cut the Coda's failures use, with no sparks and no sound.
8. **Anglers in the dark.** A summon on the Undertow layer: psions see it hunting; everyone else sees nothing until it
   strikes. The revenant already lives on the ghost layer and steps into the normal one to act.

### The real limits

- **One clock.** The engine runs every entity at the same tick rate. True slow motion or a time stop for one entity is
  not possible; everything "frozen" is held, blocked or muted instead. In practice the fantasy survives.
- **Beams are instant.** A laser can be blocked, cut short or bent at a surface, never held in the air. Only physical
  rounds can hang.
- **The client engine is stock.** Lupine is engine v295.0.3 plus server-side patches, and players run the unmodified
  client (`Docs/_WG/Engine`). Everything a player sees and hears has to be built in content: shaders, overlays, the
  audio system. All the effects above are content-side already. Real particles, new render hooks and slowing what the
  client predicts would need a forked launcher, which is a separate decision. Server-only engine work (per-player
  network filtering, say) stays possible.
- **Prediction.** Anything decided only on the server lags for the person doing it. The powers that must feel instant
  (Blink, Catch, Barrier, the Grip) belong in shared code, as the Zaslon shield and White's blink are.
- **Scale.** About 120 players at peak, six-hour rounds, 330k entities at the start and 800k later. No per-tick scans,
  no entity per sound, spread periodic work with `WGTickSpread`, and nothing that wakes dormant planet ground.

## 11. One module, self-contained

Kiki's brief for the build: psionics lives in its own module and does not depend on upstream updates. Credit what we
take; own everything we can.

### The module

**Psionics**, in `_WG/Psionics` in every area. It holds Holds, the wheel and both its pages, the gauge, Be Still,
Look, Sink, the Undertow layer and overlay, the Deep and its map, every power, the Undercurrent, the Clatterbox, the
damping restraints, the white-noise generator, the Latent trait, Null and her panel, the guidebook pages and this
document.

| Area | Path |
|---|---|
| Code | `Content.Server/_WG/Psionics`, `Content.Shared/_WG/Psionics`, `Content.Client/_WG/Psionics` |
| Tests | `Content.IntegrationTests/Tests/_WG/Psionics`, `Content.Tests/_WG/Psionics` |
| Data and text | `Resources/Prototypes/_WG/Psionics`, `Resources/Locale/en-US/_WG/Psionics` |
| Art, sound, shaders | `Resources/Textures/_WG/Psionics`, `Resources/Audio/_WG/Psionics` |
| The Deep | `Resources/Maps/_WG/Psionics` (only the server loads it) |
| Guidebook | `Resources/ServerInfo/_WG/Psionics` |
| Design | `Docs/_WG/Psionics` |

It has one neighbour on purpose: **Noise**, a small module of its own. One ledger of how loud each place is, per grid
and per patch of open space, fed by gunshots and blasts (lifted out of the Remade Director's hearing, which then reads
the ledger like everyone else), running thrusters, alarms, Clatterboxes and white-noise generators. Never speech. It
fades on a timer, raises one broadcast event, and sends each client a coarse level for the grid they are on, which the
Undertow's weather and the gauge's flicker are drawn from. It is separate because the Remade need the same ledger and
the gunshot event can only have one listener (section 9).

### Five rules that keep it ours

1. **Learn from other forks; never call them.** Every "already in the repo" in sections 4, 5 and 10 is proof that
   something works and a place to read how. The module writes its own version: its own phasing, stasis, hitstop and
   pocket map. A Monolith merge can rename, rewrite or delete `_Starlight`, `_Goobstation` or `_Mono` code and
   psionics will not notice.
2. **Meet the rest of the game only at seams.** Where psionics must touch code it does not own (speech, radio, guns,
   rounds, beams, damage, power, actions, ghost roles, chat, consent, alerts), it goes through public events and APIs,
   one seam file each under `Hooks/`, and every seam has an integration test that fails if a merge changes it. After a
   Monolith merge, the psionics fixture (`test.ps1 -Test`, about 30 s) says whether psionics still works.
3. **Subscribe only on our own components.** A directed event goes on a psionics component (`WGHushed`,
   `WGPsionicHeld`, `WGUndercurrentTarget` and so on), never on an upstream one. No merge can then add a second
   subscriber that crashes startup, and psionics never takes a pair another module needs.
4. **No upstream edits where there is another way.**
   - The Undertow's visibility layer is a constant in the module (bit 14, out of the way of flags added from the low end;
     it was bit 6 until AiSight took that one in December 2026), not a new line in `VisibilityFlags`, with a test that
     fails if any flag ever claims the same bit. A new enum line would not catch that: C# accepts two names for one value
     without a word.
   - Beams are cut through the trace event the ShipShields module already raises in the hitscan raycast. I would
     rename it to a neutral `WGHitscanTraceEvent` so psionics doesn't lean on shields; that raise is already inside a
     marked block.
   - CVars (`wg.psionics.*`) are declared in the module; the engine finds them by itself. The gauge is an alert
     prototype. Chat lines use existing channels. Consent toggles are data.
   - What I can't avoid without contortions: the wheel's key and its default binding (`ContentKeyFunctions`,
     `keybinds.yml`, as `OpenConsentWindow` was added) and a `LogType` for admin logs, in the high range Wolfgate
     already uses. Each is one marked line in a registry file other Wolfgate modules already mark.
5. **Names nobody else will use.** A `WG` prefix on every ID, component and CVar. Never the names Wolfgate stripped
   from its species when it dropped the old psionics (`PotentialPsionic`, `InnatePsionicPowers`, `PsionicBonusChance`,
   `PsionicallyInsulated`, `PsionicsDisabled`), so a future merge, or a port of another fork's psionics, cannot
   collide with ours.

### Credits

Nothing is copied yet, so nothing is owed yet. These are the references, and what copying from each would mean.
Writing our own is the default: the techniques are small, and it keeps the whole module under one licence (AGPL).

| We learn from | For | Source | Licence | If code is copied |
|---|---|---|---|---|
| `_Starlight/NullSpace` | Sink | Starlight, via HardLight (brought in by the Species module) | Starlight License (`LEGAL.md`) | Name the Starlight project with a link; the copied files stay under the Starlight License and the README says so |
| `_Goobstation/ChronoLegionnaire` | Hold | Goob Station | No SPDX header, so `LEGAL.md` applies: MIT if contributed before 1 July 2024, AGPL after. Check the file's history first | Keep any MIT copyright line in the README; a `Co-authored-by` trailer per author |
| `_Mono/BlackFlash`, `_Mono/PersonalShield` | Catch, Barrier, Stop | Monolith | As above | As above |
| `_White/Overlays/ThermalVisionOverlay` | Read | White Dream | As above | As above |
| Magic (`VoidApplause`, Animate), `Guardian` | Entangle, Haunt, the Angler | Space Wizards (upstream) | As above | As above |
| `_RMC14` gun prediction | The Catch and Stop seam | RMC-14 | AGPL-3.0-or-later (SPDX header) | Not copied; psionics only marks its rounds |
| Wolfgate's own: Lattice Silence, WolfChem drug audio, Field of Dreams Banish, ModKinesis, ShipShields, Zaslon, Kagemusha's flood fill | Many | Wolfgate | AGPL | Copy freely; note the source in the README so a fix in one can travel to the other |

### Powers as data

One prototype per power (`wgPsionicPower`): its page (Powers or Undercurrent), discipline, depth, cost, targeting
(self, person, spot, area), range, duration, tell radius, refusals (chrome halves it, synthetics are immune, a consent
toggle) and a list of effects. Each power is also an ordinary action underneath, so it can sit on the hotbar, as v3
said. New powers, alternates and Null's special events then cost YAML, not systems.

### Where things live

- **Holds** sit on a component sent to its owner only. Nobody else learns how loaded a psion is, which is the design and
  also saves bandwidth.
- **Shared code** for what must feel instant: Blink, Catch, Barrier, the Grip. **Server** for the rest.
- **The Undercurrent** is server-checked and client-drawn (section 6).

### Rules the build must follow

- **The trait.** The Latent quirk goes through the trait system and must be placed in
  `Resources/Prototypes/_WG/Traits/layout.yml` or `TraitLayoutTest` fails. Hemophagia
  (`Content.Server/_WG/MeridianTraits/Hemophage`) is the model for a trait that grants an organ-held power set with
  refusals and a dormant state. Synthetics are gated with the biotype gates, and since 2026-12-29 in one place for every
  way in: `WGPsionicsSystem.MakePsion` makes nothing of a machine (`WGPsionicBodyHooks.IsMachine`).
- **Persistence.** Depth is saved on the character, as augments are.
- **Chat.** Every psionic text path goes through `ChatSystem.WgSafeSpeech`. Hush also has to catch the quoted words
  inside emotes, which the EmoteSpeech module turns into speech.
- **Accessibility.** Overlays honour reduced motion and `wg.dark_flash`. The silence tell needs a visual twin (a faint
  hex ripple at the screen edge), or deaf characters and anyone playing muted never get the warning.
- **Logs.** Every power used on another player is admin-logged.

### Names to avoid

Already taken in the game: **Listener** (the Coda song's `WGSongListenerComponent`), **Lantern** (the ASF post, the
cavern Lamplighter, Coda lantern posts), **Psi** (the Remade Signals' pool), **Buoy** (contract sensor and probe buoys),
**Rattle** (the death rattle implant), **Shade** (the blood cult shade), **Stillness** (a Coda echo grid). **Abyssal**
is Moyo's word and a Coda track's; fine as the fleet's name, but I would keep it off items and powers. The ASF is the
Astraeus Solar Federation, not the fleet.

## 12. A first build that proves it

Prove the loop before building the list. If "draw in silence, spend in the storm" is not fun with four powers, it
will not be fun with twenty-four.

1. **Noise**, lifted out of the Remade Director.
2. **The module's seams and their tests** (speech, radio, guns, rounds, chat, consent, alerts), so every merge is
   checked from the first day.
3. **Holds**, the hex gauge and Be Still.
4. **Four depth-one powers**, one each from Hush, Null, Stasis and Fold: Hush, Snuff, Catch and Blink, with their tells.
5. **One Clatterbox.**

Playtest questions: does preparing feel good? Does the quiet before a psion acts read as a warning? Can a team with
guns and a Clatterbox beat a prepared psion?

Then:

6. **The Undercurrent:** the switch, Reach, Tint, Thought, Feeling and Touch, and the three consent toggles. It needs
   none of the combat tuning, so it can ship while the loop is still being balanced.
7. **The Undertow:** Look (overlay and underwater sound), Sink (our own phasing, after NullSpace), the Deep and Exile
   (our own pocket map, after the Field of Dreams).
8. **The showpieces:** Stop with Return, Dead Air, Unobserved.
9. **Null's panel**, then the remaining powers, then progression.

## 13. Questions for Kiki

All answered on 2026-12-10; the answers are in section 14.

1. **Hostile powers on players.** v4 assumes yes: bodies and senses, for seconds, with counters. Still no mind
   control. Is that the line?
2. **Disarming.** Pull can tear a gun out of someone's hands. v3 forbade it. In or out?
3. **Ship-scale powers.** Dead Ship and a Gate onto another hull are the two most dangerous things here on a ship combat
   server. In, out, or in but behind a Null switch that starts off?
4. **Summons as ghost roles.** The Angler gives dead players something to do. Yes?
5. **The fleet against the lore already there.** The ADS is already "a fleet to guard the Colossus sector without
   crews", nobody knows whose. The Lattice already *holds* reality still, stands on a hexagon, and was built by someone
   who "knew the star would fall... and then left". Is the Abyssal Fleet behind either of them, or deliberately not?
   It is a big decision either way, and v4 works with both.
6. **The Field of Dreams** is already a hex-floored place "off every chart" where people are held and sent home. Is it
   the Undertow's shallows, or something else?
7. **Names.** Undertow, Holds, Latent, Seam, Angler, Clatterbox: keep, or better ones?
8. **Where the field is strongest.** Anywhere quiet (simplest); a moving hotspot round the scout (Null's storytelling
   lever); or stronger further out, where Drift works against you (risk and reward with the Lattice).
9. **Depth.** Time as a manifested psion, story moments (surviving Exile, standing in a Well, meeting the scout), or
   granted by Null?
10. **The six.** Are Hush, Null, Stasis, Kinesis, Fold and Echo the right six, or does something from v3 (healing,
    above all) need its own discipline back? In v4 healing lives in Stasis's Hold on the dying.
11. **The Undercurrent's reach.** I've given it to every psion, latents included. Or only to manifested psions?
12. **Asking first, and free words.** "Ask me before a new psion reaches me" starts on, and psions can type their own
    thoughts as well as fill the frames, all of it logged. Keep both, or frames only?
13. **Adult only?** The gentle half (Tint, Feeling, Thread) would suit plenty of players who keep Adult content off.
    Should it also get a toggle of its own outside Adult content, with Thought, Urge and Touch staying adult-only?

## 14. Rulings, 10 December

Kiki's answers, and what each one means for the build. Decided, unless marked as a proposal.

### The answers in one table

| Question | Ruling |
|---|---|
| Hostile powers on players | **Yes.** Bodies and senses, never minds, is the line for combat powers. |
| Disarming | **Yes, at a greater cost** (Wrest, below). |
| Ship-scale powers | **In, behind a Null switch.** On, they are allowed; off, each is swapped for a safer variant. The psion must be aboard the ship they act on. |
| Summons as ghost roles | **Yes.** More interaction is better. |
| The fleet and the lore | The singularity is the **Black Halo** (below). The ADS may be a guard left behind by someone who knew. The Lattices stay as they are. |
| The Field of Dreams | Not reused. **The Deep is our own map**, with its own lighting, tiling and feel. |
| Names | All stand except **Clatterbox** (below). Players read **Focus** and **Sense** where this document says Holds and Look (final, 2026-12-24). |
| Where the field is strongest | **On Central, falling off with the Lattice's bands.** Fewer anchors, weaker field. Near the scout, stronger. |
| Depth | **All of it:** several ways in, then experience and trials (below). |
| The six disciplines | **Kept.** A seventh, Mend, joined them on 24 December (below). |
| The Undercurrent for latents | **Yes.** |
| Asking first, and free words | **Both kept.** Ask first starts on; psions may type their own thoughts. |
| A toggle outside Adult content | **Yes**, kept in the same place in the Consent tab. |

### Keystones

A third kind of power beside the core and the disciplines: a **Keystone** is earned only through events and story, never
through depth. A storyteller or Null grants one to a character, it is saved with them, and each Keystone has its own
switch on Null's panel, so a story can hold one back until its moment. This is what Academy Arxum is for: it teaches
psions to control what they have, and it is where Keystones are passed on.

The first is the **Lance**, for Moyo only. The Moyo are natural metapsions, which is why their empire gave them the
standing it did. A Moyo with the Lance focuses the field through their antennae into one line of cold light, from the
head of the sprite to where they point. It costs a full hex, shows the capstone tell, and burns whatever stands in the
line for as long as they hold still.

### Mend, and a kind power each (24 December)

Kiki asked for a discipline of medical aid that never replaces normal medical play: diagnosis, stopped bleeds, less pain and
faster natural healing first, real healing only deep down. It is for flesh; machines are Null's.

| Depth | Power | Holds | What it does |
|---|---|---|---|
| 1 | **Sounding** | 1 | The health analyzer's live report on anybody within eight tiles, or on themselves. The patient feels it. |
| 1 | **Staunch** | 1, then 1 every 20 s | One bleeding part held shut, inside and out, for as long as they keep their mind on it. |
| 2 | **Ease** | 1 | 45 points of pain gone, coming back over 90 s. |
| 2 | **Quicken** | 2 | Two minutes of a body doing what it does by itself four times as fast, at a cost in food and water. |
| 3 | **Knit** | 3 | One wound a doctor has dressed (gauze, a bruise pack, ointment), or a bone they have set, closed for good. The psion feels half of it. |
| 4 | **Harbour** | 6 | Nobody of flesh within six tiles dies for 30 s, on any side, while the psion stands still. |

Each of the other six has a kind power too: **Lull** (Hush, 1: somebody willing sleeps through surgery), **Rouse** (Null, 1: a dead
machine runs on them for 30 s), **Keep** (Stasis, 1: a limb or a body goes no further off for ten minutes), **Phantom Hand** (Kinesis, 1:
a lost arm or leg works while they hold it), **Fetch** (Fold, 2: somebody who is down is at their side), **Vigil** (Echo, 1: where one
willing person is and how they are) and **Echo of the Dead** (Echo, 2: the last words spoken where somebody died).

Three more are for every day, all at depth 2: **Throw Voice** (Hush, 1: what they say comes from a spot in sight for 20 s), **Override**
(Null, 1: a door, a switch or a console across the room, worked with their own access) and **Ward** (Stasis, 2: a pane across an opening
up to five tiles wide that holds the air for two minutes and lets people through).
The alternates listed in section 5 are let go.

### The field and noise

- **Field strength** at a place is the Lattice band it lies in (strongest in Unison, around Central, and weaker in
  each band outward), scaled by how many anchors still stand. Within reach of the fleet's scout it is stronger again.
- **It sets two things:** how fast a psion draws, and how much noise they can stand. With every anchor standing, a
  psion on Central works as section 3 describes. With none, a murmur is enough to stop them drawing and a firefight
  strips an edge every few seconds: heavily impaired, as Kiki put it.
- **The sector's mood counts as noise.** Each DEFCON step below 5 raises the floor a little everywhere, so a sector
  at war is a louder place to be a psion.
- **The Noise module** is built as section 11 describes. The Remade Director now hears gunfire and blasts through it.

### Wrest: disarming

Pull keeps its yank. Tearing a weapon away is its own power, **Wrest**, at the same depth, and it is dear:

- On one person: **3 Holds.** Their weapon comes to your hand.
- On a spot: **every Hold you carry**, at least 3. One weapon is torn away for each Hold beyond the second, from the
  people nearest the spot, and thrown at your feet. A full hex disarms four people, and then you have nothing left.

### Ship-scale powers and their variants

| Power | Switch on | Switch off |
|---|---|---|
| **Dead Ship** | The whole grid goes dark for 20 s. The psion must be aboard, hand on a machine. | **Dead Calm:** everything powered within twelve tiles dies for 20 s. Never engines, shields or gyroscopes. |
| **Gate** | Rifts to a Seam anywhere. The psion pressed that Seam by hand, so they have stood on that ship. | **Recall:** the rifts open only to a Seam on the grid you stand on. |

The switch is one of Null's variables. Flipping it swaps the powers on every psion at once.

### Null's voice, face and hand

- **Announcements.** Null speaks through our own announcement, built on the Announcements module's sender. It can be
  sent three ways: in words; in **silence code**, where every letter becomes a hexagon with some edges missing, so the
  message is shapes and negative space, and only psions are given the words beneath; or sealed, as shapes nobody is
  given the words for.
- **Presence.** A storyteller can let the whole server feel her for a moment: the sound drops away, the edges of the
  screen cool, and one line reaches everyone. Three strengths, from a doubt to a weight.
- **The eyes.** Heavy use can earn a psion a flash of Null's face, or only her eyes: cold, mechanical, quantum. It is
  a rung on the attention ladder, between the whisper and the Stilling.
- **Be silent.** A psion who keeps paying in blood gets the eyes, the words *Too loud..* **BE SILENT.** and a forced
  moment of stillness: a flashbang's worth of helplessness, several seconds stunned and voiceless.
- The ladder is now: headache, nosebleed, the whisper, the eyes, Be Silent, the Stilling.

The eyes are drawn by the module until there is art for them. The painting Kiki shared can replace them once we know
its artist and licence, which the repository needs before any image goes in.

### The Black Halo

The singularity is the **Black Halo**: a black hole that opens on the abyssal dimension, the void where the fleet
sleeps. The fleet calls it that too. The ADS, the uncrewed fleet set to guard the sector, may have been left by someone
who knew what lies beyond the Halo and meant to keep it shut. Nobody in the sector knows that. The fleet's scout keeps
clear of ADS patrols, and the Lattices are left as they are for now.

### The ESP disruptor grenade

What the first design called the Clatterbox. Kiki named it on 2026-12-24. It is a thrown charge that screams for 20 seconds. It
does no damage. Within six tiles of it:

- nobody can draw, and Holds slip away about one every two seconds;
- nobody can Sink, and anyone already sunk is thrown out and stunned for a moment;
- it is loud for everyone, the Remade included, who come to look.

It is how a squad with no psion of its own fights one. Its prototype is `WGPsionicNoiseGrenade`.

### Becoming a psion, and growing

**Ways in.** All of them:

- **The quirk.** *Still Mind*, a small trait that is easy to overlook. It makes a latent: the core powers and one Hold.
- **The organ.** The quiescent lobe, found rarely in medical salvage and set in by surgery.
- **A relic.** A rare artifact effect that can leave whoever woke it latent.
- **A storyteller,** from Null's panel.
- **Null's offer.** Null can offer it herself to someone who fits: no powered augments, and a round spent in company.
  They are asked, and can turn away.

**Growing.** Depth is earned in two steps, each time:

1. **Experience**, from roleplay (time spent talking and emoting with other people nearby), from careful use (powers
   spent without overdraw), and from stillness (time drawing). It is saved with the character.
2. **A trial.** When a psion has enough, they start to feel a pull towards a shrine somewhere in the sector. Each
   shrine holds one trial: a relic to be set right, or a phantom who asks riddles and questions. Passing it raises
   them a power level.

Power levels run: latent; primary depth 1, where the discipline is chosen; primary 2; secondary 1, where the second is
chosen; primary 3; secondary 2; primary 4 and the full hex. The code calls a power level a rank. It isn't one: the ranks are the
ASF's Spark, Luminary and Radiant, with Astral above them. They are certificates of what somebody can be trusted with, whatever
their power level is (Kiki, 2026-12-24).

**The shrines, as built.** Each sector with a Lattice gets three shrines a round (`wg.psionics.shrine.count`), afloat
on the Undertow between 900 and 2,600 m from the centre (Kiki, 2026-12-24). Only a psion looking into it finds one there:
a ship goes straight through, while the water round it bears up whoever sees it.

The way there is a psion's alone (Kiki, 2026-12-25). With Sense on, small lanterns drift off from them towards the nearest
one, as they would down a river, and keep ahead of a psion who follows. They are closer together the nearer it is, and
bright while a trial or a discipline still to choose waits there. Then they show while the psion is Still too. Any radar
they look at has a light on it that nobody else sees, held at the rim on the true bearing until the shrine is in range.
With their eyes shut a lantern waits while they point at it, and says how far and which way. One with something waiting who
comes close without looking hears water.

Now and then, while a psion is at a shrine with Sense on, the fleet's scout goes by underneath it, to one side and only
partly in view (`wg.psionics.shrine.scout_chance`, once a visit). It is the sector's own scout, moved there while nobody
can see it go, so nothing comes where there is none, where a storyteller holds it, or where the ADS is near.

- **The relic** is a honeycomb. Touching a cell turns it and every cell beside it, and the trial is to make the whole
  of it silent: seven cells below level 3, nineteen from there.
- **The phantom** asks three questions (`wg.psionics.shrine.questions`) from a pool of riddles and of things a psion
  learns by playing. One wrong answer and it will not speak to them again for five minutes.

Passing raises the level at once. Levels 1 and 3 leave a discipline to choose, which any shrine will hear, then or
later; a discipline nobody has chosen has no depth. Since 2026-12-23 a discipline can be let go again, for a level at a
shrine or for the progress alone with a Handler (`LAB.md`, The awakening).

### The Undercurrent's toggles

The gentle half no longer needs Adult content, and the whole set sits together in the Consent tab, straight after the
Adult content block:

| Toggle | Unlocks | Needs |
|---|---|---|
| **Psions may reach me** (`WGPsionicUndercurrent`) | Reach, Tint, Feeling, Thread | Nothing |
| **Ask me before a new psion reaches me** (`WGPsionicAskFirst`, starts on) | The card on the first Reach of a round | The toggle above |
| **Including thoughts, urges and touch** (`WGPsionicSuggestions`) | Thought, Urge, Touch | The first toggle and Adult content, for both people |

A separate toggle, **Psionic horror** (`WGPsionicHorror`, starts on), lets a player opt out of Dread and Exile, as
section 8 proposed.

## 15. As built

What the build did where the sections above left room, and what it does not do yet. Where this section and an
earlier one differ, the code follows this one. The module README lists every file.

### The parts

| Part | Folder under each `_WG/Psionics` | Checked by |
|---|---|---|
| Noise ledger | `_WG/Noise` (its own module) | `WGNoiseTest` |
| Psions, Holds, the gate, the field | the module root | `WGPsionicsCoreTest`, `WGPsionicHoldsTest` |
| Null: attention, her answers, her voice, the panel | `Null/` | `WGPsionicsCoreTest`, `WGSilenceCodeTest` |
| The wheel | `Wheel/` | `WGPsionicWheelTest`, `WGPsionicWheelLayoutTest` |
| Hush, Null (machines), Stasis, Kinesis, Fold, Echo | `Hush/`, `Machines/`, `Stasis/`, `Kinesis/`, `Fold/`, `Echo/` | one fixture each |
| Look, Sink, the Deep | `Undertow/` | `WGPsionicUndertowTest` |
| The Undercurrent | `Undercurrent/` | `WGUndercurrentTest` |
| Growing, shrines and trials | `Progression/` | `WGPsionicShrineTest`, `WGPsionicRelicPuzzleTest` |
| The ways in | `Ways/` | `WGPsionicWaysTest` |
| Keystones: the Lance | `Keystones/` | `WGPsionicLanceTest` |
| The fleet's scout | `Scout/` | `WGPsionicScoutTest` |
| Counters | `Counters/` | `WGPsionicCountersTest` |
| Being carried | `Carried/` | `WGPsionicCarriedTest` |
| A psion kept with their character | `Persistence/` | `WGPsionicPersistenceTest`, `WGPsionicPathwaysTest` |
| What pushing too hard leaves behind | `Strain/` | `WGPsionicStrainTest` |
| The lab | `Lab/` | `WGEsperLabTest`, `WGEsperLabControlTest`, `WGLivingFloorTest` and others |
| The Lantern anchor | `Lantern/` | `WGLanternAnchorTest` |

### Where the build chose

- **Ship-scale stand-ins.** A power that is another power's safe variant is never earned by depth. It is given only
  in that power's place while the switch is off, at the same depth and order, so it takes the same cell on the wheel.
  A mode of a power (Return, Slam, Throw, Swap, a Seam) is given only while its own power is, so a stand-in brings its
  own modes.
- **Experience.** A power level needs 100 for each level it is (`wg.psionics.rank_experience`), and experience stops at what
  the next one needs until the trial is passed. In one round stillness gives at most 20, careful use 30 and company
  50, so a level is several rounds of ordinary play and cannot be ground out in one.
- **A shrine's sea belongs to whoever looks at it.** It is calmer with every power level, and as many of its six lanterns
  burn, so two Espers standing at the same one don't see the same water.
- **What is kept.** Power level, both disciplines, experience, colour, Keystones and whether the Undercurrent is barred are
  saved for each character (table `wolfgate_psion`, migration `WolfgatePsions`) every thirty seconds while they
  change, when the psion's body goes and at round end. Holds, debt and Null's attention are not kept. Removing a psion
  removes the record. `wg.psionics.persistence` turns it off. Since 2026-12-24 it also keeps what an awakening leaned
  towards, which powers are still being trained and whether an admin has made them Astral.
- **A new power burns until it is trained** (Kiki, 2026-12-22). Each paid use of a power gained by a trial or a choice puts
  one grade of strain on them, never past the second, so it can't black anybody out. One use every two minutes counts, and
  three train it. Borrowed uses teach nothing. Espers an admin makes and characters from before this are trained.
- **Coherency belongs to two characters** (Kiki, 2026-12-22) and is kept between them (table `wolfgate_psion_bond`). It
  grows from care seen through (a scan, a trial, a talk through their paths, a hurt healing in the bed with a Handler at the
  monitor, a floor study) and at half that from a power used for the other. Standing near each other earns nothing. A pair
  gains at most 12 of 100 in a round. At the top both recover, scan and hold the dying a fifth better together, never more.
  Only the two of them are told, in words.
- **No power answers somebody who is carried** (Kiki, 2026-12-28): in a bag, on a shoulder, in somebody's arms or inside a body, for
  every species. Otherwise a dozen players could be stacked on one body and each use their own. What they hold up stops as they are
  picked up, and what stands without them stays. A bag inside a locker is still a bag. A locker, a mech or a wheelchair isn't one.
- **Null's eyes are drawn by a shader**, two hexagonal irises in fleet blue, so nothing depends on the painting until
  its artist and licence are known.
- **The gift lives in the brain** (Kiki, 2026-12-24). Somebody revived is as they were, and a brain moved to another body takes
  its training along. Whoever wakes with a brain that never learnt, a clone or somebody whose brain was lost, still knows every
  power and has to burn each one in again: three uses, as when it was new.
- **What pushing too hard leaves behind** (Kiki, 2026-12-24): colour bleed on their own screen and at their temples, shaking hands
  after noise, ringing ears after a capstone, a Barrier held one hit too long, one last chance in a burnout and a life for a life.
  The numbers and the switches are in the module README. None of it changes how anybody aims.
- **Astral** is an admin's gift: the pin, spawned by a storyteller, becomes theirs when an Esper at power level 6 puts it on.
- **The scout** is one sprite about twelve tiles by thirty-two with no body: nothing collides with it and no scanner
  sees it. It wanders between 800 and 6,000 from the Lattice's centre and never picks a point within 1,200 of an ADS
  patrol, stepping away if one closes on it. A storyteller can hold it anywhere, which overrides both. It arrives by
  itself five minutes into a round on a map with a Lattice (`wg.psionics.scout.*`).
- **Null's panel** has three tabs: psions, her voice (announcements in words or silence code, her presence, the
  scout) and switches and numbers (the ship-scale switch, each Keystone's gate, every tuning number).
- **Fold.** Entangle's mark is free and silent, holds ten minutes and is spent by Swap, which is its mode. Exile
  winds up for a second and a half of stillness in sight of the target, who shimmers while it runs; a broken wind-up
  keeps the Holds it cost. The design's "under alarm" became the white-noise generator's rule: no Gate opens while
  either end stands on a hull kept loud. Any psion who finds a Seam can close it. Tunnel is not built.
- **Echo.** Read's lights are worked out on the server twice a second and sent only to the psion who is looking;
  afraid means damage rising in the last four seconds, stunned or knocked down. Unobserved counts only creatures with
  a player as observers, within fourteen tiles and with a clear line to the psion or to the spot, and wants a walk of
  open floor with no door in it. Dread drops what is held once, at the start, triples gun spread and takes the
  victim's own volume down to a quarter under a heartbeat. The Angler takes no orders: a ghost may take it if one
  answers within ten seconds, otherwise it follows its psion and turns on whoever hurts them. Kiki kept that on 2026-12-24, and
  chose its body: the fish, drawn by `Tools/_WG/Psionics/gen_angler.py`.
- **The Lance** is held through focus for up to six seconds and burns four times a second along a line a fifth of a
  tile wide, the Moyo excepted, to the first wall, window or closed door. Using it again lets it go. It is granted
  and taken back with `wg_psion keystone` or from Null's panel, which also holds the switch that closes it to everyone.
- **The ways in.** Still Mind is a free quirk. The quiescent lobe is on the rare list of the dungeon medical clutter
  table, about one roll in five hundred, and goes into a head by surgery: carve a cavity, set the lobe, seal. It
  wakes one body and is spent. The relic is an
  artifact effect that plays the capstone silence and leaves each minded person within four tiles latent on a 15%
  chance. None takes a synthetic or a body with powered implants. Whichever way someone wakes, a storyteller's
  included, they are told once, in one line. A storyteller can't wake a synthetic either (Kiki, 2026-12-29: "nothing
  synthetic gets through", but IPCs and Synths may when they are set to biological): the body decides and not the species.
- **The Deep** is one map made the first time it is needed. Each person held there has an island of their own,
  thirteen tiles across and five hundred tiles from the next, under a dim cold light. The air belongs to the map and
  not to the islands: it is the same everywhere, nothing can vent it, and whoever arrives breathes it from the first
  moment. An island has no roof, since a roof keeps a map's light off the floor below it, and holds no air of its
  own, since a new grid's air starts empty. The banner on arrival names the place.
- **`wg_psion deep`** sends anyone to the Deep for a while, psion or not, for storytellers.

### Known limits

- **Stop and predicted shots.** A hit that the shooter's own client reports on someone inside a dome, before the dome
  has caught that round, still lands. The shooter may also see an impact that did no damage.
- **A Gate checks engines once.** The far ship's engines and both hulls' noise are checked when the rifts open. A
  ship that lights its engines afterwards does not close them.
- **Not every power has been seen on screen.** Checked in a real client, by one player: the gauge, the wheel and its
  three pages, Look, Sink, the Deep, Null's eyes, BE SILENT, the Stilling, her panel, an announcement in silence
  code, her presence and her offer; Read, the Angler, Entangle and Swap, Exile, Gate and its Seam, the Lance, Barrier,
  Hold, Stop, Stillwater, Dead Air and Crush; Snuff, Jam and Blackout; and a trial from its prompt to the rank, at a
  watcher and at a relic, with the choice of a second discipline. Not yet looked at by a person: Unobserved, Dread,
  Grip, Pull, Wrest, Lift with Slam and Throw, Severance, Catch, Return, Dead Ship and Dead Calm, a jammed gun being
  fired, and everything in the Undercurrent that needs a second player. Those compile and pass their server tests.

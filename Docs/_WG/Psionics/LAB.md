# The ASF Esper lab

A room kit and a set of instruments for the ASF's Esper lab: a place to carry an Esper safely, measure them, train
them and run small "quantum" experiments with them. The instruments work across species and do not grant powers. Built on GPT Astra's R6 art and Perception branch.

## Design rules

- **Quiet, not loud.** No HUD meters or numbers on screen. Instruments answer in words on examine and in popups
  shown only to the person using them.
- **Instruments read the same thresholds an Esper feels.** The survey fork and the cradles use
  `WGNoiseSystem.LoudnessAt` and the same Silent/Quiet/Murmur bands the draw uses, so a room that reads
  "quiet" on the fork is a room an Esper draws well in.
- **Power buys isolation, not powers.** A powered lab is quieter and more useful; an unpowered one still protects
  but does not help.
- **Quantum flavour comes from behaviour:** superposition that settles on observation, decoherence from noise,
  paired pads that always disagree, interference patterns in the art.

## Pieces

| Piece | ID | Power | Behaviour |
|---|---|---|---|
| Isolation chamber | `WGMeditationChamber` | 400 W | A bed for one with straps and a separate canopy, which is moved by hand. Canopy down: halves the patient's felt Drift, powered or not, carried or docked. Anchored and powered: also shuts out ambient noise and feeds them air. Nothing is cast into or out of a closed chamber, and nobody outside can touch the patient. Neutral blue interference pulse while isolating. |
| Patient monitor | `WGEsperPatientMonitor` | 100 W | Watches one chamber within 6 tiles: Wolfmed's vital signs for whoever is strapped in, and a vague reading across the seven disciplines once they have lain sealed in a powered bed for 6 s. Anyone may read it; "Talk them through it" takes ASF access (Kiki, 2026-12-24). |
| Neural scanning chair | `WGEsperMindScanner` | 300 W | An Esper who sits and holds Be Still for 60 s gets a research disk (`WGEsperScanRecord`) worth 1,500 + 250 per Hold of capacity: 1,750 latent to 3,000 at depth 4. An Esper by themselves rests 5 min between scans. Somebody with ASF access can start another 30 s after one ends (alternative verb on the chair). Any scan inside those 5 min starts them again and burns by a grade, and the chair refuses at the third (Kiki, 2026-12-24). Breaking Still, standing up or losing power restarts the session. The halo sweeps for anyone seated, so it reveals nothing. |
| Noise survey fork | `WGEsperSurveyFork` | none | Anyone strikes it in hand: silent, quiet, murmuring or loud. Meter keeps the last reading. Belt slot. |
| Kinetic balance | `WGEsperKineticBalance` | none | Spins in the gripper's colour while someone holds it with Grip. |
| Superposition cradles | `WGEsperSuperpositionCradle` | 200 W each | Two anchored cradles on one grid within 12 tiles pair up. Seal one small item (Normal size or less, no mobs) in either, with both closed, powered and in a quiet room: both bells fill with light. Opening either settles the item there or in the twin at even odds. An Esper's Resonance (1 Hold, in sight within 6 tiles) on a cradle settles it there. Murmur or louder at either cradle, power loss or distance collapses it back where it was put. Examine shows a tally of where it was found. |
| Calibration coil | `WGFieldCalibrationCoil` | 250 W | Known magnetic source for Look while powered and anchored. |
| Reservoir bench, heat cell | `WGEsperThermalBench`, `WGEsperHeatSink` | none | Astra's Exchange targets. A gauge in five steps shows the stored heat. |
| Relay pads | `WGEsperRelayPad` | none | Astra's Pair targets. While paired, the two show opposite spins. |
| Handler mantle, temple band | `WGEsperMantle`, `WGEsperTempleBand` | none | Lab wear for Handlers, recolourable. |
| Room kit | `WGEsperLab*` | none | Ceramic, service grate, sensor and threshold floors; padded and observation walls; recessed window; Astra's terminal, puck and strip light. |
| Living floor | `WGEsperLabSensitive`, `WGEsperLabCellBurnt`, `WGEsperLabCellMended` | none | See below. |

The chamber's Drift shelter is Astra's 50 %. Drift's own code gives 20 % asleep and 50 % asleep on a sheltered ship,
so the chamber matches a good night's sleep on a stabilised ship and does not stack into immunity.

### Lab control (2026-12-22)

The console finds every lab door, lamp, coil, plate and generator on its own grid within 14 tiles, so nothing is linked by
hand. Anyone at it can read, test and dim the lights; interference, doors and containment need ASF access. Console 400 W,
service panel 300 W. Trials give no research points: they are for finding out what someone can do, and an ordinary person
can sit every one of them except the cast, which makes them the control.

| Piece | ID | Notes |
| --- | --- | --- |
| Lab control console | `WGEsperLabControl` | Two tiles wide |
| Service panel | `WGEsperInterference` | The interference generator, named so that it gives nothing away. 13 tiles |
| Detector plate | `WGEsperTestPlate` | Logs powers used on or over it; needs no power |
| Blast door | `WGEsperLabBlastDoor`, `WGEsperLabBlastDoorClosed` | |
| Lab lamp | `WGEsperLabLamp` | Normal, Low, Emergency, Off |
| Perhaps | `WGEsperLabCat` | A cat |
| Tempest, King Tide | `WGPsionicTempest`, `WGPsionicKingTide` | Power level 6, six Holds; granted, and enabled in the panel |

### The living floor (2026-12-23)

Only the tiles with the hexagon grooves light under an Esper (Kiki, 2026-12-24). They light within two tiles, brightest
underfoot, gone within three, throwing real light. Always in their own colour, fading over 3.5 s. Which tiles are alive is one
short entry each in `Prototypes/_WG/Psionics/Lab/floor.yml` (`wgLivingTile`), so a new hexagon tile needs no code. From Kiki's plan
for the hex tiles and Astra's "The sensitive floor" (field notes).

- **What it says.** That somebody is an Esper, where they are, and roughly how loud it is. Not their power level, Holds, debt or
  discipline: the pool is the same for everyone. A latent gives nothing, so nobody is found out by crossing a room.
- **Who lights it.** Everybody who has awakened, always (Kiki, 2026-12-24). Burnout, a Stilling, Suppress and Silence leave
  only the cell underfoot. Noise wears the pool away from its edge; Dampen shrinks it.
- **What stops it.** A closed isolation chamber, being Sunk, death, and the switch on Lab Control.
- **Two Espers.** Their pools cross in moving bands. A power sends a ring across the floor. An Esper Being Still has a wider
  pool that breathes. Reduced motion keeps the light and drops the bands, rings and breathing.
- **Burnt cells.** Whoever blacks out from Overdraw burns out the cell under them, broken like the glass in the flash
  they saw. It stays dead until somebody puts a bar of gold into it (5 s); the seam then shines with the floor.
- **After hours.** With nobody on the floor and somebody near enough to see, there is a 4 % chance each minute that it lights
  by itself: a trail crosses to a burnt cell, stays beside it for 7 s and goes. About one time in three the floor then
  writes STILL in Silence code. The console's switch makes no difference to it, and the console counts it.
- **Perhaps** lights nothing until there are two of her. Then both do.
- **Marks for mappers** (decals, in the ASF module's `Lab/architecture.yml` but for the gold):
  `WGEsperLabTape`, `Scuffs`, `Paws`, `Tally`, `MugRing`, `GoldSeam`, and `CutN`, `CutS`,
  `CutE`, `CutW` for ceramic cut to fit over an older deck: put them on the older tile, on the side the ceramic is on. In a
  corner use one of `CutNE`, `CutNW`, `CutSE`, `CutSW`, not two of the others. Use the tile `WGEsperLabOldDeck` under them: it
  is dirty steel with its seams where the lab's are, and stock steel sits a pixel off.

The tiles are lit from above like the walls: one bright pixel on a plate's near edge, none on its sides, and a groove's near
lip catching the light. `Tools/_WG/Psionics/Lab/floors.py` draws them; the sensor grooves must stay under the masks in
`Lab/Floor/response.rsi`.

### What a machine feels like (2026-12-24)

Kiki: every machine should have a value an Esper can read, so the field reaches beyond the lab. Sense gives each powered thing
in the game a strength from 1 to 6, from the power it is really using or making at that moment. Nothing is set by hand: a
machine added next year is read the same way.

| Step | Power | For example |
| --- | --- | --- |
| 1, faint | under 100 W, or live with no meter | A lamp, a door, a turret's controls |
| 2, light | 100 W | A console, the chamber |
| 3, steady | 1 kW | Most workshop machines |
| 4, strong | 10 kW | A shield, a ship's gun |
| 5, heavy | 100 kW | Storage and generators under load |
| 6, immense | 1 MW | The heart of a large ship |

- Six bright edges round the thing in Sense, on the compass and with their eyes shut. Resonance says roughly how many watts.
- Cut the power and it goes at once. A battery with charge and no load still reads faintly.
- Six tiles, in sight, sixteen things at most: critical damage first, then coils, then the strongest, then the nearest.
- Something with energy that isn't electrical takes `WGFieldSource` and its watts. A system can set it as it runs, as the
  Lantern anchor does.
- It changes what they feel, not their Focus: engines are still loud, and noise is still what stops a draw.

### Growing with somebody (2026-12-24)

Kiki's rulings of 22 December, built with first-guess numbers that all turn from the Esper panel (`wg.psionics.practice.*`,
`wg.psionics.coherency.*`).

- **Practice.** A power they have just learned burns until it is trained. The wheel and the closed-eye view say how many uses
  are left.
- **Coherency.** Belongs to an Esper and one other person, kept with both characters. A Handler's care is worth twice shared work.
- **Astral.** An admin appoints it with the box in the Esper panel or `wg_psion astral <player> [on|off]`. The Esper sees a pin on
  their HUD and the word beside their power level. It gives no power. The pin itself (`WGEsperAstralPin`, from the spawn menu)
  does the same when an Esper at power level 6 puts it on: it is theirs from then on, in every round, and nobody else can wear it.
- **A new brain.** The gift lives in the brain. Somebody revived is as they were. A clone still knows every power and burns each
  one in again, three uses as when it was new.

## Hooks

- `WGFieldSignatureSystem.Strength(uid)` is what a machine feels like, and `SetSource(uid, watts)` gives something its own.
- `WGCoherencySystem.Care(carer, esper)` and `Work(one, other)` are how a pair grows: call one when something is finished.
  `Factor(one, other)` is what their work together is multiplied by.
- `WGLivingFloorSystem.Write(grid, near, text, colour)` writes on the floor, `Visit(grid, near)` lights the trail, and
  `Burn(uid)` burns the cell under somebody. `WGPsionicBlackoutEvent` is broadcast when Overdraw blacks an Esper out.

- `WGMeditationChamberSystem.SealedIn(uid)`: the chamber somebody is sealed in, or null. The strap says who is in the bed
  and `Closed` says whether the canopy is down; ask this instead of keeping another record. `Occupant(chamber)` is
  whoever is strapped in, canopy up or down, and `SetCanopy` is the only thing that moves it.
- `WGFieldPerceptionSystem.Isolated(uid)`: inside a closed chamber that is silencing. `Listen()` uses it for ambient
  noise. `WGMeditationChamberComponent.SilenceNeedsPower` (default true) turns the power rule off for a mapped,
  always-on chamber.
- `WGMeditationChamberSystem` cancels `WGPsionicCastAttemptEvent` for anyone inside a closed chamber, and for anyone
  outside aiming at them.
- Resonance tries `WGSuperpositionCradleSystem.Observe` before `Diagnose`.
- Scan records are ordinary `ResearchDisk`s, so the existing research console takes them.

## In-game test plan

Use Astra's playtest kit (`Tools/_WG/Psionics/Playtest`) or any dev server with an admin. Run `exec esper.cfg`
first, then `exec lab.cfg` (scanner, two cradles, fork, balance, wrench), `exec quiet.cfg`, `exec coil.cfg`,
`exec bench.cfg` and `exec pads.cfg`. Work in a lit, powered room; check the APC is on.

1. **Look.** Every piece shows its own sprite, not a placeholder. The chamber is two tiles tall and its canopy
   slides down and up. Lab floors are in the tile spawner (`WGEsperLab...`).
2. **Fork.** Strike it in hand in a quiet corridor, then next to a running machine or someone talking. The reading
   changes and the meter on the sprite follows. Another player sees only the sprite, not your popup.
3. **Chamber, unpowered.** Unanchored, lie down in it (drag yourself on or click it), then press E on it to bring the
   canopy down. Examine says the dock light is dark. Try any power: it fails with the chamber line. Felt Drift (admin
   panel) halves; ambient noise does not change.
4. **Chamber, powered.** Wrench it down, lie down and close the canopy. Examine from outside shows the lit dock; the
   canopy shows the blue ripple. Your draw now behaves as in silence. Cut the APC: the ripple stops and noise returns.
   Walk in any direction from inside: the canopy lifts, with or without power.
5. **Scanner.** As the Esper, buckle in and use Be Still. After about a minute a disk drops. Feed it to a research
   console and check the points (1,750 to 3,000 by Hold capacity). Sit again: the chair says to rest, five minutes. Now have the
   Handler use the chair's other verb: too soon for thirty seconds, then a second scan starts, and it burns. A third burns more,
   and past the third grade the chair won't. Stand up or break Still mid-session: it starts again. A non-Esper in the chair sees
   the halo sweep but gets nothing.
6. **Balance.** Grip it: it spins in your colour. Release it: it stops and goes back to pale blue.
7. **Cradles.** Unwrench one, move it a few tiles, wrench it back. Examine both: "paired". Put a small item in one
   and close both. Both bells fill. Open either: the item is in one of them. Repeat about ten times; the tally
   should be roughly even. Then seal it again and cast Resonance on the cradle you want: it lands there and costs
   one Hold. Seal it again and make noise nearby, cut power, or drag one cradle out of range: the light collapses
   and the item stays where you put it. Try a mob or a large item: it does not superpose.
8. **Coil.** Anchored with power, Look > Magnetic shows the rings. Cut power: they go.
9. **Bench, pads.** Astra's three-minute demo still works; the bench gauge drops with each Exchange; paired pads
   show opposite spins.
10. **Two clients.** A bystander never sees the Esper's popups from the chair, fork or cradles.

### Wetsuits, cloaks and Manifest (2026-12-21)

11. **Wetsuits.** The ASF drobe sells Sounding, Current and Esper Mantle suits. Wear each; use the zip verb both
    ways, on a male and a female character: the open and female worn states match. Another player gets no zip verb
    on a suit you are wearing. Research Esper research suits on Lantern Post: Riptide and Nacre print at the ASF
    fabricator. The Astral suit has steps of its own, 175 and 176.
12. **Cloaks.** The drobe and the ASF neck loadouts have the five cloaks. Raise and lower each hood from the cloak.
    The outer loadouts offer the handler mantle and the contractor lab coats.
13. **Manifest.** As a Kinesis Esper (depth 1+), with an empty hand, cast Manifest: a knife forms in your colour.
    Reshape it through its verbs. Drop it, throw it or have it taken: it is gone, nothing on the floor. Depth 2 adds
    the buckler, depth 3 both sabres. Check the in-hand sprites in all four directions. Steps 32 to 34 cover the rest.

### Lantern anchor (2026-12-21, its place 2026-12-24)

It stands only where a mapper has set down `WGAsfLanternAnchorSite`, and nobody sees that place until the research is done. The
site is for the middle of the new Lantern Post. The garden pool on today's ship leaves no room for the western seals, so there
is none there. To try it, spawn the site (Entity Spawn Panel, "Lantern anchor site") on open floor in the ship's middle.
To test alone, View Variables on the finished anchor and set its `WGLanternAnchor` `wake` to 1 (and `fuel` if you skip the
crystals).

14. **The research.** Before the site is there, the ASF research console has no Lantern Post branch. With it, the branch shows the
    anchor. Nothing shows on the floor and nothing can be built. Unlock it (or turn off `needsResearch` on the site's
    `WGLanternSite`): within a second a footing draws itself in light, with six faint marks round it.
15. **Stages.** Click the footing with steel, plasteel, gold and exotic matter, weld: the foundation. Add steel and
    plasteel, weld: frame. Cable and six exotic shards, screw: resonator. Plasteel and gold, multitool: the anchor,
    and the seals turn to rings. Each stage is its own sprite; the footing stays put, and it can't be unbolted or dragged. Step
    back down once with each tool: the materials come back, and at the end the bare footing is there again.
16. **Seals.** The six seals match Kiki's garden picture: east and west level with the footing, the corners two and a
    half tiles above and below. They are offsets on `WGLanternAnchor`, `sealOffsets`, if any need moving.
17. **Holding.** Feed it exotic matter (examine shows minutes). An Esper Be Still on a seal: the seal lights in their
    colour with a star and the anchor shows a channel in that colour; listening. At three: it wakes, popup, light on.
    Four and five: the ring spins with the glints in step. Six: still, brightest. Examine shows seals held and the
    ward.
18. **Relief.** One Esper steps off: the seal stays lit about five seconds, then goes out. Another steps on inside
    that window: no drop.
19. **Faults.** With three or more held, cut the research server's power: the crystal fractures (orange light, seal
    warnings), examine names the research fault, the ward drops. Restore it. Let the fuel run out (or VV it to 1):
    supply fault. Hit it with a weapon past 150 damage: engineering fault; weld it to repair.
20. **The fall.** Run `wglattice unstring` on its map: a held anchor keeps holding, its crystal burning faster, while
    the station anchors fade.

### Lab control, Keystones and the flash (2026-12-22)

One command builds all of this on a map of its own: `wg_esper_lab <player> [more players]`. The first player becomes a
rank 6 Kinesis and Echo Esper with both Celestial Keystones and lands on the test side; anyone else named lands on the
Handler's side. Refill with `wg_psion holds <player> 6`.

21. **The console.** The big desk by the glass. Its screen wakes into a turning orbital when someone opens it. Room shows
    the plan, noise, interference, lights, doors and the coil. Shut the blast door, dim the lights, cut the coil.
22. **Interference.** Dampen: every power costs one more Hold. Suppress: only depth 1 powers, no Keystones, no
    borrowing. Silence: nothing but Be Still. Only the Esper hears the whine and sees the rings round the two service
    panels. A non-Esper next to them notices nothing. Glass lets it through, walls and the shut blast door don't.
23. **Containment.** Press it twice. Doors shut, emergency lights, Silence. Lifting it puts everything back as it was.
24. **Stillness.** Pick a subject on Trials, press Start, stand on any plate and don't move for 20, 40 or 60 seconds.
25. **Blind Plate.** One plate is live and the console doesn't say which. Five rounds. An Esper near it gets a feeling;
    from level 2 only while Still. Let a non-Esper try too: the result says how likely plain guessing would do as well.
26. **Controlled Cast.** Put any power that costs a Hold on or over the marked plate, three times, against the clock.
    Borrowing for it doesn't count.
27. **Report and log.** Stand on a plate with yourself as the subject: rank, growth and trial results. Print it.
28. **Tempest.** Six Holds, on open floor up to 10 tiles away. A square marks five tiles by five. Six hits of 18 shock land half a second
    apart, ending at three seconds. Only the sixth knocks down. Check entry, escape, cover and extinguishing fires.
    It is on the wheel wherever the pointer is when you open it, over a person, an item, a wall or open floor.
29. **King Tide.** Six Holds, aimed. The wave crosses seven tiles and widens to five. Loose bodies and items are thrown
    once; hitting something solid hurts. Buckles and anchors hold. Magboots stay put and whoever's in them goes over. Walls stop it.
30. **The flash.** Reach severe strain for the first time. The view breaks for under half a second. Watch it slowly
    with `wg_psion_flash 10`. With Reduced Motion on it is one still picture.
31. **Perhaps.** The lab's cat. Leave her alone and quiet for 15 seconds and she is in two places, half dark and half
    pale. Pet either. Use Resonance on either. Try to hurt her.

### Fixes from Kiki's first playtest (2026-12-22)

32. **Two hands.** Cast Manifest twice: one projection in each hand. Reshape one: the other stays as it is. With one hand
    full, the cast fills the empty one. Wait well past a minute, get hurt, swap hands: both stay. Drop one: only it goes.
33. **Blades.** With a knife or a sabre, in combat mode, hold right click: the heavy attack charges like any other
    blade's. Cycle the attack mode: Slash and Stab for the knife, Sunder too for the sabres.
34. **Buckler.** In combat mode, hold Space (the guard) facing an attacker. The buckler takes the blow, you don't, and
    it stays in your hand. Lowered, or from behind, it blocks nothing. It breaks after 80 damage.
35. **Rescue.** Grip someone who is lying down, stunned to the floor, unconscious or dead and carry
    them. Let go: they are set down, not thrown. If they stand up they slip out. A standing person is still refused, and
    somebody strapped to a bed has to be unbuckled first. Any power level can do it.
36. **Thrown weight.** Grip a tool, swing it and let go at someone, then do it with a crate. Both hit; the crate hurts
    much more. A raised shield takes the hit.
37. **Overdraw.** With five Focus, arm Overdraw and cast Tempest. Check one red arc and an unharmed brain.
    The chance on later borrows scales with existing strain to 25% at grade three. Injury costs 2 per borrowed Focus.
    Be Still somewhere quiet for a minute per grade. Black out twice in ten minutes to test six minutes of burnout.
    Close a powered chamber around the subject and check that recovery doubles. Cut power and check it returns to normal.
38. **Suppression readouts.** Turn the interference on and stand in it. The fork names the setting and its needle is
    pinned; examining it says so too. The Esper's window has a red banner on every tab, and the wheel marks what can't
    be used and what costs more.
39. **Room plan.** Point at any mark: a box says what it is, what it is doing and what it is for. Point at an entry in
    the legend: every mark of that kind is ringed and the rest fade. Plate numbers match the log.
40. **Powers tab and wheel.** Every button in a row fits. The wheel is on N now, because the melee update uses U to change
    the attack mode. Hover Crush without the Focus for it: the box stays still.
41. **Esper panel in the admin menu.** Wolfgate tab, "Esper Panel".
42. **Gloves and boots.** One pair of each for all six suits. The ASF drobe has the four rank sets and asks for a colour
    before it sells a piece: give a whole set the same one. Riptide and Nacre are printed with their suits (step 178).
    Check all four directions.

### Eyes shut (the Esper's own mind)

43. **Shutting them.** Press Close Your Eyes on the hotbar. The lids close, the ordinary interface fades and the chat stays. The
    temperature on the right, the thing in your hand, the crosshairs and the name of a place you've just reached go too,
    here and in the awakening. Pulses go out from you and the room comes back as outlines. Point at a coil, a terminal, a
    person: a line says how it feels, and a dim line under it says the same thing plainly. Things out of sight stay out of
    it.
44. **Listening for one thing.** Under the words, pick iron, warmth, cracks and so on. The rest falls back.
45. **Sinking.** Scroll down once: your powers open out in shells, in the same directions as on the wheel. Point at one
    for its price and what it does; click it. A power with a target opens your eyes with it already in hand.
46. **Underneath.** Scroll down again. Your ranks are lights below you, your disciplines are currents beside you and
    a ready trial pulls from its side of the screen.
47. **Coming back.** Each of these opens your eyes: Escape, the same button again, and scrolling up or right-clicking in the room.
    Walking from further down brings you up to the room, and you can walk in it. Being hurt or stunned throws them open
    with a red flash.
48. **Reflexes and habits.** Point at a power and press Reflex 1. Give the reflex a key in Controls and try it with
    your eyes open. Click yourself for your colour and the habits. The last of them opens the Esper window over it all.
49. **State.** Watch it change with interference on, with Overdraw armed, in loud noise, with strain, burnt out, and
    with an empty hex. Look at it with Reduced motion on: nothing travels, and it all still reads.
50. **A second Esper.** With both windows open, each is a light without a face to the other. Sink one: it goes faint.

### The bed and its monitor

51. **Straps and canopy.** Strap somebody in and close the canopy: you see them through the glass. Try to undo the
    straps: the canopy lifts first and they stay strapped in; a second click undoes the straps. Start a bandage on
    them and try to close the canopy: it refuses until you have finished.
    Push the monitor right into the open bed: the straps hold.
52. **From outside.** With the canopy down, hit the patient, shoot at them, inject them and pull them. None of it gets
    through. Stand a Tempest over the chamber: the patient is untouched. Break the shell (150 damage): they are let go.
    Let the patient's player disconnect under the canopy: anyone can lift it, and when they come back it opens for them.
53. **Bad air.** Close the canopy with the power on and vent the room: the patient breathes. Do it with the power off:
    they last on what was in there when it closed.
54. **Monitor.** Click it. It names its bed by distance and direction. Strap in a hurt patient and compare its lines with
    a health analyzer. A chassis shows machine lines. Nothing it can't read is shown as nought.
55. **The seven corners.** Seal somebody in a powered bed and wait. Rings go out, then a shape grows from the middle. Try
    an ordinary person, an Esper awake, the same Esper Being Still, and a burnt-out one. Do it twice: the shape is a
    little different each time. Does it hint without telling? The numbers are in `WGPatientReading`.
56. **Letting go of it.** Lift the canopy, cut the bed's power, swap patients fast, wheel the bed away. Each clears the
    shape at once, and a lost bed stays lost until you press Next Bed. With two beds, each monitor keeps to its own.
57. **Tempest on people and chassis.** Stand under it with something in hand. The first strikes burn but nobody drops
    anything or locks up; the last one knocks down.

### The living floor

58. **Walking on it.** Cross the sensor floor. The hexes wake under you in your colour, the ones near you join up, and a trail
    fades behind you. Turn the lights off at Lab Control: you light the walls and yourself. Step onto the ceramic,
    the grate and the threshold: they stay dark. Have the Handler cross all of it: nothing.
59. **What changes it.** Be Still (wider, breathing). Set Dampen, then Suppress: one cell under you stays lit. `wg_psion burn
    <you> out` does the same. Make noise beside it. Cast something. Change your colour, and try a very dark one: it should still show.
60. **Two Espers.** Stand two tiles apart and look between you. Is it clear whose light is whose? Try Reduced motion.
61. **Burning a cell.** Borrow until you black out while on the floor. The cell under you goes to mirror and stays dark. Use a
    gold bar on it, then walk over it. There is a burnt one in the far corner and a mended one in the middle already.
62. **After hours.** Leave the floor and watch from the Handler's side. `wg_floor visit` lights the trail now. Turn the floor off at
    the console first and do it again. `wg_floor write still` shows the writing by itself.
63. **The marks.** Find the tape, the chair's scuffs, the mug, the paw prints, the count of days by the bed and the
    corner where the old deck shows. Do any of them read as clutter? They are decals, so mappers choose.
64. **Perhaps.** Leave her alone by the plates and watch through the glass until there are two of her.

### Kinesis effects

65. **All eight.** With a second person to aim at, use Grip, Manifest, Pull, Wrest, Lift, Slam, Throw and Crush. Each has its own
    picture in your colour, on the body or the hand it touches. A refused cast shows and plays nothing.
66. **Chains.** Lift then Slam, and Lift then Throw: the second cuts straight in, with no letting down between them. Throw
    to the left, up and down: the wake always trails behind. Slam by itself lifts first (step 164).
67. **Crush.** It gets heavier every two seconds, with a lower beat each second. Have somebody hit you in the middle of it: the
    weight lifts at once and nothing more lands.
68. **What others see.** The Handler sees all of it through the glass, and nothing on it says whose it is. A Wrest on the floor
    shows one knot for each weapon and makes one sound.
69. **The sounds.** The room still drops away as a power lands, and the power itself is what you hear in the gap. Is any of them
    too loud, or too much in a row? They are the ten files in `Resources/Audio/_WG/Psionics/Kinesis`.
70. **Reduced Motion.** Each power is one still picture that fades, and nobody sways while lifted.

### The awakening

Every word of it is in one file: `Resources/Locale/en-US/_WG/Psionics/awakening.ftl`. `Edit-Awakening-Words.cmd` opens it.

71. **Your own words.** Type `wg_awakening` in the console (the key under Escape) and look around. It plays on your screen only
    and changes nothing about your character. Change a line in the file, save, click back into the game: the new words are
    there. `wg_awakening ask 4` starts at the fourth question, `wg_awakening sky` at the seven constellations, `wg_awakening own`
    and `wg_awakening alone` at letting a path go, with a Handler and without.
72. **The questions.** Do they sound like the same voice? Does each answer feel like something a person would pick? Which path did
    it lean to for you, and does that feel right? The cloud round you takes the shape of what you answer.
73. **The seven.** Six stand two by three with the stream between them, in any window. Mend is on the stream itself: it parts, and
    the stitches draw it shut again. Rest the pointer on each for its line. Click
    one: it opens alone, and its stars say what they do. Can you tell what a path is for before you take it? "All seven", a right
    click or Escape goes back. Try the arrow keys and Enter as well. From all seven, Escape opens your eyes.
74. **For real.** `wg_psion awaken <player>` starts a character over and opens the scene for them. Answer, choose, open your eyes.
    Close it in the middle first: it waits at a shrine and asks again. Once every question is answered it never asks again.
75. **Pain.** Have somebody hit you in the middle of it. Your eyes fly open and nothing is decided.
76. **Speaking.** The chat goes quiet with your eyes shut. Have somebody near you speak: it comes back. The radio doesn't bring it
    back. Press T: it comes back too.
77. **Letting go alone.** At a shrine with nothing waiting for you, use it, or pick "Look at Your Paths" on it. Let a path go: one
    level and your growth. At level 1, only the growth. Your colour, Keystones and other path stay.
78. **Letting go with a Handler.** Lie in the chamber and close the canopy. The Handler presses "Talk Them Through It" on the
    patient monitor and stays near. Only the growth goes. If they walk off, nothing happens.
    Outside the test rooms the Handler needs ASF access for it, as at Lab Control: try it with and without an ASF ID.
79. **The plain window.** In the Esper window's Settings, untick "Shut my eyes when I awaken or choose a path" and do 74 again: the
    same words in an ordinary window. Tick it and the scene is back.
80. **Reduced Motion.** Nothing drifts and every change is quick.

### The field beyond the lab

81. **An ordinary ship.** Walk off the lab into any powered room and shut your eyes, or turn Sense on. Every powered thing has six
    edges round it: count the bright ones. A lamp has one, a workshop machine about three, storage and generators more.
82. **Changing it.** Load a machine, or cut its breaker, and watch the edges follow. Point at something for its words, and use
    Resonance for the watts. Does an engine room feel different from a corridor?
83. **Sensor floor.** `wg_esperpanel`, then Broadcasts, standing by a sensor floor: try Stray Light and the three words.
84. **Cast marks.** Have somebody use one power from each discipline. Hush closes the hex, Null breaks it, Stasis fixes six points,
    Fold draws it together, Echo answers it and Mend draws a parting shut. Kinesis keeps its own effects.

### Growing with somebody

85. **A new power.** `wg_psion awaken <player>`, choose a path, then use the new power. It burns, one grade of strain each time and
    never more than two, and the wheel says how many uses are left. Again at once: it burns and teaches nothing. Three uses, two
    minutes apart, and it's theirs. Does it feel like learning, or like being told off?
86. **Coherency.** Two players with saved characters, one an Esper. Have the Handler start a trial and see it through, talk them
    through their paths, or watch the monitor while strain heals in the bed. `wg_psion coherency <player> <player>` shows the
    number and a third value sets it. At 25, 50, 75 and 100 each of them is told, and either can examine the other and see it.
    Nobody else can.
87. **What it's worth.** Set it to 100 and heal a grade of strain with the partner near: 50 s instead of 60. Send them away: 60.
88. **Astral.** Tick the box in the Esper panel. A pin on the HUD, and the word beside their power level. Leave and come back next
    round: all three are kept. Then untick it, spawn the pin (`WGEsperAstralPin`) and have a level 6 Esper put it on. Anybody else
    who tries it on afterwards can't.

### What pushing too hard leaves behind (2026-12-24)

`wg_psion burn <player> 1` (then `2`, `3`, `out`, and `0` to clear it) sets how badly somebody is burnt, so you needn't earn it.

89. **Colour bleed.** Go through the four. The cracks reach further in with each grade, and burnt out they are grey. Can you still
    play with a grade 3 on screen? Is it too much, or not enough? "See my own burn run across my sight" among your habits turns them off.
90. **At the temples.** Have the Handler stand beside you at each grade, then examine you. The veins are under a hat and gone under a
    whole mask. From four tiles away there is nothing.
91. **Tremor.** Use a power beside running machinery, or while somebody talks: your hands shake and so does the picture of you when you
    use the next one. Now and then what you hold slips, or what Grip has. Be Still in the chamber: it passes much sooner.
92. **Ringing ears.** Use any six-Focus power, or `wg_psion response <player> silence`. The world goes half as loud and creeps back over a minute.
    Shut yourself in the chamber: it stops. "Let my ears ring after something great" among your habits turns it off.
93. **Not Yet.** Raise a Barrier, press Not Yet, and have somebody shoot it to pieces. It takes the hit that should have broken it, breaks on
    the next one and leaves you at the third grade. Do it again while you are there: you burn out.
94. **Just once more.** `cvar wg.psionics.last_chance 1`, then `wg_psion burn <player> out` on an Esper who knows Barrier, and hurt
    another player beside them until they go down. A button appears for twelve seconds. Nothing else they have works. Set it back to 0.25.
95. **A life for a life.** Kill one player. As an Esper of level 3 or more, stand beside the body, right click it and pick "Give them your
    life". The dead one is asked, then you are, once. Try a no from each. Then a yes. Do the words carry it?
96. **A new brain.** Clone an Esper at the cloner. They know all their powers, and every one says "still burns, 3 more uses".

### The Angler (2026-12-24)

97. **The fish.** Call it with Summon and walk round it, in the light and in the dark, in two different colours. Does it look as if it is
    swimming? Its lure lights the floor a little for you and for no one else, until it bites.

### A kind power for each discipline (2026-12-24)

`wg_psion make <player> 6 WGPsionicMend WGPsionicEcho` makes a level 6 Esper with two paths, and `wg_psion holds <player> 6` refills
them. Steps 98 to 104 need the powers named; 105 to 111 are Mend's.

98. **Rouse** (Null, 1). Take a lamp or a console with no power and wake it. The lab makes its own, so put something out with **Snuff**
    first. It runs for thirty seconds while you stay close. It won't wake a ship's gun, or something that is broken rather than
    unpowered.
99. **Fetch** (Fold, 2). Have somebody lie down across the room: they're at your side. Put glass between you: only somebody dying, dead or
    unconscious comes through it. Can it be used to take a prisoner out of a cell? It shouldn't.
100. **Phantom Hand** (Kinesis, 1, then 1 every twenty seconds). Take an arm or a leg off somebody. A limb of light stands in its place, and
     they can hold things or walk with it. Let go: whatever it held drops, and they go down.
101. **Vigil** (Echo, 1). Ask somebody. They get a small window with half a minute to answer. After a yes you always know which way they
     are and how badly they're doing, through walls. They see that you're watching, and either of you can end it.
102. **Echo of the Dead** (Echo, 2). Have somebody speak and then kill them. In Sense there's a mark where they fell. Use the power on it:
     you hear the last words they spoke, in their name. Somebody who said nothing leaves no mark. Is it the right length of quiet?
103. **Lull** (Hush, 1). Ask somebody to sleep. A yes puts them under deeply enough for surgery without pain. Operate on them: they sleep on
     (step 169). Hurt them any other way: they wake. Let them try to wake by themselves too.
104. **Keep** (Stasis, 1). Take an arm off, use Keep on it, wait ten minutes and sew it back on. Do the same with a body and the smell.

### Mend

It's meant to buy a doctor time, never to take their place. The question for every one of these: does the infirmary still matter?

105. **Sounding** (1). Read somebody from eight tiles. The analyzer's own window opens and stays live. Walk away: it goes still. They're told
     that somebody is looking. Try it on yourself, and on a chassis: it's refused.
106. **Staunch** (1, then 1 every twenty seconds). Cut somebody and aim at the part. It stops. Let go: it starts again. Try an internal bleed.
107. **Ease** (1). Break somebody's arm and ease it. It comes back over ninety seconds, and it isn't enough for surgery.
108. **Quicken** (2). Wounds close while you watch, and blood comes back, poison goes and organs mend. They get hungry.
109. **Transference** (3). Their worst wound closes and opens on you at half the size, in the same place. Aim at a part to choose which.
     A broken bone comes over a grade lighter. A cut artery has to be held shut first, by Staunch or a tourniquet. A cut tendon stays the surgeon's.
110. **Harbour** (6). Stand among people who are badly hurt, on both sides of a fight. Nobody within six tiles dies or feels pain for thirty seconds. Move, cast
     or get hurt and it ends early. Whoever should have died by then does. Can a crew win a fight with it that they shouldn't?
111. **Choosing it.** Do the awakening again and answer as somebody who'd want to help. Does Mend lean towards you? Its words, the new question
     and every new star's line are Claude's drafts for Kiki to change.

### Certificates (2026-12-24)

Three players make this easy: an Esper, a Handler (spawn as Concord with the Handler's ID card, or spawn `WGAsfHandlerIDCard`) and an Envoy.
`wg_esper_file see <player> <proof>` ticks something off without sitting it.

Every word on the card is in one file: `Resources/Locale/en-US/_WG/Psionics/certificate.ftl`. `Edit-Certificate-Words.cmd` opens it.

112. **A file.** As an Esper of level 1 or more, sit a whole reading in the scanner chair. Lab Control's log says a file is opened, and the
     Register tab has their name. Do it as somebody latent, and with a mask on: neither goes on file.
113. **A Spark.** Run Stillness on them for forty seconds. "Ready to sign" appears beside their name. The Handler signs with the Esper at the desk, and
     the card prints. Walk the Esper out of the room first: it can't be signed. Can a Handler sign for themselves? They shouldn't.
114. **The card.** Open it and read all of it. Is it something you'd want to carry? Give it to somebody else to read. Is the face right for a
     Moyo, a custom body and somebody very small?
115. **The rest.** Four plates out of five and a controlled cast make a Luminary. Bring another Esper through a trial for a Radiant. Black out
     first: it can't be signed this shift.
116. **Next shift.** Restart the round and join as somebody else's crew. The card is in your pocket. Clone them: no second card.
117. **Taking it back.** The Handler asks and says why. The Envoy sees who asked and the reason, and answers. Try refusing first, then agree. Lay the
     old card on Lab Control: the seal is cut out. What does the Esper have to do to get another?
118. **A judge.** In the Bench app, pick the Esper as the offender: it says "Sanctioned Esper" and who signed. Pick an Esper with no file:
     it says nothing. Charge somebody with Unsanctioned Practice and look at them again. A medical scan says the same. A Handler can strike
     the charge out in the Register tab, for somebody who was never an Esper to begin with. Charge somebody as a Rogue Esper: they're
     Wanted with a bounty, and both say "Rogue Esper" until the charge is pardoned, struck out or signed away.

### The floating shrine

119. **Nobody else.** `spawn WGPsionicShrineRelic` between an Esper and somebody who isn't one. Neither sees anything. The Esper turns
     Sense on: it comes up out of nothing, with its own water round it. The other one still sees an Esper staring at the floor.
120. **Level by level.** `wg_psion make <you> 0`, then 1 to 6. The sea calms a little each time and one more lantern burns. With a trial
     or a choice waiting the next one flickers.
121. **The water.** Do it in open space with Sense on and walk out to it: the water holds you, and answers your feet. Turn Sense off
     and you're floating like anybody else.
122. **Eyes shut.** Shut your eyes beside it. It's in the room with you. Press it: the trial opens, or your paths.
123. **Walking past.** With a trial waiting, stand near one without Sense. Every now and then you hear water.
124. **The way there.** With a trial waiting, follow the lanterns to a real one, out past the station (steps 132 to 134). Is it worth
     the trip?

### Three for every day

125. **Throw Voice** (Hush, 1). Pick a spot across the room and say something. The words come up over that spot, in your name, and you hear
     them from there. Whisper, or use your headset: that stays with you. Walk out of sight of the spot: your voice comes back.
126. **Override** (Null, 1). Open a door from across the room, press a button, open a console, then Lab Control. A door that wouldn't open
     for you doesn't. A console closes when you can't see it any more. Take an ID card out of one from there, or print something: neither
     should reach your hand.
127. **Ward** (Stasis, 2). Open an airlock to space and put a ward across the doorway behind it. The air stays, and people walk through.
     Try a gap wider than five tiles, then one with no wall at one end. Set off a grenade beside it: it breaks.

### A line from the Handler (2026-12-25)

128. **The words on it.** Type `wg_certificate luminary` in the console (the key under Escape). It opens a certificate on your screen only,
     made out to your own character. Open the words with `Edit-Certificate-Words.cmd`, change a line, save and click back into the game: the
     new words are on it. `wg_certificate astral`, `wg_certificate spark withdrawn` and `wg_certificate radiant write` show the others.
129. **A line of their own.** As the Handler, use a pen on somebody's certificate and write in the ruled space. There's a pen in every PDA,
     and one on Lab Control's desk. Ctrl+Enter or "Write it in" ends it. Is there room enough? Read it as the Esper: is it something you'd want
     to find there?
130. **Whose pen.** Try it without the Handler's ID card, in your own certificate, and in one whose seal is gone. Have a second Handler
     write over the first one's line: their name stands beside it.
131. **It stays.** Sign for the Esper's next certificate, or restart the round: the line is on the new card too, and in the Register tab.
     Take the certificate back: the line goes with it.

### The way to a shrine, and what goes by under one (2026-12-25)

The lab that `Play-New-Lab.cmd` starts has one shrine of its own, 300 m out, a different way every time. Go out by the glass door in the
south wall. On the jetty are jetpacks and hand-held scanners: put a jetpack on, step off the end and switch it on. The air is good out there.
At level 6 there is nothing left to be tried for. `wg_psion make <you> 3` and then `wg_psion experience <you> 99999` have a trial waiting.

132. **Lanterns.** Out there, or in the sector, turn Sense on. Small lanterns drift off towards the nearest shrine. Turn, walk, fly the ship round:
     they keep to the same way. Follow them on foot or with a jetpack: there are always some ahead of you, until you see the shrine.
     `wg_psion experience <you> 99999` has a trial waiting: they burn brighter, and show while you're Still as well. Are they in the way
     when Sense is on for something else?
133. **On the radar.** Open a ship's helm with Sense on. A small light with rings going out from it sits at the rim, on the shrine's
     bearing, and comes in off the rim once it's in range. Whoever sits beside you sees nothing there.
134. **Eyes shut.** Point at a lantern: it waits for you, and says how far, and which way. Further in, the pull lies on the side it's
     really on.
135. **Something underneath.** At a shrine in open space with Sense on, type `wg_anomaly under`. The sea stirs, and something dark goes by
     under the water, off to one side and on past the edge of your screen. By itself it's about one visit in seven
     (`wg.psionics.shrine.anomaly_chance`, or "Chance the anomaly passes under a shrine" in the Esper panel). Too often? Not often enough?

### Beside somebody who has sunk (2026-12-26)

136. **Unheard as well as unseen.** With both windows open, sink a step away from the Handler and walk round them, while they look at Lab
     Control. Their window stays up, and they hear nothing of you. Rise: your footsteps are back. Another Esper hears you all the while.

### Two interfaces, two buttons (2026-12-26)

137. **One each.** Esper and Close Your Eyes sit side by side on the hotbar. Esper opens the window: the field plot, your powers, your
     growth, and your colour and habits under Settings. Close Your Eyes shuts them. Each opens and closes only its own, in any order.
138. **Both at once.** Open the window, then shut your eyes: it stays. Pop it out onto another screen if you have one, close it there and
     open it again: it is back in the game, whole. Pick a colour in one and look at the other, then do the same with a filter under the
     plot and a word such as iron. Escape closes the window first and opens your eyes second. Is the window in the way in there, or good
     company?
139. **From inside.** With your eyes shut the hotbar is out of sight, but its keys still work. The last of the habits (click yourself
     twice) opens the window, and the window's own "Eyes Shut" button opens your eyes.

### Carried (2026-12-28)

140. **In somebody's arms.** With both windows open, have the Handler carry the Esper (right-click them, Carry). The Esper is told that nothing
     answers while they're being carried, and their hexagon goes grey. Try a power, the wheel, the hexagon and Close Your Eyes: each says so, and
     costs nothing. The window says CARRIED on every page. Put them down: it all works again, with the Focus they had.
141. **Caught in the act.** Have the Esper hold a crowbar with Grip, and pick them up then: it drops. The same with a projection in their
     hand, a console held open from across the room, and their eyes shut: it goes out, it closes, they open.
142. **In a bag.** Any small species does (an Avali, a Resomi, a Felinid). Right-click a duffel bag, Insert yourself: the same as in somebody's
     arms, on the floor or on a back. Climb out and it is over.
143. **On a shoulder.** Make the Handler's character much larger than the Esper's, then Offer a ride and Accept ride. Nothing answers up
     there. An Esper underneath keeps every power, also on whoever sits on them.
144. **What still works.** A locker, a crate, a chair, a wheelchair, a mech, the isolation chamber (Be Still only, as before). Say if any of those should
     count as well.

### Nothing synthetic (2026-12-29)

145. **Your own Esper.** LabEsper turned out to be a Synth: a new account gets a random character, and the lab made it an Esper whatever it
     was. It is the same Synth now, set to Organic, which is the one way a Synth can be an Esper. Everything works as it does for anybody.
146. **A machine.** In the Esper's console type `spawn MobIPC`, then `controlmob` and its number, then `wg_psion make localhost@LabEsper 3`.
     It says no, and so does the Esper panel. A Synthetic body has no hexagon, no hotbar buttons and nothing to learn at a shrine.
147. **In the character creator** (it needs a lobby, so not in the lab's own server). An Esper whose Biotype is set to Synthetic joins without
     their powers and is told once where they went. Set them back to Organic: it's all there, at the same power level, with nothing to train again.

### Afloat, Surge and Ebb (2026-12-29)

148. **Afloat.** Hold something small and use Afloat (on the wheel, for every Esper). It hangs beside you with a mote of your colour on it, a
     pixel up and a pixel down. Turn round: it stays where it is. Walk: it comes along. It costs one Focus, once.
149. **How many.** Level 6 with Kinesis first keeps four up: `wg_psion make localhost@LabEsper 6 WGPsionicKinesis`. Any other discipline
     keeps two from level 4, and one before that. Something large is refused until level 4. Kinesis is always a size ahead.
150. **Taking them.** Click one with an empty hand, or use Afloat with an empty hand for the last one up. Then let the Handler's character stand next
     to you and click one. They have it, and you are told.
151. **Dropping them.** Get knocked down, cuffed or carried, or Sink. All of it lands at your feet.
152. **The floating hands.** Esper window, settings, "Let What I Hold Float off My Hands". Look at both hands from all four sides.
153. **Surge.** Kinesis at level 4 or more. Stand in a corridor with people, tools and a crate ahead and point down it. Three tiles wide, eight
     long, three Focus. People fall and fly, further when they are close to you. A wall at the end hurts a little.
154. **What holds.** Somebody in a seat, anything bolted down, and everyone behind a wall or a shut door. Magboots stay where
     they are, and whoever's in them goes over.
155. **Ebb.** Beside Surge on the wheel. The same wave comes from the far end and leaves them at your feet.
156. **Numbers to judge.** Length, width, Focus, how far it flings and how hard a wall is are all in `kinesis.yml`, under Surge.

### Shots you can see stop (2026-12-30)

157. **Shoot at a dome** (Stasis, 4). Have somebody fire a full magazine at an Esper inside Stop. On the shooter's screen, the Esper's and
     everyone else's, each round stops just inside the edge and hangs there with a hex behind it. None is seen reaching the Esper.
158. **Return.** The rounds fly back with fresh tracers, and hit whoever fired them. Shots fired from inside the dome fly out freely and are no part of it.
159. **Shoot at a Barrier and a Catch.** On the shooter's screen the rounds stop at the shell. Catch takes one round of a burst and the next goes through.

### Edges you can see (2026-12-30)

160. **The edges of your sight.** Have somebody send you a Tint, a Feeling and a Thread, in a wide window and in a tall one. The colour follows every
    edge of the window. The same goes for the border while you're held by Hold and for the light Vigil keeps at the edge of the view.
161. **Shake It Off.** While somebody is reaching for you, the panel stands beside the action buttons and covers none of them, in both chat layouts.

### After the showcase (2026-12-30)

162. **Thermal Exchange** (any path, level 3). Use it on something near you, then on something else: a generator, a canister, a beaker, a hot floor. The heat goes
     across. From level 4, people too. Keep it more than ten seconds and it goes into you. Put a lot of it into a full oxygen tank from far off.
163. **Pair.** Use it on a crowbar on the floor, or hold one and pick a spot. There are two of it, fading in and out. Have somebody take either one. That one
     is real and the other is gone. Two relay pads still link up as before.
164. **Slam** on somebody standing. They go up and come down in one go, for 4 Focus. Somebody you're already lifting: 1.
165. **Throw** somebody at a wall, at a locker and at another person. They land on their back every time. The other person goes down as well.
166. **Gate and interference.** The meter in Sense decides. At 50 or more at either end it refuses, says which end and gives the number. A white-noise
     generator holds its hull at 60 or more.
167. **Hush** takes a voice. For thirty seconds you speak as them: name, sound, colour, over the radio too. They can't speak. Does your own accent give
     you away? Have somebody listen who doesn't know. Take a second voice: the first goes home.
168. **Read** (Echo, 1) on somebody calm. Their light is the colour of how they are, through walls, without Sense. They go into harm mode: it turns red
     and you're told. They hit or shoot at somebody: a thread runs to that person for a few seconds. You catch up to three scraps of what they said
     or heard in the last three minutes.
169. **Lull and surgery.** A whole operation on somebody asleep, long enough that the five minutes would have run out. They sleep through it.
170. **Quicken** on somebody whose body doesn't heal by itself, a Diona or a synthetic excepted. It should do for them what it does for anybody.
171. **Harbour and pain.** Somebody screaming in pain crit gets up inside it. When it ends, the pain is back.
172. **Dread.** Be the victim, with headphones on. Five moments over twenty seconds that only you see and hear. Is it enough? Too much?
173. **Blackout and augments** (Null, 3). On somebody who isn't an Esper: mantis blades, eyes, a laser in the arm, dermal plates, a Sandevistan, all off for
     twenty seconds, and back after.
     An augmented heart beats on with none of its extras. Grown mutations don't notice. No ability is ready any sooner for it.
174. **Lance** (Keystone). Grant it to a human. Is the beam wide enough, and loud enough?

### The Astral suit (2026-12-31)

175. **Buying it.** Ask the ASF drobe for the Astral suit, gloves and boots as somebody who isn't an Esper, then as a level 6 Esper: refused both
     times, and no money gone. `wg_psion astral <player> on`, ask again, pick a colour: each piece comes out in it. Hack the drobe to throw things
     out, or break it: none of the three comes with the rest.
176. **Wearing it.** Zipped and open, both cuts, all four sides, with the pin on. `wg_certificate astral` shows the photograph in the suit.

### What the suits do (2026-12-31)

177. **Focus in a suit.** Examine all six: 5, 10, 15, 20 and 25%, from the Sounding up to the Nacre, and 30% on the Astral. Be Still in the
     isolation chamber and count the seconds to one Focus, first without a suit and then in the Nacre: about four, then a little over three. Is
     that worth having? Too much?
178. **Your own light.** Print a Riptide or Nacre set. It's violet until an Esper puts it on. Then it's their colour, and it follows when they pick
     another one. It keeps the last colour when it comes off. On somebody latent, or on anybody else, nothing changes. Turn the lamps off: the
     suit, the gloves and the boots all shine.

### Two ways out of the Undercurrent (2026-12-31)

179. **Shake It Off.** Have an Esper reach for you and send a Tint. Point at the button, then press it: the tint goes, and they see “Out of reach”. For two
     minutes their Reach finds nothing. After that it holds you again, or puts the card in front of you if you have “Ask me first for each Esper” on.
     Is two minutes about right?
180. **Shut Them Out.** The first press does nothing but shake and turn red, and names who it will block. The second blocks them for the round. On the
     card, **Block This Round** asks once more the same way.

### Something wet (2026-12-31)

181. **Your own blood.** Pick a blood colour in the character creator and run `wg_psion response <you> nosebleed`. The line over your head and in chat
     is in that colour, and so is the drop at your feet. Without one it's your species' own: an Arachnid's is blue, a Goblin's green. A dark one is
     turned up until it can be read. A skeleton wipes its lip and finds nothing.

### The suppression collar (2026-12-31)

182. **On somebody.** Join as a Handler: cuffs, collar and controller are in the bag. Put the collar on an Esper and on somebody who isn't one. Both are told
     it locks, and nothing else about it differs. Its lights are mint for Dampen, amber for Suppress and red for Silence, worn or on the floor.
183. **By hand.** Right click whoever wears it: four settings and the lock, two seconds each. The Esper loses powers as they would in the lab. They can still
     be still.
184. **The controller.** Tap it on the collar or on whoever wears it, then use it in your hand. Change the setting from across the ship. Unlink it. Try a second
     controller on a locked collar: refused.
185. **Getting out.** The wearer can't take a locked one off, and can struggle free in a minute of standing still. Anybody else takes it off in a few
     seconds. Is a minute about right?
186. **Damping cuffs for Judges.** Join as a Judge: a pair is in the bag, and no collar. The cuffs are also in every vending machine, lathe and trader that
     has ordinary handcuffs.

### In the wallet (2026-12-31)

187. **Your certificate.** Take it out of your pocket and click your wallet with it: it goes in, and takes one square. Open the wallet and use the
     certificate in there: it opens, so you can show it without taking it out.

### On no other plane (2026-12-31)

188. **Ram a shrine.** Fly a ship over one, then jump a ship onto one. It stays where it is, and nobody aboard notices. Walk into it with
     Sense on: the water holds you, and the shrine lets you through.
189. **Stick something to it.** With C-4 in hand, click a shrine: the trial opens, or your paths, and the C-4 stays in your hand. Then try the
     C-4 on a Seam and on the Angler: nothing. A knife still cuts the Angler. Close the Seam (Alt-click) with the C-4 still in hand.
190. **Don't give it away.** Point at a shrine with somebody beside you who isn't an Esper: they only see you point at the floor. Neither a
     photograph nor its caption shows the shrine, or an Esper who has sunk, and a gunner can't lock on to either.

### Augments in an Esper (2026-12-31)

191. **Awaken with augments.** Take a character with S.P.E.E.D legs, a tool arm, cybernetic eyes and a Sandevistan, fold a tool out, and become a
     latent (`wg_psion make`). The tool folds in, the actions go, you walk and run like anybody else, and one line in chat tells you why. Focus
     gathers and powers work.
192. **The limb still works.** Hold things, hit things, walk. Lose a leg as an Esper and have medical put a S.P.E.E.D leg on: you walk again, at the usual
     pace, with your powers. The same with a J.W.L arm: it holds a crowbar and doesn't pry a door by itself.
193. **Heart, lungs and liver.** With augmented ones you breathe, medicine works and you don't fall over. Nothing about it is better than with your own.
194. **In somebody else.** Take a dormant arm off an Esper and put it on somebody who isn't one: it does everything it should.
195. **Afterwards.** `wg_psion remove`: they all start up again. End the round as an Esper with bought augments: the character still owns them.
196. **Nobody can tell.** Scan a latent with a health analyzer: their augments are listed as anybody's are, with no word about being dormant.
197. **The other way round.** Hurl or Hush somebody with working augments: it wears off twice as fast, as before. On somebody with a plain prosthetic, or
     on an Esper with augments, it lasts the full time.
198. **A neural jack.** A character with the Neural Jack trait loads a data stick. As an Esper they can't: the jack is dormant, and only they are told so.

### Away and back (2027-01-02)

199. **Home by Gate.** Press a Seam on your ship, go to the station and let the ship fall asleep (`wg.stasis.enabled true`, and `wg.stasis.player_idle 60`
     so it takes a minute). Open a Gate: it opens, and you step out onto a ship that is awake. With a white noise generator left running aboard it is
     refused, asleep or not.
200. **To the other server and back.** With two servers joined (`Content.Server/_WG/Crossing/README.md`): sink, and go through the archway. You come out
     in plain sight, with your powers and Focus as they were. Go back with two things afloat: they are in your hands, or on the floor you left. Nothing
     is earned over there. Grow a little once you are back and end the round: the growth is saved, and you have one certificate, not two.
201. **Asleep in a zone.** Log off on the other server as an Esper, let the zone go to sleep and come back the next day: no clock has run out early and
     none has stopped.

## Later

- **ASF jobs.** A Handler is a job in Concord now, picked as an ID card (JobCards module). Starting another scan early asks for that card.
  Lab Control and the patient monitor still take any ASF access.
- **Lantern anchor spin speed.** The art pack turns the ring slower at four held than at five; the RSI has one speed.

## Credits

- Astra (OpenAI Codex) for Kiki: chamber, scanning chair, balance, fork, mantle, band, room kit, terminal, puck,
  strip light (`Resources/Textures/_WG/Psionics/Equipment`, `Lab/instruments.rsi`, and the ASF module's
  `Resources/Textures/_WG/Asf/Lab`). CC-BY-SA-3.0, credited in each `meta.json`.
- Astra (OpenAI Codex) for Kiki, 2026-12-21: Esper wetsuits R2 with their zip code, the ASF cloaks, the Manifest
  forms with their pilot code, and the Lantern Anchor and seal art to Kiki's design. CC-BY-SA-3.0 proposed.
- Dot (Astra, OpenAI Codex), 2026-12-24: the six edges in Sense, a cast mark for each discipline and the sensor floor buttons.
- Claude for Kiki, 2026-12-31: the suppression collar and its controller, in the palette of the Handler's damping cuffs. CC-BY-SA-3.0.
- Claude for Kiki, 2026-12-31: the Astral suit with its gloves and boots, over the graphite cut of Astra's Current suit. CC-BY-SA-3.0.
- The floor's lights (`Lab/Floor/response.rsi`) and tiles are Astra's. Claude relit the tiles and drew the cells and marks
  (`floors.py`), 2026-12-23. CC-BY-SA-3.0.
- The awakening is Claude's (Anthropic) after Kiki's brief and rulings, 2026-12-23. Its two sounds are made by
  `Tools/_WG/Psionics/gen_awakening_sounds.py`. CC0-1.0.
- The mote, Surge and Ebb, their streaks, icons and sounds are Claude's (Anthropic), 2026-12-29, made by `Tools/_WG/Psionics/Afloat` and
  `Tools/_WG/Psionics/Waves`. CC-BY-SA-3.0.
- The Kinesis effects and their sounds are Dot's (Astra, OpenAI Codex), 2026-12-23. CC-BY-SA-3.0.
- Claude (Anthropic) for Kiki, in Astra's palette: reservoir, heat cell, relay pad, calibration coil, cradle, scan
  record, the chamber's interference pulse, straps and canopy, the patient monitor, the chair's paired motes, and the resonance, exchange, pair and esper
  icons. CC-BY-SA-3.0. Generators in `Tools/_WG/Psionics/Lab` (`lab_sprites.py`, `refine.py`, `chamber_bed.py`, `bedside_sprites.py`) and
  `Tools/_WG/Psionics/gen_icons.py`.

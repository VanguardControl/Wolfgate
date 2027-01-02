# Psionics

Espers draw Focus in quiet areas and spend it on powers from seven disciplines. Noise interrupts
the draw and drains Focus. See [the staff notes](../../../Docs/_WG/Psionics/STAFF.md) for running events
and [the lab checklist](../../../Docs/_WG/Psionics/LAB.md) for playtesting.

## Using it

- **Players** read the guidebook page (Psionics, under the Wolfgate guides) and the lore pages it links. Once they
  are a psion they see the gauge as an alert: clicking it, or the Be Still action, starts and stops drawing. The wheel
  (N by default) leaves out the powers that can't be cast on what the pointer was over: a person, an item, a machine or
  a wall. One aimed at a spot, or with no target, is always there, and open floor shows every selected power. Its second
  page is the Undercurrent, the consent-gated roleplay powers, whose toggles sit straight after adult content in the
  consent settings. Whoever is reached has two ways out, on a panel: Shake It Off ends it and keeps that Esper away for two
  minutes (`WGUndercurrentSystem.ShakePause`), Shut Them Out ends it and blocks them for the round.
- **Becoming a psion** always starts a latent, by whichever way in: the quiescent lobe (a rare find in medical salvage, set
  into the head by surgery), an artifact effect, an invitation for people who roleplay, or a storyteller. The artifact and
  the invitation pass by whoever has working augments, since those would go dormant. A latent grows by stillness, careful use and company, is
  pulled to a shrine when the next power level is ready, and passes a trial there. A new power burns until it is trained
  (`WGPsionicPracticeSystem`). Coherency grows between an Esper and whoever looks after them (`WGCoherencySystem`). Power level,
  disciplines, experience, colour, Keystones, training and Astral are saved with the character, and Coherency with the pair.
- **Nothing synthetic is ever one** (Kiki, 2026-12-29), and the body decides, not the species. A character whose biotype is Synthetic, a
  borg, a positronic brain, a pAI or a bot is refused by every way in, `wg_psion`, the Esper panel and the lab included, because
  `WGPsionicsSystem.MakePsion` returns nothing for a machine (`WGPsionicBodyHooks.IsMachine`). An IPC or a Synth set to Organic is like
  anyone else. An Esper who is made Synthetic, between rounds or in the middle of one, keeps their record and their gift sleeps: they are told
  so once, and it is back as it was when they are Organic again. Until then they aren't on file at the desk or on a scan, and no card is in
  their pocket.
- **Augments go dormant in an Esper** (Kiki, 2026-12-31), latents included, and an Esper keeps every power. A limb works as a plain one
  and an organ does what the one it replaced did; nothing else about it does anything until it is in somebody else, or its owner stops
  being an Esper. `WGPsionicsSystem` puts `WGDormantAugmentsComponent` on the body as it becomes a psion's and takes it off again; what
  that does is in the Augments module. They are told once a round, in private. No screen or scan of anybody else's says so, because it would
  give a latent away. `HasChrome` means augments that work, so it is never true of a psion; `WGPsionComponent.Chrome` says there are any.
- **Words.** Players read Esper, Focus and Sense where the code says psion, Holds and Look, and power level where it says
  `Rank` (Kiki, 2026-12-24). A rank is something else: the ASF's own Spark, Luminary, Radiant and Astral.
- **Admins and event staff** make and change psions with `wg_psion` (`info`, `make`, `remove`, `awaken`, `holds`, `burn`, `keystone`,
  `experience`, `attention`, `astral`, `coherency`, `response` and `deep`), use the Esper panel
  (`wg_esperpanel`: announcements in words or silence code, global effects, the ship-scale switch,
  Keystone gates, the anomaly) and move the anomaly with `wg_anomaly`. Everything hostile is logged under the
  `WGPsionics` admin log type.
- **The Esper lab** (`Docs/_WG/Psionics/LAB.md`) is run from its control console: doors, lights, interference and three
  trials. `wg_esper_lab` builds a furnished one to test in, and `wg_psion_flash` plays the overdraw flash.
- **Afloat** (`Afloat/`; Kiki, 2026-12-29: "Carrying for all Espers, definitely agreed") is a core power: what is in the active hand hangs
  beside the Esper. How many and how large is in `WGPsionicAfloatRules`: one item, two from level 4, up to four with Kinesis, which is
  always a size ahead. It isn't a focus (`WGPsionicFocusSystem`), so every other power still works. An item afloat is a child of the
  Esper with its collision off, not in a container, so it can be examined, clicked and taken like anything on the floor, and anything that
  moves it has taken it. It falls when they do, and when they are cuffed, sunk, carried, burnt out or silenced. Each client hangs it at one
  of four spots that never turn with the wearer. The floating hands (`wg.psionics.floating_hands`) are a look for whoever wants it: the held
  item and its mote move by the same offset, and the mote is drawn on the fist in all four facings (`Tools/_WG/Psionics/Afloat`).
- **Everyone else** has counters: noise itself, the ESP disruptor grenade, damping cuffs, the suppression collar, the white-noise
  generator and hebetine.
- **The suppression collar** (`WGSuppressionCollarSystem`; Kiki, 2026-12-31) is the lab's interference for one neck: Off, Dampen, Suppress or
  Silence, by the same rules (`WGEsperInterferenceSystem.At` takes the stronger of the room and the collar; `Around` is the room alone, which is
  what the survey fork reads). It behaves the same on anyone and never says who is an Esper. Whoever puts it on somebody sets it by hand, or from
  the optional controller, which holds four and reaches 60 tiles. Its wearer can't change it or slip a locked one off, but can always struggle
  free in a minute, and anyone else can take it off. A link isn't kept between rounds.
- **Being carried** counters it as well (`WGPsionicCarriedSystem`; Kiki, 2026-12-28: no powers from a bag, a shoulder or anywhere else in or
  on another player, "for every race"). In a bag, on a shoulder, in somebody's arms or inside a body no power answers, so of all the
  players stacked on one body only the one at the bottom can use any. What an Esper was holding stops as they are picked up: Sense,
  Sink, a grip, a projection, a voice, a machine, a reach. What stands without them stays, such as a ward, a silence or a Vigil, and whoever
  carries them loses nothing. Lockers, crates, chambers, mechs and wheelchairs don't count. It asks where somebody is and never what
  they are, so a new species or a new way to ride along needs nothing there.
- **Tuning** is all cvars under `wg.psionics.*` (`WGPsionicsCVars` and each part's own cvar file), changeable while a
  round runs.

Rollback: an Esper's power level, training, Keystones, Coherency and certificate are earned, so they have to go back with a round.
They are three tables, `wolfgate_psion`, `wolfgate_psion_bond` and `wolfgate_esper_file`, with rows keyed by the character's profile ID
(a bond by both). The panel doesn't know them yet, and only whoever keeps it can teach it, so `RollbackCoverageTest` fails until then. What a
body remembers in a zone's file or on the way to the other server is only a copy. The record is read again and wins, so the tables are enough.

Side server: where two servers share one database (`Content.Server/_WG/SideServer`), an Esper comes aboard the side server as the main one
last saved them, with their certificate, and every power works. Nothing about them is written there, so nothing is earned there either: no
experience, training, Coherency or trial, no call from a shrine, no new Esper by the lobe, the relic or an invitation, no Astral pin, and at
the desk no signature, request, charge or entry. What a storyteller changes lasts for the round, and so does a new colour, unless the main
server saves something new about them meanwhile or their zone goes to sleep.
`WGSideWriteGuard` doesn't know the three tables yet: its test wants them there and under `RolledBack` at the same time, so both wait for the
panel. `WGPsionicSideServerTest` covers it.

Leaving play (`Travel/WGPsionicTravelSystem`): a body can be written down and read back, on its way to the other server (`Crossing`) or in a
zone's file (`Shards`), or lie in a cryo pod.

- **What an Esper keeps up lets go** on both ends as they leave, and as they come out of a file (`WGPsionicLetGoEvent`), because only one end of it
  travels: Sense and Sink, a focus and whoever it holds, a reading, a Vigil, the Angler, a voice, a console, a reach. What is afloat goes into their
  hands or falls, so whatever looks through what they take along sees it. Whoever somebody else's power held is let go of as they come out
  (`WGShardBodyLoadedEvent`). What has a time of its own comes along with what is left of it.
- **The record counts, and not the body**, which only remembers whose it is. It is read again as their player gets in, whatever the body was when
  it was written down: the same character can have been on the main server while it slept. Without a record they are no Esper any more. Only the
  body they are in is written, and only once it has been read. A side server looks each time their player gets in, and leaves the body alone if the
  record says what it said before, so what a storyteller changed there outlasts a lost connection.
- **Shut Them Out** goes by player and lasts the round in any body. What can be earned in a round starts again with the next.
- A new component that is saved needs a line in `WGPsionicTravelTest.Fates`, which says what becomes of it. That test starts every power there is and
  sends its Esper away, and then whoever it is used on. `WGPsionicReturnTest` is about the record, and goes through the real crossing and back.

Places that sleep: a ship or a planet's site is paused while nobody is near (`ColdStorage`, `Dormancy`), and an ordinary query passes over what
is paused. So whatever an Esper can reach for from afar is looked up with `AllEntityQuery`: their Seam, an Astral's pin, and the jammers that count
at the far end of a Gate. An opening Gate announces itself there as a jump does, which wakes the ship. The Deep's islands are pinned awake, or a
creature sent there would never be fetched back (`WGPsionicAsleepTest`).

## Esper controls and perception

An Esper has two interfaces, each with a hotbar button of its own. No other psionic action places itself there. Each button opens and
closes only its own interface, so both can be open at once. A colour, filter or setting chosen in one shows in the other.

- **Esper** (`WGActionEsperPanel`) opens `WGEsperWindow`: the field plot, powers, growth, colour and settings. Wolfgate's standard
  window pop-out can put it on another display.
- **Close Your Eyes** (`WGActionEsperEyes`) shuts the Esper's eyes (`Content.Client/_WG/Psionics/Mind`): a
  client-side view, drawn at the game's pixel size, of what their client already knows. Three places lie under each other:
  the room (Sense's contacts, people in sight, Echo's lights, a shrine), themselves (powers in shells round the body) and what is
  underneath (power level, disciplines, a shrine's pull). `WGMindState` moves the lids and depth, `WGMindLayout` seats the powers, and
  `WGPsionicMindOverlay` draws. Their own colour is theirs and field blue is whatever comes from outside. Every
  impression in `mind.ftl` has a plain line under it. A new power needs a `wg-mind-power-<ID>` line and a sign from
  `Tools/_WG/Psionics/gen_mind_signs.py`; a test checks both. The hotbar is out of sight in there, so the last of the habits opens
  the window as well.

All powers remain normal actions. Assign up to four as reflexes in either view and bind their keys under Controls. The keys start unbound
to avoid collisions with piloting and chat. Power IDs, wheel exclusions and quick-cast preferences are client settings.
Colour still follows the character. The server grants all actions and validates every cast.

- Give a new power a public cursor hint in `context` if it is cast on a thing. Omission leaves it visible, and so does
  `Point`; a power with no target must not have one, which `WGPsionicWheelTest` checks. Filtering happens after
  layout. When the twelve outer cells are full, powers spill into the cells a second discipline hasn't filled, and powers the player
  took off the wheel give up theirs. What is still left over is counted under the wheel and stays in the Esper window. It never tests private traits, consent or actual eligibility. Only Grip opts into quick item use.
- The existing Look pass sends one short-lived sample to its observer every half second. It reads local air, the
  observer's radiation receiver and adjusted pain. It considers anchored fixtures within six tiles, keeps at most
  sixteen visible contacts and prioritises critical damage. The radar and overlay consume the same contacts.
- Mechanical vibration means a firing thruster on the same grid. Every powered fixture has a strength from 1 to
  6, a step for each tenfold in the watts it is using or making now (`WGFieldSignatureSystem`). `WGFieldSource` is for energy that isn't
  electrical. The plot, the room and the closed-eye view show it as six edges.
  `WGMagneticSignature` is optional and dormant outside Look. Heat means a measured temperature of at least 50 °C.
  Damage starts at 25% of the first break or destruction threshold and becomes critical at 75%. Resonance gives
  a closer reading: roughly how many watts, and how much is left of anything with a known breaking point.
- A valid Common transmission emits one anonymous pulse per send. No channel data, speech or coordinates go to the
  client. The Esper panel gets an expiring aggregate while the player is looking. Pain contributes only to the
  player's personal meter. These meters are diagnostic and do not affect Holds. Field samples never raise `WGNoiseEvent`. Remade hearing and field exposure rules are unchanged.
- The isolation chamber (`WGMeditationChamber`) and calibration coil (`WGFieldCalibrationCoil`) are part of the
  Esper lab below.

### The awakening

A psion's first level opens their awakening (`Content.Client/_WG/Psionics/Awakening`): they close their eyes, answer
seven questions and see the disciplines as constellations: six of them two by three with a thin stream between, and Mend
stitched across the stream itself. One leans their way. A click opens one alone, with its stars and what to expect of it. The second discipline and letting one go use the same sky.

- **Its words** are all in `Resources/Locale/en-US/_WG/Psionics/awakening.ftl`, which explains itself. The scene looks them up
  again as it plays, so a saved change shows as soon as the game window is clicked. `wg_awakening` (client console) plays it or a
  part of it without touching the character. What each answer leans towards is in
  `Resources/Prototypes/_WG/Psionics/Progression/awakening.yml`.
- **The rules** are the server's (`WGPsionicShrineSystem.Paths.cs`). Questions are answered once per character, and what they
  leaned towards is saved. `wg.psionics.experience.affinity_bonus` is what following it is worth. Players aren't told.
- **Letting a discipline go** costs a level and the progress towards the next at a shrine, and only the progress with a Handler (ASF access) at the
  patient monitor of the chamber the psion is sealed in. Level 1 is never lost. `wg_psion awaken <player>` starts someone over.
- `WGAwakeningScene` holds what happens, `WGAwakeningOverlay` draws it and `WGAwakeningView` lays the words over it. Pain ends it.
  With `wg.psionics.mind` off (it is in the Esper window's settings), `WGPsionicChoiceWindow` asks the same in an ordinary window.
- A new power needs a star in `WGAwakeningSky` and two lines in `awakening.ftl`. A test checks both.

### The shrines

A shrine floats on the Undertow. It is on the psion visibility layer, so nobody else's client is ever sent one, and it shows only
with Sense on, eyes open or shut (`WGPsionicShrineViewSystem`). The sea and the lanterns are the viewer's own: with every power
level the sea is calmer and another lantern burns, and the next one flickers while a trial or a choice waits. The water bears up
whoever is looking and nobody else (`WGPsionicAfloatComponent`). The shrine itself has no body: people and ships go straight through.
`WGPsionicShrineSystem` sets them adrift, and lets somebody with something to find who stands beside one without looking hear the
water. The art comes from `Tools/_WG/Psionics/gen_shrine_afloat.py`.

**On no other plane.** Whatever hangs on something only Espers see is hidden along with it, and a ship takes anything loose aboard. So a
shrine, a Seam, a last-words mark, the anomaly and the Angler carry `WGPsionicIntangible`, and so must every later thing on the
Undertow's layer (`WGPsionicIntangibleTest` looks for them). `WGPsionicIntangibleSystem` keeps them out of the game's lookups, so ships,
blasts, singularities and a gunner's lock never find them, and refuses every hand, item and tool. The Angler is a creature: it has a body
and can be struck, but nothing sticks to it. A click on a shrine, whatever is in hand, only asks for the trial
(`WGPsionicShrineTouchSystem`, client). Pointing, photographs and the lock also keep quiet about what is hidden.

**The way there.** Every psion is told where the nearest one on their map is (`WGPsionComponent.ShrineAt`), and whether something
waits for them there (`Pulled`). With Sense on, or while Still if something waits, `WGPsionicLanternSystem` has lanterns drift
off that way, and `ShuttleNavControl.Shrine.cs` puts a light on any radar they look at. Nobody else is sent any of it.

**The anomaly underneath.** Each time a psion comes to a shrine with Sense on there is a small chance
(`wg.psionics.shrine.anomaly_chance`) that the sector's own anomaly goes by under it (`WGPsionicShrineSystem.Shadow.cs`,
`WGFieldAnomalySystem.TryPassUnder`). A storyteller can send it with `wg_anomaly under` or from the Esper panel. A client draws the
anomaly before the water whenever it is near a shrine, and the water shows its shadow.

### Bench tests

- **Thermal Exchange** uses insulated reference cells of 1 kJ/K. Anchor a WGEsperThermalBench. Hold exactly
  one WGEsperHeatSink and cast on the bench. Examine both. Start at 90/20 °C, then expect 70/40, then 55/55.
  A third attempt must leave Holds and both readings unchanged. Neither endpoint calls generic temperature hooks.
- **Pair** uses two WGEsperRelayPads. Hold one and cast on the other on the floor. Give the second to a Handler.
  Using either in hand sends one pulse, limited to once every two seconds. Count received pulses by examining
  the other pad. Try the same test past twelve tiles, on different maps and after 90 seconds. The sender gets
  no delivery receipt. A pair carries neither messages nor positions.
- Both are core powers and do more than the bench needs. From level 3 the Exchange moves heat between any two things near the
  psion (`Heat/WGPsionicHeatSystem.cs`), from level 4 people as well. Pair puts any loose thing in two places until somebody
  takes one of them (`Pair/WGPsionicPairSystem.cs`). No new research awards or character progression sources are introduced.

### The Esper lab

Furniture, instruments and a room kit for the ASF's Esper lab, in `Lab/` (server, shared and client) and
`Resources/Prototypes/_WG/Psionics/Lab`. Design, power draw and the in-game test plan: `Docs/_WG/Psionics/LAB.md`.

- **Isolation chamber** (400 W). A bed with straps and a glass canopy that is moved by hand. Canopy down, its shell
  halves the patient's felt Drift with or without power, so it can carry an Esper anywhere. Wrenched down to a powered
  cable it also shuts out ambient noise, so they draw as if in silence, and feeds them air. Nothing is cast into or out
  of a closed chamber and nobody outside can touch the patient. Walking from inside lifts the canopy, power or not.
  `WGMeditationChamberSystem.SealedIn(body)` is the one answer to who is inside.
- **Patient monitor** (100 W). Watches one chamber within six tiles (alternative verb: Next Bed). It shows Wolfmed's own
  vital signs, with anything it can't read marked as missing, and a vague seven-cornered reading of which disciplines the
  patient leans to once they have lain sealed in a powered bed. An ordinary person and an Esper it can't make out both
  read flat. The client is only ever sent the seven coarse values (`WGPatientReading`).
- **Neural scanning chair** (300 W). An Esper who sits and stays Still for a whole session (60 s) gets a
  `WGEsperScanRecord` research disk: 1,500 points plus 250 per Hold they can carry (1,750 to 3,000). By themselves they rest
  five minutes between scans (`wg.psionics.scan.*`). Somebody with ASF access can start another 30 s after one ends, with an
  alternative verb on the chair. Each scan inside those five minutes starts them again and burns the Esper by a grade, and the
  chair won't start on anybody at the third. The halo sweeps for anyone seated, so watching it reveals nothing.
- **Noise survey fork** (no power). Anyone strikes it in hand to read the room as silent, quiet, murmuring or loud,
  on the same thresholds an Esper's draw uses.
- **Kinetic balance**. Spins in the gripper's colour while someone holds it with Grip.
- **Superposition cradles** (200 W each). Two anchored cradles pair with each other within 12 tiles. Seal one small
  item in either and both hold it. Opening either settles it at even odds; an Esper's Resonance on a sealed cradle
  settles it there for one Hold. A murmuring room, a lost supply or too much distance collapses it back where it was
  put. Examine keeps a tally.
- **Calibration coil** (250 W). A known magnetic source for the Look display while powered.
- The reservoir bench and heat cell show their heat on a gauge; paired relay pads show opposite spins.
- Room kit: four floors, two padded walls and a recessed window, with Astra's terminal, puck and strip light.
- **Living floor** (no power). `WGEsperLabSensitive` lights under and round Espers, in their colour. The server
  (`WGLivingFloorSystem`) only marks the bodies the floor feels with `WGFloorPresenceComponent`; the pool, the trail and
  the light on the room are the client's. The pool is the same size for everyone, and only the hexagon tiles have one. Everybody who
  has awakened lights it, down to one cell when burnt out or suppressed, and a latent never does. A blackout from Overdraw burns out
  the cell underfoot and one gold mends it. The Esper panel's Broadcasts tab can light a trail across it or write one of
  three words on intact rows of sensor cells. This uses the storyteller permission and a nearby floor.
  `wg_floor write|visit|burn` runs it by hand, and
  `wg.psionics.floor_visit_chance` is how often it lights by itself (0 for never).

For a two-client check, compare an Esper with a bystander. Close the Esper window during Look, then disable Look and
change grids. Check that the bystander never receives the observer's sample. Test hovering the toolbox with both the
wheel and a bound key. Check that a person always requires ordinary targeting. Damage an anchored wall on both sides
of each threshold and use Resonance. Verify the chamber leaves the second player's Drift and the ship's Drift alone.

### Handler field kit and rehearsal

The Handler's ID card (`WGAsfHandler`) brings the echo meter, the test mat, the noise survey fork, damping cuffs, and a
suppression collar with its controller to every shift. The Relay mantle, which hides who wears it, isn't in any loadout. Judges
start with damping cuffs too, and every place that sells or prints handcuffs has them. Collars stay with the ASF (Kiki, 2026-12-31).

Use the Relay mantle's hood action to switch from an open lining to a smoked identity blocker.
The echo meter reads recent discharges. Its alternative verb starts a 90-second Echo Hunt among
powered test windings. The meter reports distance and the Field shows the magnetic contact.
Resonance clears the fault. The observer's terminal visualises thirty seconds of noise and paid casts.

Use the mat on a clear three by two patch of deck, standing at the bottom centre. Click with an empty
hand to sample the empty right pad. The volunteer stands there and clicks to join. Click again for
a control, cast a power for a response, or leave to withdraw. The nearest completed study is visible
on the monitor. Neither device awards research or reveals latent status.

The opt-in Debug rehearsal (`wg.psionics.field_rehearsal`) builds a separate sandbox deck for local
LabEsper and LabHandler sessions. Keep it off on live servers. A door in its south wall opens on a jetty with
jetpacks and hand-held scanners, and one shrine floats 300 tiles away, in a direction that changes with every start.
WGRelayTest exercises the kit, response protocol, fault diagnosis and observer readings. WGFieldRehearsalTest builds
the same room, checks air, the way out, the cards, grants and console log, and exercises both Celestial powers at five
and six Focus.

The wide Lab Control desk runs the east bay. Its Room tab shows doors, coils, lights and interference.
Containment needs two presses and restores the previous settings on release. Trials selects the subject
and runs Stillness, Blind Plate and Controlled Cast. The selected subject has a printable report.
Echo Hunt starts and finishes appear on the same console log. A portable mat remains independent.
Leave Perhaps alone in the quiet for fifteen seconds, then try petting one of her two appearances.

Tempest and King Tide need power level six, a grant, the panel switch and six points of Focus, which Overdraw may
borrow like any other power's. The private breach overlay uses Reduced Motion.

### Esper wetsuits and ranks

Seven zip-front wetsuits, each with gloves and boots to match (`gloves_boots.yml`, drawn by
`Tools/_WG/Psionics/Clothing/esper_gloves_boots.py`): the zip verb in `Content.Shared/_WG/Psionics/Clothing`, the worn states in
`Content.Client/_WG/Psionics/Clothing`, the suits in `Resources/Prototypes/_WG/Psionics/Clothing/wetsuits.yml`. The ASF ranks its Espers Spark, Luminary, Radiant and Astral.
The Sounding suit is the Spark's lab issue, the Current the Luminary's, and the Esper Mantle (`...EsperMantle`, unlike
the lab's handler mantle coat) the Radiant's. All four sets are in the ASF drobe, which asks the
buyer for each piece's colour. The Astral suit, gloves and boots go to nobody but an Astral, who is one by an admin's word (Kiki,
2026-12-31): `WGAstralOnly` marks them, the machine asks it before it sells, and never throws them out when it is kicked, hacked or
broken. Riptide and Nacre are research sets printed at `WGAsfLathe` after `WGAsfEsperWetsuits` (tier 1, 7,500), violet until an
Esper wears them. Nobody but the wearer can zip or unzip a suit that is being worn.
The Assize suit (`...EsperJudge`) is the judges' own, polished black and red with cyan lights. It is in the judge's loadout with its gloves and
boots (`loadouts.yml` beside the suits), isn't sold, and gives 10%, like the Current (Kiki, 2026-12-31).
The ranks are certificates, whatever somebody's power level is (below).

Focus comes back faster in a suit: 5% in the Sounding, 10% in the Current, 15% in the Esper Mantle, 20% in the Riptide, 25% in
the Nacre and 30% in the Astral suit (Kiki, 2026-12-31). That is `focusBonus` on `WGEsperWetsuit`, which examining the suit tells; every new ASF suit gets a step
of its own, and one made for anybody else stands on one of the same steps. `WGEsperClothingSystem` multiplies the draw by it after everything else, so a silence or the Undertow doesn't swallow
it. Riptide, Nacre and their gloves and boots also carry `WGTakesEsperLight`: they follow the colour of the Esper wearing them
and keep it when they come off. On a latent they stay as they are, so trying one on finds nobody out.

**Astral** is an admin's to give, in the Esper panel, with `wg_psion astral` or with the pin itself (`WGEsperAstralPin`, in the spawn
menu only). Put on by an Esper at power level 6, the pin becomes theirs: they are Astral from then on, the pin comes back to them
every round, and nobody else can wear it (`WGAstralPinSystem`).

### Certificates and the register

Academy Arxum certifies Espers as Spark, Luminary or Radiant, with Astral above them (Kiki, 2026-12-24). A certificate says how far
somebody can be trusted, never how strong they are. The code is in `Academy/`, and the desk is Lab Control's Register tab.

- **What it takes** (`WGEsperCertificates.Needs`). A Spark: one full reading in the scanner chair and forty seconds of Stillness. A
  Luminary: the blind plate, right four times out of five, and a controlled cast, right every time. A Radiant: bringing another Esper
  through a trial. Lab Control and the chair tick these off by themselves.
- **The register** (`WGEsperRegisterSystem`, `WolfgateEsperFile`) keeps one file for each saved character, so it outlives the round and their
  time with the ASF. Only a full reading opens one, and only for somebody who shows their own face and name. A trial before that
  waits for the reading and is lost at the end of the shift.
- **Signing.** Somebody with a Handler's ID card signs, with the Esper at the desk, and never for themselves. Nobody who has blacked
  out this shift is signed for above a Spark. Astral comes with the pin: nobody signs for it, and it puts an end to a request made
  before it.
- **Taking one back.** A Handler asks at the desk and says why; whoever holds the Envoy's ID card agrees or doesn't. The certificate goes, and with it
  everything the lab had seen but the reading. No administrator is needed at any point.
- **The card** (`WGEsperCertificateSystem`, `WGEsperCertificatePage`) prints when it is signed, and is in its bearer's pocket at the start of every shift
  in any job. It fits in every wallet, which knows it by its tag. It never changes in a pocket: lay it on Lab Control, which cuts the seal
  out of one that no longer stands. The photograph wears the suit that goes with the certificate.
- **The Handler's entry** (`WGEsperCertificateEntry`). A pen on the card opens the ruled space on its left page, for somebody with a
  Handler's ID card and never in their own. The pen stops where the four lines do. The register keeps the entry, so the next card says
  it too, and it goes when the certificate is taken back.
- **Its words** are all in `Resources/Locale/en-US/_WG/Psionics/certificate.ftl`, which explains itself. The client command
  `wg_certificate` opens a sample on that screen only, to look at them.
- **Who is told** (`WGEsperRegisterSystem.Standing`). The Bench app and medical scanners show whether somebody is sanctioned, had it
  withdrawn, was written up under Unsanctioned Practice or, for that shift, is charged as a Rogue Esper. They say nothing at all about an Esper who isn't on file, or who hides
  their face.
- **A charge** puts anybody on file, Esper or not, so it can't be used to test people. A judge's pardon takes it off the same shift, a
  Handler's signature clears it, and a Handler can strike it out at the desk in any later one.
- `wg_esper_file show|see|entry|forget <player> [proof or words]` reads and writes a file for stories and tests.

### Manifest (Kinesis tool forms)

A pilot in `Manifest/` and `Resources/Prototypes/_WG/Psionics/Manifest`: `WGPsionicManifest`, a Kinesis power
under Grip (depth 1, 1 Hold). Each cast fills one empty hand, the active one first, with a working edge in the Esper's
colour, so two casts arm both. The held item's verbs reshape it without another cast: knife, pulse probe, driver,
spanner, cutters and pry bar at depth 1, a buckler at 2, the tide sabre and double sabre at 3. It has no timer and takes
no Focus: it lasts until it leaves the hand, its Esper goes down or a Silence reaches them, and nothing is left behind.
The blades charge heavy attacks and have attack modes, and the buckler blocks while guarding, all by the MeleeCombat
module's own rules. The pulse probe counts as a multitool, so an Esper can attune the Lantern anchor themselves.

### Kinesis, seen and heard

Each Kinesis power plays on the body it touches: Dot's sprites (`Resources/Textures/_WG/Psionics/Kinesis`, a sheet in the
Esper's colour and a white core over it, 20 frames a second) and one short sound for the cast. The server sends a
`WGPsionicKinesisMomentEvent` when the thing really happens, so a refused cast shows nothing, a Slam or a Throw cuts
straight in from the Lift, and the Crush only gets heavier with each beat that lands. Everyone who can see the body sees
it, in the colour and with no name; how long a Crush has left is still only the victim's to know. A Grip or a Lift lasts
as long as its component, so somebody walking in sees it too. With Reduced Motion each is one held picture. The rest
of the room still goes silent as a power lands: its own sound is what is left in the silence (`WGPsionicTellSystem.Left`).
The existing public hex can carry a discipline mark. Hush closes, Null breaks the ring, Stasis holds six
points, Fold pairs two openings, Echo sends a second ring and Mend draws a parting shut. Only an existing shimmer carries a mark.
The message contains a shape only, with no caster or power ID. Reduced Motion holds the geometry still.

A new Kinesis power needs a moment, a clip in `WGPsionicKinesisClip`, and `shimmer: false`, as the pictures replace the
hexes.

### Mend, the kinder powers and the everyday ones

Mend is medical aid that never does a doctor's work (Kiki, 2026-12-24), and each older discipline has a kind power of its own
beside it: Lull (Hush), Rouse (Null), Keep (Stasis), Phantom Hand (Kinesis), Fetch (Fold), Vigil and Echo of the Dead (Echo).
Hush, Null and Stasis have one for every day as well, at depth 2: Throw Voice, Override and Ward.

- **Flesh only.** Everything in Mend refuses a synthetic. Nothing in it closes a wound that nobody has treated, except Quicken,
  which only hurries what a body does by itself and takes the food and water for it.
- **It uses Wolfmed's own rules**, through small public methods there: the analyzer's live report (`ScanFrom`), a bleed held on one
  part (`WolfmedBleedHeldComponent` may sit on a part), pain suppression, the reagents' wound mend, organ recovery and toxin
  clearing. Change a number in Wolfmed and Mend follows.
- **Harbour** takes `Dead` out of a body's allowed states (`MobStateSystem.SetCanDie`) while it is near, and stops the brain's
  clock. When it closes, whoever is owed a death by then has it. Gibbing and burning to ash wait too.
- **Held powers** (Staunch, Phantom Hand, Vigil) go through `WGPsionicFocusSystem` with `toggles`: the button stays lit and using it
  again lets go.
- **Asking.** Lull and Vigil ask the other player first (`WGPsionicAskSystem`): a small window, half a minute to answer, and two
  minutes before the same Esper may ask again after a no. A no gives the Focus back.
- **Throw Voice** puts a speaker nobody sees where the voice went (`WGPsionicVoiceSystem`), and `ChatSystem.ThrownVoice.cs` says
  the words there under the psion's own name, or their mask's. Whispers, headsets, emotes and signing stay with the body.
- **Override** works a door, a switch or a console as the psion's own hand would, with their own access, and leaves no prints.
  `SharedWGPsionicOverrideSystem` answers the range check, so a console's window stays open for as long as they can see it. The power's
  `consoles` list in `Powers/machines.yml` says what counts as one. What a console hands over stays there until somebody fetches it.
- **Ward** fills the narrower way across an opening with panes that are airtight and nothing else. It needs something airtight at
  both ends and floor under every tile.

### The Lantern anchor

The ASF's own Lattice anchor, for the middle of Lantern Post, in `Lantern/` and
`Resources/Prototypes/_WG/Psionics/Lantern`. It draws no power: Espers hold it.

- **It stands in one place only** (Kiki, 2026-12-24). A mapper sets down `WGAsfLanternAnchorSite` where the footing goes, with
  room for the six seals the marker shows. Players never see it. `WGLanternSiteSystem` offers the research discipline
  `WGAsfLantern` to the ASF research server on that grid, and to no other server. Once `WGAsfLanternAnchor` is known there
  (60,000; needs the wetsuits and universal materials T3), the footing draws itself on the floor in light and can be built.
  It can't be moved, and there is no flatpack. If the anchor is ever destroyed its footing lies bare again.
- **To try it without a map,** spawn the site on a grid and either unlock the research on a server there or turn its
  `needsResearch` off with View Variables.
- Four stages, one sprite each: 50 steel, 30 plasteel, 10 gold and 10 exotic matter, weld: foundation; 15 steel and 10
  plasteel, weld: frame; 10 MV cable and 6 exotic matter, screw: resonator; 5 plasteel and 5 gold, pulse with a multitool:
  the anchor. Each step reverses and refunds.
- Every stage projects six seals round it (faint marks until it is finished). An Esper standing Still on a seal holds
  it in their colour. A replacement has five seconds to take over. Taking a new seal on that anchor
  immediately releases the same Esper's old claim. Three different Espers must contribute to wake it.
- Three held seals wake it; four, five and six spin its ring and widen it. It holds a local well of 0.3, 0.35, 0.4
  and 0.5 and wards 60, 90, 120 and 150 m against corruption. Through the Unstringing it holds on like a mobile
  relay (`WGLatticeAnchorComponent.Haven`), its grid's bulbs are spared, and its crystal burns faster as a relay's
  power draw climbs (doubling every 10 minutes).
- Any fault drops it and fractures its crystal while someone holds: research (no powered server on its grid that
  knows the tech), supply (its crystal is spent: feed it exotic matter, 20 minutes a shard, 6 at most) or engineering
  (150 damage, weld it back; unbolted; or its grid moving faster than 1 m/s).
- Seals follow Kiki's garden layout (2026-12-21): east and west level with the footing, the corner seals two and a
  half tiles above and below it. Today's Lantern Post has no room for all six round its garden pool, so it has no site: the
  marker is for the new ship.

### What pushing too hard leaves behind

`Strain/`, all from Kiki's list of injuries (2026-12-24). None of it touches how anybody aims.

- **Colour bleed.** Resonance burn runs in from the edges of the Esper's own screen in cracks of colour, further with
  each grade, and grey while they are burnt out. The same veins show at their temples to anyone within three tiles, under a hat
  and not through a whole mask, and in words when they are examined. `wg.psionics.bleed_visual` turns the screen off.
- **Tremor.** A power used through a murmur shakes their hands for 45 s, and through a din for twice that, three minutes at
  most. Each power used while they shake has a 15% chance that Grip lets go, or that the thing in their hand slips, no more than
  once in 20 s and never something held in both hands. Being Still in the quiet, sleep and anything that makes them drowsy settle it
  six times sooner (`wg.psionics.tremor.*`).
- **Ringing ears.** After a capstone the world is half as loud for 75 s, and for less after certain field responses. The
  isolation chamber ends it (`wg.psionics.ringing.seconds`; the player can turn it off with `wg.psionics.ringing_ears`).
- **Not Yet,** a mode of Barrier. Braced, a Barrier that should have broken takes one more hit and breaks after that. It costs nothing
  unless it comes to that. Then the Esper is burnt as badly as anybody can be, and burnt out if they already were.
- **Just once more.** Somebody who can no longer draw at all may still get one thing out. The first time in a burnout that a player's
  character within eight tiles and in sight goes down, or dies, there is a 25% chance (`wg.psionics.last_chance`) of a button
  for them alone: a Barrier for whoever fell, for an Esper who knows Barrier, or a life for a life. A Barrier starts the burnout
  again. It is rolled once and never on the button, so there is nothing to press over and over.
- **A life for a life** (`WGPsionicLifeTradeSystem`). An Esper of power level 3 or more (`wg.psionics.trade.level`) who is beside
  somebody dead has it among their verbs. The dead player is asked first, then the Esper once more. The dead one wakes up
  whole, the Esper dies, and no shock brings that body back. They can still be cloned. Anything that changes before the last yes
  calls it off and costs nobody anything.

### A gift lives in the brain

`Persistence/WGPsionicPathwaysSystem.cs` (Kiki, 2026-12-24). Somebody revived is as they were. A brain moved into another body
takes the gift with it, trained. A clone, or anybody whose player wakes with a brain that never learnt any of it, still knows
every power and has to burn all of them in again, three uses each. In a machine's body it sleeps, whether the body was changed or
the brain was moved: the brain keeps it for the next body that is flesh.

## How it is put together

- `WGPsionicsSystem` owns psions, Holds and the one gate every power passes through (`TryCast`). It asks the Noise
  module how loud a place is and the Lattice how strong the field is there.
- A power is data: a `wgPsionicPower` prototype naming its cost, who can have it and a list of effects
  (`WGPsionicEffect`, server only), plus the action entity that performs it. A ship-scale power names a safe variant,
  which the psion carries in its place while the ship-scale switch is off.
- One folder per part: `Hush/`, `Machines/` (the discipline called Null), `Stasis/`, `Kinesis/`, `Fold/`, `Echo/`,
  `Undertow/` (Look, Sink and the Deep), `Undercurrent/`, `Keystones/`, `Strain/`, `Counters/`, `Wheel/` and `Anomaly/`.
- `Response/` handles exposure, automatic effects and the storyteller panel.
- `Progression/` is growth: experience, the shrines set adrift in every sector with a Lattice, and their trials.
  `Ways/` is the ways in. `Persistence/` keeps a psion with their character (table `wolfgate_psion`, migration
  `WolfgatePsions`).
- `Hooks/` holds every call into systems the module doesn't own (bodies, chat, ships), so an upstream change breaks
  one file.
- The client shows the tell: sound drops out round a power as it lands (`WGPsionicTellSystem`), through the Noise
  module's `WGMasterGainSystem`.

## Credits

Nothing is ported. The build learned from these and copies none of them ("by date" is the cutoff in `LEGAL.md`):

| Learned from | For | Source | Licence |
|---|---|---|---|
| `_Starlight/NullSpace` | Sink | Starlight, via HardLight | Starlight License |
| `_Goobstation/ChronoLegionnaire` | Hold | Goob Station | MIT or AGPL-3.0, by date |
| `_Mono/BlackFlash`, `_Mono/PersonalShield` | Catch, Barrier, Stop | Monolith | MIT or AGPL-3.0, by date |
| `_White/Overlays/ThermalVisionOverlay` | Read | White Dream | MIT or AGPL-3.0, by date |
| Magic (`VoidApplause`, Animate), `Guardian` | Entangle, the Angler | Space Wizards (upstream) | MIT or AGPL-3.0, by date |
| `_RMC14` gun prediction | Catch and Stop | RMC-14 | AGPL-3.0-or-later |
| Lattice Silence, WolfChem drug audio, ModKinesis, ShipShields, Zaslon, Kagemusha's flood fill | Many | Wolfgate | AGPL-3.0 |

The Relay field gear and current interface icons are original work directed by
Oriana Faeryline with OpenAI Codex (CC-BY-SA-3.0, source in ASF-Handler-R1/Source). The older
`gen_icons.py` generates the previous icon set. Regenerating those sheets in place replaces this art.
Most of the original module's art is drawn by the generators in `Tools/_WG/Psionics`
(`gen_icons.py`, `gen_shrine_afloat.py`, `gen_deep.py`, `gen_anomaly.py`, `gen_ways.py`, `gen_angler.py`,
`gen_silence_code.py`), and its shaders are written for it. The Esper lab is the exception: its equipment, room kit and
instruments were drawn by OpenAI Codex (Astra) for Kiki, and the reservoir, heat cell, relay pads, coil, cradles and
scan record by Claude with `Tools/_WG/Psionics/Lab` (credits in each `meta.json` and in `LAB.md`). The Esper
wetsuits, the Manifest forms and their first code, and the Lantern anchor and seal sprites were made with OpenAI Codex
(Astra) to Kiki's direction (Lantern Anchor design by Kiki), CC-BY-SA-3.0 proposed in each `meta.json`; the Lantern
anchor's code is Claude's, and so are the wetsuits' gloves and boots and the Astral suit, over the graphite cut of the Current. The Kinesis effects and their sounds are original
work by Dot (OpenAI Codex) for Kiki, 2026, CC-BY-SA-3.0, with Claude's code. The cracks of the colour bleed are Dot's too, and
the ringing is made by `Tools/_WG/Psionics/gen_ringing.py`. The other sounds are upstream's, apart from
Dread's heartbeat, which is the Remade module's (`Resources/Audio/_WG/Remade/dread`, credited there).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Psionics/Academy/HealthAnalyzerSystem.Esper.cs`](Academy/HealthAnalyzerSystem.Esper.cs)
- [`Content.Server/_WG/Psionics/Academy/ServerDbBase.EsperFile.cs`](Academy/ServerDbBase.EsperFile.cs)
- [`Content.Server/_WG/Psionics/Academy/ServerDbManager.EsperFile.cs`](Academy/ServerDbManager.EsperFile.cs)
- [`Content.Server/_WG/Psionics/Academy/WGEsperCertificateSystem.cs`](Academy/WGEsperCertificateSystem.cs)
- [`Content.Server/_WG/Psionics/Academy/WGEsperFile.cs`](Academy/WGEsperFile.cs)
- [`Content.Server/_WG/Psionics/Academy/WGEsperFileCommand.cs`](Academy/WGEsperFileCommand.cs)
- [`Content.Server/_WG/Psionics/Academy/WGEsperRegisterSystem.cs`](Academy/WGEsperRegisterSystem.cs)
- [`Content.Server/_WG/Psionics/Academy/WGEsperRegisterSystem.Persistence.cs`](Academy/WGEsperRegisterSystem.Persistence.cs)
- [`Content.Server/_WG/Psionics/Afloat/WGPsionicAfloatSystem.cs`](Afloat/WGPsionicAfloatSystem.cs)
- [`Content.Server/_WG/Psionics/Anomaly/WGFieldAnomalyCommand.cs`](Anomaly/WGFieldAnomalyCommand.cs)
- [`Content.Server/_WG/Psionics/Anomaly/WGFieldAnomalySystem.cs`](Anomaly/WGFieldAnomalySystem.cs)
- [`Content.Server/_WG/Psionics/Anomaly/WGFieldAnomalySystem.Shrines.cs`](Anomaly/WGFieldAnomalySystem.Shrines.cs)
- [`Content.Server/_WG/Psionics/Clothing/VendingMachineSystem.Astral.cs`](Clothing/VendingMachineSystem.Astral.cs)
- [`Content.Server/_WG/Psionics/Clothing/WGEsperClothingSystem.cs`](Clothing/WGEsperClothingSystem.cs)
- [`Content.Server/_WG/Psionics/Commands/WGEsperLabRoomCommand.cs`](Commands/WGEsperLabRoomCommand.cs)
- [`Content.Server/_WG/Psionics/Commands/WGFieldResponsePanelCommand.cs`](Commands/WGFieldResponsePanelCommand.cs)
- [`Content.Server/_WG/Psionics/Commands/WGFloorCommand.cs`](Commands/WGFloorCommand.cs)
- [`Content.Server/_WG/Psionics/Commands/WGPsionCommand.cs`](Commands/WGPsionCommand.cs)
- [`Content.Server/_WG/Psionics/Counters/WGPsionicCounterComponents.cs`](Counters/WGPsionicCounterComponents.cs)
- [`Content.Server/_WG/Psionics/Counters/WGPsionicCountersSystem.cs`](Counters/WGPsionicCountersSystem.cs)
- [`Content.Server/_WG/Psionics/Counters/WGSuppressionCollarSystem.cs`](Counters/WGSuppressionCollarSystem.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicAnglerSystem.cs`](Echo/WGPsionicAnglerSystem.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicDreadSystem.cs`](Echo/WGPsionicDreadSystem.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicEchoEffects.cs`](Echo/WGPsionicEchoEffects.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicLastWordsSystem.cs`](Echo/WGPsionicLastWordsSystem.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicReadSystem.cs`](Echo/WGPsionicReadSystem.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicReadSystem.Mark.cs`](Echo/WGPsionicReadSystem.Mark.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicUnobservedSystem.cs`](Echo/WGPsionicUnobservedSystem.cs)
- [`Content.Server/_WG/Psionics/Echo/WGPsionicVigilSystem.cs`](Echo/WGPsionicVigilSystem.cs)
- [`Content.Server/_WG/Psionics/Effects/WGPsionicCoreEffects.cs`](Effects/WGPsionicCoreEffects.cs)
- [`Content.Server/_WG/Psionics/Focus/WGPsionicFocusComponent.cs`](Focus/WGPsionicFocusComponent.cs)
- [`Content.Server/_WG/Psionics/Focus/WGPsionicFocusSystem.cs`](Focus/WGPsionicFocusSystem.cs)
- [`Content.Server/_WG/Psionics/Fold/WGPsionicFoldEffects.cs`](Fold/WGPsionicFoldEffects.cs)
- [`Content.Server/_WG/Psionics/Fold/WGPsionicFoldSystem.cs`](Fold/WGPsionicFoldSystem.cs)
- [`Content.Server/_WG/Psionics/Fold/WGPsionicFoldSystem.Fetch.cs`](Fold/WGPsionicFoldSystem.Fetch.cs)
- [`Content.Server/_WG/Psionics/Heat/WGPsionicHeatSystem.cs`](Heat/WGPsionicHeatSystem.cs)
- [`Content.Server/_WG/Psionics/Hooks/WGPsionicBodyHooks.cs`](Hooks/WGPsionicBodyHooks.cs)
- [`Content.Server/_WG/Psionics/Hooks/WGPsionicChatHooks.cs`](Hooks/WGPsionicChatHooks.cs)
- [`Content.Server/_WG/Psionics/Hooks/WGPsionicShipHooks.cs`](Hooks/WGPsionicShipHooks.cs)
- [`Content.Server/_WG/Psionics/Hush/ChatSystem.ThrownVoice.cs`](Hush/ChatSystem.ThrownVoice.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicHushedComponent.cs`](Hush/WGPsionicHushedComponent.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicHushEffects.cs`](Hush/WGPsionicHushEffects.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicHushSystem.cs`](Hush/WGPsionicHushSystem.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicLulledComponent.cs`](Hush/WGPsionicLulledComponent.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicLullSystem.cs`](Hush/WGPsionicLullSystem.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicSeveranceSystem.cs`](Hush/WGPsionicSeveranceSystem.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicSeveredComponent.cs`](Hush/WGPsionicSeveredComponent.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicSilenceSystem.cs`](Hush/WGPsionicSilenceSystem.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicStolenVoiceComponent.cs`](Hush/WGPsionicStolenVoiceComponent.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicStolenVoiceSystem.cs`](Hush/WGPsionicStolenVoiceSystem.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicThrownVoiceComponents.cs`](Hush/WGPsionicThrownVoiceComponents.cs)
- [`Content.Server/_WG/Psionics/Hush/WGPsionicVoiceSystem.cs`](Hush/WGPsionicVoiceSystem.cs)
- [`Content.Server/_WG/Psionics/Keystones/WGPsionicCelestialEffects.cs`](Keystones/WGPsionicCelestialEffects.cs)
- [`Content.Server/_WG/Psionics/Keystones/WGPsionicCelestialSystem.cs`](Keystones/WGPsionicCelestialSystem.cs)
- [`Content.Server/_WG/Psionics/Keystones/WGPsionicKeystoneEffects.cs`](Keystones/WGPsionicKeystoneEffects.cs)
- [`Content.Server/_WG/Psionics/Keystones/WGPsionicLanceSystem.cs`](Keystones/WGPsionicLanceSystem.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicFlungComponent.cs`](Kinesis/WGPsionicFlungComponent.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicGripController.cs`](Kinesis/WGPsionicGripController.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicKinesisEffects.cs`](Kinesis/WGPsionicKinesisEffects.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicKinesisSystem.cs`](Kinesis/WGPsionicKinesisSystem.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicKinesisSystem.Grip.cs`](Kinesis/WGPsionicKinesisSystem.Grip.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicKinesisSystem.Moments.cs`](Kinesis/WGPsionicKinesisSystem.Moments.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicPhantomLimbSystem.cs`](Kinesis/WGPsionicPhantomLimbSystem.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicSlammingComponent.cs`](Kinesis/WGPsionicSlammingComponent.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicSurgeSystem.cs`](Kinesis/WGPsionicSurgeSystem.cs)
- [`Content.Server/_WG/Psionics/Kinesis/WGPsionicYankedComponent.cs`](Kinesis/WGPsionicYankedComponent.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperInterferenceSystem.cs`](Lab/WGEsperInterferenceSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabCatSystem.cs`](Lab/WGEsperLabCatSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabComponents.cs`](Lab/WGEsperLabComponents.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabControlComponents.cs`](Lab/WGEsperLabControlComponents.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabControlSystem.cs`](Lab/WGEsperLabControlSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabControlSystem.Register.cs`](Lab/WGEsperLabControlSystem.Register.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabControlSystem.Trials.cs`](Lab/WGEsperLabControlSystem.Trials.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabRoomKit.cs`](Lab/WGEsperLabRoomKit.cs)
- [`Content.Server/_WG/Psionics/Lab/WGEsperLabSystem.cs`](Lab/WGEsperLabSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGFieldRehearsal.cs`](Lab/WGFieldRehearsal.cs)
- [`Content.Server/_WG/Psionics/Lab/WGLivingFloorSystem.cs`](Lab/WGLivingFloorSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGLivingFloorSystem.Visitor.cs`](Lab/WGLivingFloorSystem.Visitor.cs)
- [`Content.Server/_WG/Psionics/Lab/WGMeditationChamberSystem.cs`](Lab/WGMeditationChamberSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGMindScannerSystem.cs`](Lab/WGMindScannerSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGPatientMonitorSystem.cs`](Lab/WGPatientMonitorSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGRelayMonitorSystem.cs`](Lab/WGRelayMonitorSystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGRelaySystem.cs`](Lab/WGRelaySystem.cs)
- [`Content.Server/_WG/Psionics/Lab/WGSuperpositionCradleSystem.cs`](Lab/WGSuperpositionCradleSystem.cs)
- [`Content.Server/_WG/Psionics/Lantern/ResearchSystem.Lantern.cs`](Lantern/ResearchSystem.Lantern.cs)
- [`Content.Server/_WG/Psionics/Lantern/WGLanternAnchorSystem.cs`](Lantern/WGLanternAnchorSystem.cs)
- [`Content.Server/_WG/Psionics/Lantern/WGLanternComponents.cs`](Lantern/WGLanternComponents.cs)
- [`Content.Server/_WG/Psionics/Lantern/WGLanternSiteSystem.cs`](Lantern/WGLanternSiteSystem.cs)
- [`Content.Server/_WG/Psionics/Machines/WGPsionicAugmentsSystem.cs`](Machines/WGPsionicAugmentsSystem.cs)
- [`Content.Server/_WG/Psionics/Machines/WGPsionicMachinesEffects.cs`](Machines/WGPsionicMachinesEffects.cs)
- [`Content.Server/_WG/Psionics/Machines/WGPsionicMachinesSystem.cs`](Machines/WGPsionicMachinesSystem.cs)
- [`Content.Server/_WG/Psionics/Machines/WGPsionicOverrideSystem.cs`](Machines/WGPsionicOverrideSystem.cs)
- [`Content.Server/_WG/Psionics/Machines/WGPsionicRousedComponent.cs`](Machines/WGPsionicRousedComponent.cs)
- [`Content.Server/_WG/Psionics/Machines/WGPsionicRouseSystem.cs`](Machines/WGPsionicRouseSystem.cs)
- [`Content.Server/_WG/Psionics/Machines/WGPsionicSnuffedComponent.cs`](Machines/WGPsionicSnuffedComponent.cs)
- [`Content.Server/_WG/Psionics/Manifest/WGManifestFormComponent.cs`](Manifest/WGManifestFormComponent.cs)
- [`Content.Server/_WG/Psionics/Manifest/WGManifestSystem.cs`](Manifest/WGManifestSystem.cs)
- [`Content.Server/_WG/Psionics/Manifest/WGPsionicManifest.cs`](Manifest/WGPsionicManifest.cs)
- [`Content.Server/_WG/Psionics/Mend/WGPsionicHarbourSystem.cs`](Mend/WGPsionicHarbourSystem.cs)
- [`Content.Server/_WG/Psionics/Mend/WGPsionicMendComponents.cs`](Mend/WGPsionicMendComponents.cs)
- [`Content.Server/_WG/Psionics/Mend/WGPsionicMendEffects.cs`](Mend/WGPsionicMendEffects.cs)
- [`Content.Server/_WG/Psionics/Mend/WGPsionicMendSystem.cs`](Mend/WGPsionicMendSystem.cs)
- [`Content.Server/_WG/Psionics/Mend/WGPsionicQuickenSystem.cs`](Mend/WGPsionicQuickenSystem.cs)
- [`Content.Server/_WG/Psionics/Mend/WGPsionicSoundingSystem.cs`](Mend/WGPsionicSoundingSystem.cs)
- [`Content.Server/_WG/Psionics/Mend/WGPsionicStaunchSystem.cs`](Mend/WGPsionicStaunchSystem.cs)
- [`Content.Server/_WG/Psionics/Pair/WGPsionicPairSystem.cs`](Pair/WGPsionicPairSystem.cs)
- [`Content.Server/_WG/Psionics/Perception/WGEsperBenchSystem.cs`](Perception/WGEsperBenchSystem.cs)
- [`Content.Server/_WG/Psionics/Perception/WGFieldPerceptionSystem.cs`](Perception/WGFieldPerceptionSystem.cs)
- [`Content.Server/_WG/Psionics/Perception/WGFieldSignatureSystem.cs`](Perception/WGFieldSignatureSystem.cs)
- [`Content.Server/_WG/Psionics/Persistence/ServerDbBase.Psionics.cs`](Persistence/ServerDbBase.Psionics.cs)
- [`Content.Server/_WG/Psionics/Persistence/ServerDbManager.Psionics.cs`](Persistence/ServerDbManager.Psionics.cs)
- [`Content.Server/_WG/Psionics/Persistence/WGPsionicCharacterComponent.cs`](Persistence/WGPsionicCharacterComponent.cs)
- [`Content.Server/_WG/Psionics/Persistence/WGPsionicPathwaysComponents.cs`](Persistence/WGPsionicPathwaysComponents.cs)
- [`Content.Server/_WG/Psionics/Persistence/WGPsionicPathwaysSystem.cs`](Persistence/WGPsionicPathwaysSystem.cs)
- [`Content.Server/_WG/Psionics/Persistence/WGPsionicPersistenceCVars.cs`](Persistence/WGPsionicPersistenceCVars.cs)
- [`Content.Server/_WG/Psionics/Persistence/WGPsionicPersistenceSystem.cs`](Persistence/WGPsionicPersistenceSystem.cs)
- [`Content.Server/_WG/Psionics/Progression/WGAstralPinSystem.cs`](Progression/WGAstralPinSystem.cs)
- [`Content.Server/_WG/Psionics/Progression/WGCoherencySystem.cs`](Progression/WGCoherencySystem.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicCompanySystem.cs`](Progression/WGPsionicCompanySystem.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicPracticeSystem.cs`](Progression/WGPsionicPracticeSystem.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicProgressionSystem.cs`](Progression/WGPsionicProgressionSystem.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicShrineSystem.cs`](Progression/WGPsionicShrineSystem.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicShrineSystem.Paths.cs`](Progression/WGPsionicShrineSystem.Paths.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicShrineSystem.Shadow.cs`](Progression/WGPsionicShrineSystem.Shadow.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicShrineSystem.Water.cs`](Progression/WGPsionicShrineSystem.Water.cs)
- [`Content.Server/_WG/Psionics/Progression/WGPsionicTrialEuis.cs`](Progression/WGPsionicTrialEuis.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldExposureComponent.cs`](Response/WGFieldExposureComponent.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldResponseEui.cs`](Response/WGFieldResponseEui.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldResponseOfferEui.cs`](Response/WGFieldResponseOfferEui.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldResponseSystem.cs`](Response/WGFieldResponseSystem.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldResponseSystem.Escalation.cs`](Response/WGFieldResponseSystem.Escalation.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldResponseSystem.Intervention.cs`](Response/WGFieldResponseSystem.Intervention.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldResponseSystem.Panel.cs`](Response/WGFieldResponseSystem.Panel.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldResponseSystem.Voice.cs`](Response/WGFieldResponseSystem.Voice.cs)
- [`Content.Server/_WG/Psionics/Response/WGFieldStorySystem.cs`](Response/WGFieldStorySystem.cs)
- [`Content.Server/_WG/Psionics/Stasis/WGPsionicKeepSystem.cs`](Stasis/WGPsionicKeepSystem.cs)
- [`Content.Server/_WG/Psionics/Stasis/WGPsionicKeptComponent.cs`](Stasis/WGPsionicKeptComponent.cs)
- [`Content.Server/_WG/Psionics/Stasis/WGPsionicStasisEffects.cs`](Stasis/WGPsionicStasisEffects.cs)
- [`Content.Server/_WG/Psionics/Stasis/WGPsionicStasisSystem.cs`](Stasis/WGPsionicStasisSystem.cs)
- [`Content.Server/_WG/Psionics/Stasis/WGPsionicWardSystem.cs`](Stasis/WGPsionicWardSystem.cs)
- [`Content.Server/_WG/Psionics/Strain/WGPsionicLastChanceComponent.cs`](Strain/WGPsionicLastChanceComponent.cs)
- [`Content.Server/_WG/Psionics/Strain/WGPsionicLastChanceSystem.cs`](Strain/WGPsionicLastChanceSystem.cs)
- [`Content.Server/_WG/Psionics/Strain/WGPsionicLifeTradeSystem.cs`](Strain/WGPsionicLifeTradeSystem.cs)
- [`Content.Server/_WG/Psionics/Strain/WGPsionicStrainSystem.cs`](Strain/WGPsionicStrainSystem.cs)
- [`Content.Server/_WG/Psionics/Strain/WGPsionicTradeEui.cs`](Strain/WGPsionicTradeEui.cs)
- [`Content.Server/_WG/Psionics/Strain/WGPsionicTremorComponent.cs`](Strain/WGPsionicTremorComponent.cs)
- [`Content.Server/_WG/Psionics/Travel/WGPsionicTravelSystem.cs`](Travel/WGPsionicTravelSystem.cs)
- [`Content.Server/_WG/Psionics/Undercurrent/WGUndercurrentComponents.cs`](Undercurrent/WGUndercurrentComponents.cs)
- [`Content.Server/_WG/Psionics/Undercurrent/WGUndercurrentEffects.cs`](Undercurrent/WGUndercurrentEffects.cs)
- [`Content.Server/_WG/Psionics/Undercurrent/WGUndercurrentEuis.cs`](Undercurrent/WGUndercurrentEuis.cs)
- [`Content.Server/_WG/Psionics/Undercurrent/WGUndercurrentSystem.cs`](Undercurrent/WGUndercurrentSystem.cs)
- [`Content.Server/_WG/Psionics/Undertow/WGPsionicDeepSystem.cs`](Undertow/WGPsionicDeepSystem.cs)
- [`Content.Server/_WG/Psionics/Undertow/WGPsionicUndertowEffects.cs`](Undertow/WGPsionicUndertowEffects.cs)
- [`Content.Server/_WG/Psionics/Undertow/WGPsionicUndertowSystem.cs`](Undertow/WGPsionicUndertowSystem.cs)
- [`Content.Server/_WG/Psionics/Ways/WGPsionicWaysSystem.cs`](Ways/WGPsionicWaysSystem.cs)
- [`Content.Server/_WG/Psionics/WGPsionicAskSystem.cs`](WGPsionicAskSystem.cs)
- [`Content.Server/_WG/Psionics/WGPsionicsSystem.Cast.cs`](WGPsionicsSystem.Cast.cs)
- [`Content.Server/_WG/Psionics/WGPsionicsSystem.cs`](WGPsionicsSystem.cs)
- [`Content.Server/_WG/Psionics/WGPsionicsSystem.Field.cs`](WGPsionicsSystem.Field.cs)

### Shared

- [`Content.Shared/_WG/Psionics/Academy/WGEsperCertificate.cs`](../../../Content.Shared/_WG/Psionics/Academy/WGEsperCertificate.cs)
- [`Content.Shared/_WG/Psionics/Academy/WGEsperPortrait.cs`](../../../Content.Shared/_WG/Psionics/Academy/WGEsperPortrait.cs)
- [`Content.Shared/_WG/Psionics/Academy/WGEsperRegisterUi.cs`](../../../Content.Shared/_WG/Psionics/Academy/WGEsperRegisterUi.cs)
- [`Content.Shared/_WG/Psionics/Afloat/WGPsionicAfloatComponents.cs`](../../../Content.Shared/_WG/Psionics/Afloat/WGPsionicAfloatComponents.cs)
- [`Content.Shared/_WG/Psionics/Anomaly/WGFieldAnomalyComponent.cs`](../../../Content.Shared/_WG/Psionics/Anomaly/WGFieldAnomalyComponent.cs)
- [`Content.Shared/_WG/Psionics/Anomaly/WGFieldAnomalyCVars.cs`](../../../Content.Shared/_WG/Psionics/Anomaly/WGFieldAnomalyCVars.cs)
- [`Content.Shared/_WG/Psionics/Carried/WGPsionicCarriedSystem.cs`](../../../Content.Shared/_WG/Psionics/Carried/WGPsionicCarriedSystem.cs)
- [`Content.Shared/_WG/Psionics/Clothing/WGAstralOnlyComponent.cs`](../../../Content.Shared/_WG/Psionics/Clothing/WGAstralOnlyComponent.cs)
- [`Content.Shared/_WG/Psionics/Clothing/WGEsperWetsuitComponent.cs`](../../../Content.Shared/_WG/Psionics/Clothing/WGEsperWetsuitComponent.cs)
- [`Content.Shared/_WG/Psionics/Clothing/WGEsperWetsuitSystem.cs`](../../../Content.Shared/_WG/Psionics/Clothing/WGEsperWetsuitSystem.cs)
- [`Content.Shared/_WG/Psionics/Clothing/WGTakesEsperLightComponent.cs`](../../../Content.Shared/_WG/Psionics/Clothing/WGTakesEsperLightComponent.cs)
- [`Content.Shared/_WG/Psionics/Counters/SharedWGSuppressionCollarSystem.cs`](../../../Content.Shared/_WG/Psionics/Counters/SharedWGSuppressionCollarSystem.cs)
- [`Content.Shared/_WG/Psionics/Counters/WGPsionicDull.cs`](../../../Content.Shared/_WG/Psionics/Counters/WGPsionicDull.cs)
- [`Content.Shared/_WG/Psionics/Counters/WGPsionicForcedUpEvent.cs`](../../../Content.Shared/_WG/Psionics/Counters/WGPsionicForcedUpEvent.cs)
- [`Content.Shared/_WG/Psionics/Counters/WGSuppressionCollarComponents.cs`](../../../Content.Shared/_WG/Psionics/Counters/WGSuppressionCollarComponents.cs)
- [`Content.Shared/_WG/Psionics/Echo/WGPsionicDreadAimSystem.cs`](../../../Content.Shared/_WG/Psionics/Echo/WGPsionicDreadAimSystem.cs)
- [`Content.Shared/_WG/Psionics/Echo/WGPsionicEchoComponents.cs`](../../../Content.Shared/_WG/Psionics/Echo/WGPsionicEchoComponents.cs)
- [`Content.Shared/_WG/Psionics/Echo/WGPsionicLastWordsMarkComponent.cs`](../../../Content.Shared/_WG/Psionics/Echo/WGPsionicLastWordsMarkComponent.cs)
- [`Content.Shared/_WG/Psionics/Echo/WGPsionicVigilComponents.cs`](../../../Content.Shared/_WG/Psionics/Echo/WGPsionicVigilComponents.cs)
- [`Content.Shared/_WG/Psionics/Fold/WGPsionicFoldComponents.cs`](../../../Content.Shared/_WG/Psionics/Fold/WGPsionicFoldComponents.cs)
- [`Content.Shared/_WG/Psionics/Heat/WGPsionicHeat.cs`](../../../Content.Shared/_WG/Psionics/Heat/WGPsionicHeat.cs)
- [`Content.Shared/_WG/Psionics/Hush/WGPsionicSilenceComponent.cs`](../../../Content.Shared/_WG/Psionics/Hush/WGPsionicSilenceComponent.cs)
- [`Content.Shared/_WG/Psionics/Hush/WGPsionicSilencedComponent.cs`](../../../Content.Shared/_WG/Psionics/Hush/WGPsionicSilencedComponent.cs)
- [`Content.Shared/_WG/Psionics/Hush/WGPsionicSilencedSystem.cs`](../../../Content.Shared/_WG/Psionics/Hush/WGPsionicSilencedSystem.cs)
- [`Content.Shared/_WG/Psionics/Keystones/WGPsionicCelestialComponent.cs`](../../../Content.Shared/_WG/Psionics/Keystones/WGPsionicCelestialComponent.cs)
- [`Content.Shared/_WG/Psionics/Keystones/WGPsionicLanceBeamComponent.cs`](../../../Content.Shared/_WG/Psionics/Keystones/WGPsionicLanceBeamComponent.cs)
- [`Content.Shared/_WG/Psionics/Kinesis/WGPsionicKinesisComponents.cs`](../../../Content.Shared/_WG/Psionics/Kinesis/WGPsionicKinesisComponents.cs)
- [`Content.Shared/_WG/Psionics/Kinesis/WGPsionicKinesisMoment.cs`](../../../Content.Shared/_WG/Psionics/Kinesis/WGPsionicKinesisMoment.cs)
- [`Content.Shared/_WG/Psionics/Kinesis/WGPsionicLiftedSystem.cs`](../../../Content.Shared/_WG/Psionics/Kinesis/WGPsionicLiftedSystem.cs)
- [`Content.Shared/_WG/Psionics/Kinesis/WGPsionicPhantomLimbComponent.cs`](../../../Content.Shared/_WG/Psionics/Kinesis/WGPsionicPhantomLimbComponent.cs)
- [`Content.Shared/_WG/Psionics/Kinesis/WGPsionicSurgeComponent.cs`](../../../Content.Shared/_WG/Psionics/Kinesis/WGPsionicSurgeComponent.cs)
- [`Content.Shared/_WG/Psionics/Lab/SharedWGMeditationChamberSystem.cs`](../../../Content.Shared/_WG/Psionics/Lab/SharedWGMeditationChamberSystem.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGEsperInterference.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGEsperInterference.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGEsperLabCatComponent.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGEsperLabCatComponent.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGEsperLabControlUi.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGEsperLabControlUi.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGEsperLabControlVisualsComponents.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGEsperLabControlVisualsComponents.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGEsperLabVisuals.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGEsperLabVisuals.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGLivingFloor.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGLivingFloor.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGLivingTilePrototype.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGLivingTilePrototype.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGMeditationChamberComponent.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGMeditationChamberComponent.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGPatientMonitorUi.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGPatientMonitorUi.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGPatientReading.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGPatientReading.cs)
- [`Content.Shared/_WG/Psionics/Lab/WGRelayUi.cs`](../../../Content.Shared/_WG/Psionics/Lab/WGRelayUi.cs)
- [`Content.Shared/_WG/Psionics/Lantern/WGLanternVisuals.cs`](../../../Content.Shared/_WG/Psionics/Lantern/WGLanternVisuals.cs)
- [`Content.Shared/_WG/Psionics/Machines/SharedWGPsionicOverrideSystem.cs`](../../../Content.Shared/_WG/Psionics/Machines/SharedWGPsionicOverrideSystem.cs)
- [`Content.Shared/_WG/Psionics/Machines/WGPsionicJammedComponent.cs`](../../../Content.Shared/_WG/Psionics/Machines/WGPsionicJammedComponent.cs)
- [`Content.Shared/_WG/Psionics/Machines/WGPsionicJamSystem.cs`](../../../Content.Shared/_WG/Psionics/Machines/WGPsionicJamSystem.cs)
- [`Content.Shared/_WG/Psionics/Machines/WGPsionicOverridingComponent.cs`](../../../Content.Shared/_WG/Psionics/Machines/WGPsionicOverridingComponent.cs)
- [`Content.Shared/_WG/Psionics/Mend/MobStateSystem.Harbour.cs`](../../../Content.Shared/_WG/Psionics/Mend/MobStateSystem.Harbour.cs)
- [`Content.Shared/_WG/Psionics/Mend/WGPsionicHarbourComponent.cs`](../../../Content.Shared/_WG/Psionics/Mend/WGPsionicHarbourComponent.cs)
- [`Content.Shared/_WG/Psionics/Pair/WGPsionicPairedComponent.cs`](../../../Content.Shared/_WG/Psionics/Pair/WGPsionicPairedComponent.cs)
- [`Content.Shared/_WG/Psionics/Perception/WGFieldSignature.cs`](../../../Content.Shared/_WG/Psionics/Perception/WGFieldSignature.cs)
- [`Content.Shared/_WG/Psionics/Perception/WGPerception.cs`](../../../Content.Shared/_WG/Psionics/Perception/WGPerception.cs)
- [`Content.Shared/_WG/Psionics/Progression/WGCoherency.cs`](../../../Content.Shared/_WG/Psionics/Progression/WGCoherency.cs)
- [`Content.Shared/_WG/Psionics/Progression/WGPsionicAwakening.cs`](../../../Content.Shared/_WG/Psionics/Progression/WGPsionicAwakening.cs)
- [`Content.Shared/_WG/Psionics/Progression/WGPsionicPractice.cs`](../../../Content.Shared/_WG/Psionics/Progression/WGPsionicPractice.cs)
- [`Content.Shared/_WG/Psionics/Progression/WGPsionicRelicPuzzle.cs`](../../../Content.Shared/_WG/Psionics/Progression/WGPsionicRelicPuzzle.cs)
- [`Content.Shared/_WG/Psionics/Progression/WGPsionicShrineComponent.cs`](../../../Content.Shared/_WG/Psionics/Progression/WGPsionicShrineComponent.cs)
- [`Content.Shared/_WG/Psionics/Progression/WGPsionicShrineWaterSystem.cs`](../../../Content.Shared/_WG/Psionics/Progression/WGPsionicShrineWaterSystem.cs)
- [`Content.Shared/_WG/Psionics/Progression/WGPsionicTrialTypes.cs`](../../../Content.Shared/_WG/Psionics/Progression/WGPsionicTrialTypes.cs)
- [`Content.Shared/_WG/Psionics/Response/WGFieldResponseEuiTypes.cs`](../../../Content.Shared/_WG/Psionics/Response/WGFieldResponseEuiTypes.cs)
- [`Content.Shared/_WG/Psionics/Response/WGFieldResponseEvents.cs`](../../../Content.Shared/_WG/Psionics/Response/WGFieldResponseEvents.cs)
- [`Content.Shared/_WG/Psionics/Response/WGSilenceCode.cs`](../../../Content.Shared/_WG/Psionics/Response/WGSilenceCode.cs)
- [`Content.Shared/_WG/Psionics/Stasis/SharedWGPsionicStasisSystem.cs`](../../../Content.Shared/_WG/Psionics/Stasis/SharedWGPsionicStasisSystem.cs)
- [`Content.Shared/_WG/Psionics/Stasis/WGPsionicStasisComponents.cs`](../../../Content.Shared/_WG/Psionics/Stasis/WGPsionicStasisComponents.cs)
- [`Content.Shared/_WG/Psionics/Strain/WGPsionicStrainComponents.cs`](../../../Content.Shared/_WG/Psionics/Strain/WGPsionicStrainComponents.cs)
- [`Content.Shared/_WG/Psionics/Strain/WGPsionicTradeEuiTypes.cs`](../../../Content.Shared/_WG/Psionics/Strain/WGPsionicTradeEuiTypes.cs)
- [`Content.Shared/_WG/Psionics/Undercurrent/WGUndercurrentComponent.cs`](../../../Content.Shared/_WG/Psionics/Undercurrent/WGUndercurrentComponent.cs)
- [`Content.Shared/_WG/Psionics/Undercurrent/WGUndercurrentMessages.cs`](../../../Content.Shared/_WG/Psionics/Undercurrent/WGUndercurrentMessages.cs)
- [`Content.Shared/_WG/Psionics/Undercurrent/WGUndercurrentOptionPrototype.cs`](../../../Content.Shared/_WG/Psionics/Undercurrent/WGUndercurrentOptionPrototype.cs)
- [`Content.Shared/_WG/Psionics/Undertow/WGPsionicIntangibleSystem.cs`](../../../Content.Shared/_WG/Psionics/Undertow/WGPsionicIntangibleSystem.cs)
- [`Content.Shared/_WG/Psionics/Undertow/WGPsionicSunkSystem.cs`](../../../Content.Shared/_WG/Psionics/Undertow/WGPsionicSunkSystem.cs)
- [`Content.Shared/_WG/Psionics/Undertow/WGPsionicUndertowComponents.cs`](../../../Content.Shared/_WG/Psionics/Undertow/WGPsionicUndertowComponents.cs)
- [`Content.Shared/_WG/Psionics/Undertow/WGPsionicUndertowCVars.cs`](../../../Content.Shared/_WG/Psionics/Undertow/WGPsionicUndertowCVars.cs)
- [`Content.Shared/_WG/Psionics/Undertow/WGPsionicUndertowEvents.cs`](../../../Content.Shared/_WG/Psionics/Undertow/WGPsionicUndertowEvents.cs)
- [`Content.Shared/_WG/Psionics/Ways/WGPsionicWaysComponents.cs`](../../../Content.Shared/_WG/Psionics/Ways/WGPsionicWaysComponents.cs)
- [`Content.Shared/_WG/Psionics/WGPsionComponent.cs`](../../../Content.Shared/_WG/Psionics/WGPsionComponent.cs)
- [`Content.Shared/_WG/Psionics/WGPsionicAskEuiTypes.cs`](../../../Content.Shared/_WG/Psionics/WGPsionicAskEuiTypes.cs)
- [`Content.Shared/_WG/Psionics/WGPsionicEvents.cs`](../../../Content.Shared/_WG/Psionics/WGPsionicEvents.cs)
- [`Content.Shared/_WG/Psionics/WGPsionicPowerPrototype.cs`](../../../Content.Shared/_WG/Psionics/WGPsionicPowerPrototype.cs)
- [`Content.Shared/_WG/Psionics/WGPsionics.cs`](../../../Content.Shared/_WG/Psionics/WGPsionics.cs)
- [`Content.Shared/_WG/Psionics/WGPsionicsCVars.cs`](../../../Content.Shared/_WG/Psionics/WGPsionicsCVars.cs)
- [`Content.Shared/_WG/Psionics/Wheel/WGPsionicWheelKeys.cs`](../../../Content.Shared/_WG/Psionics/Wheel/WGPsionicWheelKeys.cs)

### Client

- [`Content.Client/_WG/Psionics/Academy/WGEsperCertificateBoundUserInterface.cs`](../../../Content.Client/_WG/Psionics/Academy/WGEsperCertificateBoundUserInterface.cs)
- [`Content.Client/_WG/Psionics/Academy/WGEsperCertificateCommand.cs`](../../../Content.Client/_WG/Psionics/Academy/WGEsperCertificateCommand.cs)
- [`Content.Client/_WG/Psionics/Academy/WGEsperCertificateEntry.cs`](../../../Content.Client/_WG/Psionics/Academy/WGEsperCertificateEntry.cs)
- [`Content.Client/_WG/Psionics/Academy/WGEsperCertificatePage.cs`](../../../Content.Client/_WG/Psionics/Academy/WGEsperCertificatePage.cs)
- [`Content.Client/_WG/Psionics/Academy/WGEsperCertificateWindow.cs`](../../../Content.Client/_WG/Psionics/Academy/WGEsperCertificateWindow.cs)
- [`Content.Client/_WG/Psionics/Academy/WGEsperRegisterPage.cs`](../../../Content.Client/_WG/Psionics/Academy/WGEsperRegisterPage.cs)
- [`Content.Client/_WG/Psionics/Academy/WGEsperScanRow.cs`](../../../Content.Client/_WG/Psionics/Academy/WGEsperScanRow.cs)
- [`Content.Client/_WG/Psionics/Afloat/WGPsionicAfloatVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Afloat/WGPsionicAfloatVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Afloat/WGPsionicFloatingHandsSystem.cs`](../../../Content.Client/_WG/Psionics/Afloat/WGPsionicFloatingHandsSystem.cs)
- [`Content.Client/_WG/Psionics/Ask/WGPsionicAskEui.cs`](../../../Content.Client/_WG/Psionics/Ask/WGPsionicAskEui.cs)
- [`Content.Client/_WG/Psionics/Ask/WGPsionicAskWindow.xaml`](../../../Content.Client/_WG/Psionics/Ask/WGPsionicAskWindow.xaml)
- [`Content.Client/_WG/Psionics/Ask/WGPsionicAskWindow.xaml.cs`](../../../Content.Client/_WG/Psionics/Ask/WGPsionicAskWindow.xaml.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGAwakeningCommand.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGAwakeningCommand.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGAwakeningOverlay.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGAwakeningOverlay.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGAwakeningRehearsal.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGAwakeningRehearsal.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGAwakeningScene.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGAwakeningScene.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGAwakeningSky.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGAwakeningSky.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGAwakeningSystem.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGAwakeningSystem.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGAwakeningView.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGAwakeningView.cs)
- [`Content.Client/_WG/Psionics/Awakening/WGSceneText.cs`](../../../Content.Client/_WG/Psionics/Awakening/WGSceneText.cs)
- [`Content.Client/_WG/Psionics/Breach/WGPsionicBreachCommand.cs`](../../../Content.Client/_WG/Psionics/Breach/WGPsionicBreachCommand.cs)
- [`Content.Client/_WG/Psionics/Breach/WGPsionicBreachOverlay.cs`](../../../Content.Client/_WG/Psionics/Breach/WGPsionicBreachOverlay.cs)
- [`Content.Client/_WG/Psionics/Breach/WGPsionicBreachSystem.cs`](../../../Content.Client/_WG/Psionics/Breach/WGPsionicBreachSystem.cs)
- [`Content.Client/_WG/Psionics/Clothing/WGEsperWetsuitVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Clothing/WGEsperWetsuitVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Counters/WGCollarControllerBoundUserInterface.cs`](../../../Content.Client/_WG/Psionics/Counters/WGCollarControllerBoundUserInterface.cs)
- [`Content.Client/_WG/Psionics/Counters/WGSuppressionCollarSystem.cs`](../../../Content.Client/_WG/Psionics/Counters/WGSuppressionCollarSystem.cs)
- [`Content.Client/_WG/Psionics/Echo/WGPsionicDreadOverlay.cs`](../../../Content.Client/_WG/Psionics/Echo/WGPsionicDreadOverlay.cs)
- [`Content.Client/_WG/Psionics/Echo/WGPsionicEchoSystem.cs`](../../../Content.Client/_WG/Psionics/Echo/WGPsionicEchoSystem.cs)
- [`Content.Client/_WG/Psionics/Echo/WGPsionicLastWordsViewSystem.cs`](../../../Content.Client/_WG/Psionics/Echo/WGPsionicLastWordsViewSystem.cs)
- [`Content.Client/_WG/Psionics/Echo/WGPsionicReadOverlay.cs`](../../../Content.Client/_WG/Psionics/Echo/WGPsionicReadOverlay.cs)
- [`Content.Client/_WG/Psionics/Echo/WGPsionicVigilOverlay.cs`](../../../Content.Client/_WG/Psionics/Echo/WGPsionicVigilOverlay.cs)
- [`Content.Client/_WG/Psionics/Fold/WGPsionicFoldOverlay.cs`](../../../Content.Client/_WG/Psionics/Fold/WGPsionicFoldOverlay.cs)
- [`Content.Client/_WG/Psionics/Fold/WGPsionicFoldVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Fold/WGPsionicFoldVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Heat/WGPsionicHeatOverlay.cs`](../../../Content.Client/_WG/Psionics/Heat/WGPsionicHeatOverlay.cs)
- [`Content.Client/_WG/Psionics/Heat/WGPsionicHeatVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Heat/WGPsionicHeatVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Hush/WGPsionicSilenceHearingSystem.cs`](../../../Content.Client/_WG/Psionics/Hush/WGPsionicSilenceHearingSystem.cs)
- [`Content.Client/_WG/Psionics/Hush/WGPsionicSilenceOverlay.cs`](../../../Content.Client/_WG/Psionics/Hush/WGPsionicSilenceOverlay.cs)
- [`Content.Client/_WG/Psionics/Keystones/WGPsionicCelestialVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Keystones/WGPsionicCelestialVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Keystones/WGPsionicLanceOverlay.cs`](../../../Content.Client/_WG/Psionics/Keystones/WGPsionicLanceOverlay.cs)
- [`Content.Client/_WG/Psionics/Keystones/WGPsionicLanceVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Keystones/WGPsionicLanceVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicCrushOverlay.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicCrushOverlay.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicGripInputSystem.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicGripInputSystem.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisClip.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisClip.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisMomentOverlay.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisMomentOverlay.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisMomentSystem.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisMomentSystem.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicKinesisVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicPhantomLimbVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicPhantomLimbVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicSurgeOverlay.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicSurgeOverlay.cs)
- [`Content.Client/_WG/Psionics/Kinesis/WGPsionicSurgeVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Kinesis/WGPsionicSurgeVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Lab/WGEsperInterferenceVisualizerSystem.cs`](../../../Content.Client/_WG/Psionics/Lab/WGEsperInterferenceVisualizerSystem.cs)
- [`Content.Client/_WG/Psionics/Lab/WGEsperLabCatVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Lab/WGEsperLabCatVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Lab/WGEsperLabControlBoundUserInterface.cs`](../../../Content.Client/_WG/Psionics/Lab/WGEsperLabControlBoundUserInterface.cs)
- [`Content.Client/_WG/Psionics/Lab/WGEsperLabControlVisualizerSystem.cs`](../../../Content.Client/_WG/Psionics/Lab/WGEsperLabControlVisualizerSystem.cs)
- [`Content.Client/_WG/Psionics/Lab/WGEsperLabControlWindow.cs`](../../../Content.Client/_WG/Psionics/Lab/WGEsperLabControlWindow.cs)
- [`Content.Client/_WG/Psionics/Lab/WGEsperLabPlan.cs`](../../../Content.Client/_WG/Psionics/Lab/WGEsperLabPlan.cs)
- [`Content.Client/_WG/Psionics/Lab/WGKineticBalanceVisualizerSystem.cs`](../../../Content.Client/_WG/Psionics/Lab/WGKineticBalanceVisualizerSystem.cs)
- [`Content.Client/_WG/Psionics/Lab/WGLivingFloorOverlay.cs`](../../../Content.Client/_WG/Psionics/Lab/WGLivingFloorOverlay.cs)
- [`Content.Client/_WG/Psionics/Lab/WGLivingFloorSystem.cs`](../../../Content.Client/_WG/Psionics/Lab/WGLivingFloorSystem.cs)
- [`Content.Client/_WG/Psionics/Lab/WGMeditationChamberSystem.cs`](../../../Content.Client/_WG/Psionics/Lab/WGMeditationChamberSystem.cs)
- [`Content.Client/_WG/Psionics/Lab/WGPatientMonitorBoundUserInterface.cs`](../../../Content.Client/_WG/Psionics/Lab/WGPatientMonitorBoundUserInterface.cs)
- [`Content.Client/_WG/Psionics/Lab/WGPatientMonitorWindow.cs`](../../../Content.Client/_WG/Psionics/Lab/WGPatientMonitorWindow.cs)
- [`Content.Client/_WG/Psionics/Lab/WGPatientPlot.cs`](../../../Content.Client/_WG/Psionics/Lab/WGPatientPlot.cs)
- [`Content.Client/_WG/Psionics/Lab/WGRelayBoundUserInterface.cs`](../../../Content.Client/_WG/Psionics/Lab/WGRelayBoundUserInterface.cs)
- [`Content.Client/_WG/Psionics/Lantern/WGLanternAnchorVisualizerSystem.cs`](../../../Content.Client/_WG/Psionics/Lantern/WGLanternAnchorVisualizerSystem.cs)
- [`Content.Client/_WG/Psionics/Lantern/WGLanternSealVisualizerSystem.cs`](../../../Content.Client/_WG/Psionics/Lantern/WGLanternSealVisualizerSystem.cs)
- [`Content.Client/_WG/Psionics/Machines/WGPsionicOverrideSystem.cs`](../../../Content.Client/_WG/Psionics/Machines/WGPsionicOverrideSystem.cs)
- [`Content.Client/_WG/Psionics/Mend/WGPsionicHarbourOverlay.cs`](../../../Content.Client/_WG/Psionics/Mend/WGPsionicHarbourOverlay.cs)
- [`Content.Client/_WG/Psionics/Mend/WGPsionicHarbourViewSystem.cs`](../../../Content.Client/_WG/Psionics/Mend/WGPsionicHarbourViewSystem.cs)
- [`Content.Client/_WG/Psionics/Mind/WGMindBrush.cs`](../../../Content.Client/_WG/Psionics/Mind/WGMindBrush.cs)
- [`Content.Client/_WG/Psionics/Mind/WGMindCurtain.cs`](../../../Content.Client/_WG/Psionics/Mind/WGMindCurtain.cs)
- [`Content.Client/_WG/Psionics/Mind/WGMindLayout.cs`](../../../Content.Client/_WG/Psionics/Mind/WGMindLayout.cs)
- [`Content.Client/_WG/Psionics/Mind/WGMindParts.cs`](../../../Content.Client/_WG/Psionics/Mind/WGMindParts.cs)
- [`Content.Client/_WG/Psionics/Mind/WGMindState.cs`](../../../Content.Client/_WG/Psionics/Mind/WGMindState.cs)
- [`Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.cs`](../../../Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.cs)
- [`Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.Room.cs`](../../../Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.Room.cs)
- [`Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.Self.cs`](../../../Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.Self.cs)
- [`Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.Under.cs`](../../../Content.Client/_WG/Psionics/Mind/WGPsionicMindOverlay.Under.cs)
- [`Content.Client/_WG/Psionics/Mind/WGPsionicMindSystem.cs`](../../../Content.Client/_WG/Psionics/Mind/WGPsionicMindSystem.cs)
- [`Content.Client/_WG/Psionics/Mind/WGPsionicMindSystem.Words.cs`](../../../Content.Client/_WG/Psionics/Mind/WGPsionicMindSystem.Words.cs)
- [`Content.Client/_WG/Psionics/Mind/WGPsionicMindView.cs`](../../../Content.Client/_WG/Psionics/Mind/WGPsionicMindView.cs)
- [`Content.Client/_WG/Psionics/Pair/WGPsionicPairedVisualsSystem.cs`](../../../Content.Client/_WG/Psionics/Pair/WGPsionicPairedVisualsSystem.cs)
- [`Content.Client/_WG/Psionics/Progression/IWGPsionicPaths.cs`](../../../Content.Client/_WG/Psionics/Progression/IWGPsionicPaths.cs)
- [`Content.Client/_WG/Psionics/Progression/ShuttleNavControl.Shrine.cs`](../../../Content.Client/_WG/Psionics/Progression/ShuttleNavControl.Shrine.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicChoiceWindow.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicChoiceWindow.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicLanternOverlay.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicLanternOverlay.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicLanternSystem.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicLanternSystem.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicPhantomWindow.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicPhantomWindow.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicRelicWindow.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicRelicWindow.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicShrineOverlay.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicShrineOverlay.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicShrineTouchSystem.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicShrineTouchSystem.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicShrineViewSystem.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicShrineViewSystem.cs)
- [`Content.Client/_WG/Psionics/Progression/WGPsionicTrialEuis.cs`](../../../Content.Client/_WG/Psionics/Progression/WGPsionicTrialEuis.cs)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseEui.cs`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseEui.cs)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseOfferEui.cs`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseOfferEui.cs)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseOfferWindow.xaml`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseOfferWindow.xaml)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseOfferWindow.xaml.cs`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseOfferWindow.xaml.cs)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseVisionOverlay.cs`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseVisionOverlay.cs)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseVisionSystem.cs`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseVisionSystem.cs)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseWindow.xaml`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseWindow.xaml)
- [`Content.Client/_WG/Psionics/Response/WGFieldResponseWindow.xaml.cs`](../../../Content.Client/_WG/Psionics/Response/WGFieldResponseWindow.xaml.cs)
- [`Content.Client/_WG/Psionics/Stasis/WGPsionicHeldOverlay.cs`](../../../Content.Client/_WG/Psionics/Stasis/WGPsionicHeldOverlay.cs)
- [`Content.Client/_WG/Psionics/Stasis/WGPsionicStasisOverlay.cs`](../../../Content.Client/_WG/Psionics/Stasis/WGPsionicStasisOverlay.cs)
- [`Content.Client/_WG/Psionics/Stasis/WGPsionicStasisSystem.cs`](../../../Content.Client/_WG/Psionics/Stasis/WGPsionicStasisSystem.cs)
- [`Content.Client/_WG/Psionics/Strain/WGPsionicBleedOverlay.cs`](../../../Content.Client/_WG/Psionics/Strain/WGPsionicBleedOverlay.cs)
- [`Content.Client/_WG/Psionics/Strain/WGPsionicBleedSystem.cs`](../../../Content.Client/_WG/Psionics/Strain/WGPsionicBleedSystem.cs)
- [`Content.Client/_WG/Psionics/Strain/WGPsionicRingingSystem.cs`](../../../Content.Client/_WG/Psionics/Strain/WGPsionicRingingSystem.cs)
- [`Content.Client/_WG/Psionics/Strain/WGPsionicTradeEui.cs`](../../../Content.Client/_WG/Psionics/Strain/WGPsionicTradeEui.cs)
- [`Content.Client/_WG/Psionics/Strain/WGPsionicTradeWindow.xaml`](../../../Content.Client/_WG/Psionics/Strain/WGPsionicTradeWindow.xaml)
- [`Content.Client/_WG/Psionics/Strain/WGPsionicTradeWindow.xaml.cs`](../../../Content.Client/_WG/Psionics/Strain/WGPsionicTradeWindow.xaml.cs)
- [`Content.Client/_WG/Psionics/Tell/WGPsionicShimmerOverlay.cs`](../../../Content.Client/_WG/Psionics/Tell/WGPsionicShimmerOverlay.cs)
- [`Content.Client/_WG/Psionics/Tell/WGPsionicTellOverlay.cs`](../../../Content.Client/_WG/Psionics/Tell/WGPsionicTellOverlay.cs)
- [`Content.Client/_WG/Psionics/Tell/WGPsionicTellSystem.cs`](../../../Content.Client/_WG/Psionics/Tell/WGPsionicTellSystem.cs)
- [`Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentAskWindow.cs`](../../../Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentAskWindow.cs)
- [`Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentEuis.cs`](../../../Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentEuis.cs)
- [`Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentOverlay.cs`](../../../Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentOverlay.cs)
- [`Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentPanel.cs`](../../../Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentPanel.cs)
- [`Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentPickWindow.cs`](../../../Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentPickWindow.cs)
- [`Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentSystem.cs`](../../../Content.Client/_WG/Psionics/Undercurrent/WGUndercurrentSystem.cs)
- [`Content.Client/_WG/Psionics/Undertow/WGPsionicDeepOverlay.cs`](../../../Content.Client/_WG/Psionics/Undertow/WGPsionicDeepOverlay.cs)
- [`Content.Client/_WG/Psionics/Undertow/WGPsionicLookOverlay.cs`](../../../Content.Client/_WG/Psionics/Undertow/WGPsionicLookOverlay.cs)
- [`Content.Client/_WG/Psionics/Undertow/WGPsionicLookSystem.cs`](../../../Content.Client/_WG/Psionics/Undertow/WGPsionicLookSystem.cs)
- [`Content.Client/_WG/Psionics/Undertow/WGPsionicLookSystem.Fields.cs`](../../../Content.Client/_WG/Psionics/Undertow/WGPsionicLookSystem.Fields.cs)
- [`Content.Client/_WG/Psionics/WGPsionicScreen.cs`](../../../Content.Client/_WG/Psionics/WGPsionicScreen.cs)
- [`Content.Client/_WG/Psionics/Wheel/ActionUIController.Psionics.cs`](../../../Content.Client/_WG/Psionics/Wheel/ActionUIController.Psionics.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGEsperWindow.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGEsperWindow.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGFieldPlot.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGFieldPlot.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelCanvas.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelCanvas.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelLayout.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelLayout.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelPopup.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelPopup.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSettings.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSettings.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSystem.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSystem.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSystem.Esper.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSystem.Esper.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSystem.Rehearsal.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelSystem.Rehearsal.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGPsionicWheelView.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGPsionicWheelView.cs)
- [`Content.Client/_WG/Psionics/Wheel/WGStrainRing.cs`](../../../Content.Client/_WG/Psionics/Wheel/WGStrainRing.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Psionics/WGAstralOnlyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGAstralOnlyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGAstralPinTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGAstralPinTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGCoherencyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGCoherencyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGEsperBenchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGEsperBenchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGEsperCertificateWalletTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGEsperCertificateWalletTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGEsperLabControlTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGEsperLabControlTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGEsperLabTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGEsperLabTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGEsperRegisterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGEsperRegisterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGEsperWetsuitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGEsperWetsuitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGFieldAnomalyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGFieldAnomalyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGFieldRehearsalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGFieldRehearsalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGFieldSignatureTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGFieldSignatureTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGLanternAnchorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGLanternAnchorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGLivingFloorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGLivingFloorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGManifestTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGManifestTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGMeditationChamberTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGMeditationChamberTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPatientMonitorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPatientMonitorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicAfloatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicAfloatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicAsleepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicAsleepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicAwakeningTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicAwakeningTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicCarriedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicCarriedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicCelestialTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicCelestialTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicCountersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicCountersTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicDormantAugmentsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicDormantAugmentsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicEchoTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicEchoTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicFoldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicFoldTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicHarbourTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicHarbourTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicHeatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicHeatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicHushTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicHushTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicIntangibleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicIntangibleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicKeepTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicKeepTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicKinesisMomentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicKinesisMomentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicKinesisTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicKinesisTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLanceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLanceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLanternTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLanternTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLastWordsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLastWordsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLullTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicLullTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicMachinesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicMachinesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicMendTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicMendTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicMindTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicMindTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicNosebleedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicNosebleedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicOverrideTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicOverrideTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPairTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPairTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPathwaysTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPathwaysTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPersistenceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPersistenceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPhantomLimbTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPhantomLimbTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPracticeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicPracticeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicReturnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicReturnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicRouseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicRouseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicsCoreTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicsCoreTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicShrineTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicShrineTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicSideServerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicSideServerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicStasisPredictionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicStasisPredictionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicStasisTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicStasisTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicStrainTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicStrainTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicSurgeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicSurgeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicSyntheticTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicSyntheticTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicTravelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicTravelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicTrip.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicTrip.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicUndertowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicUndertowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicVigilTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicVigilTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicVoiceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicVoiceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicWardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicWardTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicWaysTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicWaysTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicWheelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGPsionicWheelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGRelayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGRelayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGSuppressionCollarTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGSuppressionCollarTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Psionics/WGUndercurrentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Psionics/WGUndercurrentTest.cs)

### Unit tests

- [`Content.Tests/_WG/Psionics/WGEsperCertificatesTest.cs`](../../../Content.Tests/_WG/Psionics/WGEsperCertificatesTest.cs)
- [`Content.Tests/_WG/Psionics/WGFieldSignatureTest.cs`](../../../Content.Tests/_WG/Psionics/WGFieldSignatureTest.cs)
- [`Content.Tests/_WG/Psionics/WGFieldStoriesTest.cs`](../../../Content.Tests/_WG/Psionics/WGFieldStoriesTest.cs)
- [`Content.Tests/_WG/Psionics/WGLivingFloorTest.cs`](../../../Content.Tests/_WG/Psionics/WGLivingFloorTest.cs)
- [`Content.Tests/_WG/Psionics/WGPatientReadingTest.cs`](../../../Content.Tests/_WG/Psionics/WGPatientReadingTest.cs)
- [`Content.Tests/_WG/Psionics/WGPerceptionTest.cs`](../../../Content.Tests/_WG/Psionics/WGPerceptionTest.cs)
- [`Content.Tests/_WG/Psionics/WGPsionicAfloatRulesTest.cs`](../../../Content.Tests/_WG/Psionics/WGPsionicAfloatRulesTest.cs)
- [`Content.Tests/_WG/Psionics/WGPsionicGrowthTest.cs`](../../../Content.Tests/_WG/Psionics/WGPsionicGrowthTest.cs)
- [`Content.Tests/_WG/Psionics/WGPsionicHoldsTest.cs`](../../../Content.Tests/_WG/Psionics/WGPsionicHoldsTest.cs)
- [`Content.Tests/_WG/Psionics/WGPsionicMindTest.cs`](../../../Content.Tests/_WG/Psionics/WGPsionicMindTest.cs)
- [`Content.Tests/_WG/Psionics/WGPsionicRelicPuzzleTest.cs`](../../../Content.Tests/_WG/Psionics/WGPsionicRelicPuzzleTest.cs)
- [`Content.Tests/_WG/Psionics/WGPsionicScreenTest.cs`](../../../Content.Tests/_WG/Psionics/WGPsionicScreenTest.cs)
- [`Content.Tests/_WG/Psionics/WGPsionicWheelLayoutTest.cs`](../../../Content.Tests/_WG/Psionics/WGPsionicWheelLayoutTest.cs)
- [`Content.Tests/_WG/Psionics/WGSilenceCodeTest.cs`](../../../Content.Tests/_WG/Psionics/WGSilenceCodeTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Psionics/Academy/certificate.yml`](../../../Resources/Prototypes/_WG/Psionics/Academy/certificate.yml)
- [`Resources/Prototypes/_WG/Psionics/alerts.yml`](../../../Resources/Prototypes/_WG/Psionics/alerts.yml)
- [`Resources/Prototypes/_WG/Psionics/Anomaly/anomaly.yml`](../../../Resources/Prototypes/_WG/Psionics/Anomaly/anomaly.yml)
- [`Resources/Prototypes/_WG/Psionics/Clothing/gloves_boots.yml`](../../../Resources/Prototypes/_WG/Psionics/Clothing/gloves_boots.yml)
- [`Resources/Prototypes/_WG/Psionics/Clothing/loadouts.yml`](../../../Resources/Prototypes/_WG/Psionics/Clothing/loadouts.yml)
- [`Resources/Prototypes/_WG/Psionics/Clothing/wetsuits.yml`](../../../Resources/Prototypes/_WG/Psionics/Clothing/wetsuits.yml)
- [`Resources/Prototypes/_WG/Psionics/consent.yml`](../../../Resources/Prototypes/_WG/Psionics/consent.yml)
- [`Resources/Prototypes/_WG/Psionics/Counters/collar.yml`](../../../Resources/Prototypes/_WG/Psionics/Counters/collar.yml)
- [`Resources/Prototypes/_WG/Psionics/Counters/counters.yml`](../../../Resources/Prototypes/_WG/Psionics/Counters/counters.yml)
- [`Resources/Prototypes/_WG/Psionics/Counters/hebetine.yml`](../../../Resources/Prototypes/_WG/Psionics/Counters/hebetine.yml)
- [`Resources/Prototypes/_WG/Psionics/disciplines.yml`](../../../Resources/Prototypes/_WG/Psionics/disciplines.yml)
- [`Resources/Prototypes/_WG/Psionics/Echo/angler.yml`](../../../Resources/Prototypes/_WG/Psionics/Echo/angler.yml)
- [`Resources/Prototypes/_WG/Psionics/Echo/shaders.yml`](../../../Resources/Prototypes/_WG/Psionics/Echo/shaders.yml)
- [`Resources/Prototypes/_WG/Psionics/esper.yml`](../../../Resources/Prototypes/_WG/Psionics/esper.yml)
- [`Resources/Prototypes/_WG/Psionics/Fold/fold.yml`](../../../Resources/Prototypes/_WG/Psionics/Fold/fold.yml)
- [`Resources/Prototypes/_WG/Psionics/fonts.yml`](../../../Resources/Prototypes/_WG/Psionics/fonts.yml)
- [`Resources/Prototypes/_WG/Psionics/guidebook.yml`](../../../Resources/Prototypes/_WG/Psionics/guidebook.yml)
- [`Resources/Prototypes/_WG/Psionics/Hush/fields.yml`](../../../Resources/Prototypes/_WG/Psionics/Hush/fields.yml)
- [`Resources/Prototypes/_WG/Psionics/Lab/control.yml`](../../../Resources/Prototypes/_WG/Psionics/Lab/control.yml)
- [`Resources/Prototypes/_WG/Psionics/Lab/equipment.yml`](../../../Resources/Prototypes/_WG/Psionics/Lab/equipment.yml)
- [`Resources/Prototypes/_WG/Psionics/Lab/floor.yml`](../../../Resources/Prototypes/_WG/Psionics/Lab/floor.yml)
- [`Resources/Prototypes/_WG/Psionics/Lab/handler.yml`](../../../Resources/Prototypes/_WG/Psionics/Lab/handler.yml)
- [`Resources/Prototypes/_WG/Psionics/Lab/instruments.yml`](../../../Resources/Prototypes/_WG/Psionics/Lab/instruments.yml)
- [`Resources/Prototypes/_WG/Psionics/Lantern/anchor.yml`](../../../Resources/Prototypes/_WG/Psionics/Lantern/anchor.yml)
- [`Resources/Prototypes/_WG/Psionics/Manifest/forms.yml`](../../../Resources/Prototypes/_WG/Psionics/Manifest/forms.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/celestial.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/celestial.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/core.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/core.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/echo.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/echo.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/fold.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/fold.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/hush.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/hush.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/keystones.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/keystones.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/kinesis.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/kinesis.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/machines.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/machines.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/mend.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/mend.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/stasis.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/stasis.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/undercurrent.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/undercurrent.yml)
- [`Resources/Prototypes/_WG/Psionics/Powers/undertow.yml`](../../../Resources/Prototypes/_WG/Psionics/Powers/undertow.yml)
- [`Resources/Prototypes/_WG/Psionics/Progression/awakening.yml`](../../../Resources/Prototypes/_WG/Psionics/Progression/awakening.yml)
- [`Resources/Prototypes/_WG/Psionics/Progression/riddles.yml`](../../../Resources/Prototypes/_WG/Psionics/Progression/riddles.yml)
- [`Resources/Prototypes/_WG/Psionics/Progression/shrines.yml`](../../../Resources/Prototypes/_WG/Psionics/Progression/shrines.yml)
- [`Resources/Prototypes/_WG/Psionics/shaders.yml`](../../../Resources/Prototypes/_WG/Psionics/shaders.yml)
- [`Resources/Prototypes/_WG/Psionics/Stasis/fields.yml`](../../../Resources/Prototypes/_WG/Psionics/Stasis/fields.yml)
- [`Resources/Prototypes/_WG/Psionics/Undercurrent/options.yml`](../../../Resources/Prototypes/_WG/Psionics/Undercurrent/options.yml)
- [`Resources/Prototypes/_WG/Psionics/Undertow/undertow.yml`](../../../Resources/Prototypes/_WG/Psionics/Undertow/undertow.yml)
- [`Resources/Prototypes/_WG/Psionics/Ways/ways.yml`](../../../Resources/Prototypes/_WG/Psionics/Ways/ways.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Psionics/anomaly.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/anomaly.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/awakening.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/awakening.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/celestial.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/celestial.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/certificate.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/certificate.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/collar.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/collar.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/commands.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/commands.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/consent.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/consent.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/counters.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/counters.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/echo.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/echo.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/esper-lab.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/esper-lab.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/esper.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/esper.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/fold.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/fold.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/guidebook.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/guidebook.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/hush.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/hush.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/keystones.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/keystones.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/kinesis.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/kinesis.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/lab-control.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/lab-control.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/Lantern/lantern.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/Lantern/lantern.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/machines.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/machines.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/Manifest/forms.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/Manifest/forms.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/mend.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/mend.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/mind.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/mind.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/patient-monitor.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/patient-monitor.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/powers.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/powers.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/progression.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/progression.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/psionics.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/psionics.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/register.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/register.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/rehearsal.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/rehearsal.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/relay.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/relay.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/response-panel.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/response-panel.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/responses.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/responses.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/stasis.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/stasis.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/trace.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/trace.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/undercurrent.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/undercurrent.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/undertow.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/undertow.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/ways.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/ways.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/wetsuits.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/wetsuits.ftl)
- [`Resources/Locale/en-US/_WG/Psionics/wheel.ftl`](../../../Resources/Locale/en-US/_WG/Psionics/wheel.ftl)

### Textures

- [`Resources/Textures/_WG/Psionics/Academy/attributions.yml`](../../../Resources/Textures/_WG/Psionics/Academy/attributions.yml)
- [`Resources/Textures/_WG/Psionics/Academy/book.png`](../../../Resources/Textures/_WG/Psionics/Academy/book.png)
- [`Resources/Textures/_WG/Psionics/Academy/book.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/book.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/certificate.rsi/`](../../../Resources/Textures/_WG/Psionics/Academy/certificate.rsi/)
- [`Resources/Textures/_WG/Psionics/Academy/seal_astral.png`](../../../Resources/Textures/_WG/Psionics/Academy/seal_astral.png)
- [`Resources/Textures/_WG/Psionics/Academy/seal_astral.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/seal_astral.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/seal_cut.png`](../../../Resources/Textures/_WG/Psionics/Academy/seal_cut.png)
- [`Resources/Textures/_WG/Psionics/Academy/seal_cut.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/seal_cut.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/seal_luminary.png`](../../../Resources/Textures/_WG/Psionics/Academy/seal_luminary.png)
- [`Resources/Textures/_WG/Psionics/Academy/seal_luminary.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/seal_luminary.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/seal_radiant.png`](../../../Resources/Textures/_WG/Psionics/Academy/seal_radiant.png)
- [`Resources/Textures/_WG/Psionics/Academy/seal_radiant.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/seal_radiant.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/seal_spark.png`](../../../Resources/Textures/_WG/Psionics/Academy/seal_spark.png)
- [`Resources/Textures/_WG/Psionics/Academy/seal_spark.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/seal_spark.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/stamp.png`](../../../Resources/Textures/_WG/Psionics/Academy/stamp.png)
- [`Resources/Textures/_WG/Psionics/Academy/stamp.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/stamp.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/star.png`](../../../Resources/Textures/_WG/Psionics/Academy/star.png)
- [`Resources/Textures/_WG/Psionics/Academy/star.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/star.png.yml)
- [`Resources/Textures/_WG/Psionics/Academy/star_ahead.png`](../../../Resources/Textures/_WG/Psionics/Academy/star_ahead.png)
- [`Resources/Textures/_WG/Psionics/Academy/star_ahead.png.yml`](../../../Resources/Textures/_WG/Psionics/Academy/star_ahead.png.yml)
- [`Resources/Textures/_WG/Psionics/Afloat/mote.rsi/`](../../../Resources/Textures/_WG/Psionics/Afloat/mote.rsi/)
- [`Resources/Textures/_WG/Psionics/Anomaly/anomaly.rsi/`](../../../Resources/Textures/_WG/Psionics/Anomaly/anomaly.rsi/)
- [`Resources/Textures/_WG/Psionics/Breach/attributions.yml`](../../../Resources/Textures/_WG/Psionics/Breach/attributions.yml)
- [`Resources/Textures/_WG/Psionics/Breach/cells.png`](../../../Resources/Textures/_WG/Psionics/Breach/cells.png)
- [`Resources/Textures/_WG/Psionics/Breach/cells.png.yml`](../../../Resources/Textures/_WG/Psionics/Breach/cells.png.yml)
- [`Resources/Textures/_WG/Psionics/Breach/glass-0.png`](../../../Resources/Textures/_WG/Psionics/Breach/glass-0.png)
- [`Resources/Textures/_WG/Psionics/Breach/glass-1.png`](../../../Resources/Textures/_WG/Psionics/Breach/glass-1.png)
- [`Resources/Textures/_WG/Psionics/Breach/glass-2.png`](../../../Resources/Textures/_WG/Psionics/Breach/glass-2.png)
- [`Resources/Textures/_WG/Psionics/Breach/glass-3.png`](../../../Resources/Textures/_WG/Psionics/Breach/glass-3.png)
- [`Resources/Textures/_WG/Psionics/Breach/glass-4.png`](../../../Resources/Textures/_WG/Psionics/Breach/glass-4.png)
- [`Resources/Textures/_WG/Psionics/Breach/glass-5.png`](../../../Resources/Textures/_WG/Psionics/Breach/glass-5.png)
- [`Resources/Textures/_WG/Psionics/Breach/glass-6.png`](../../../Resources/Textures/_WG/Psionics/Breach/glass-6.png)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_astral.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_astral.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_astral_boots.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_astral_boots.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_astral_gloves.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_astral_gloves.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_current.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_current.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_current_boots.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_current_boots.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_current_gloves.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_current_gloves.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_judge.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_judge.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_judge_boots.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_judge_boots.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_judge_gloves.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_judge_gloves.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_mantle.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_mantle.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_mantle_boots.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_mantle_boots.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_mantle_gloves.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_mantle_gloves.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_nacre.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_nacre.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_nacre_boots.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_nacre_boots.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_nacre_gloves.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_nacre_gloves.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_riptide.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_riptide.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_riptide_boots.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_riptide_boots.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_riptide_gloves.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_riptide_gloves.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_sounding.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_sounding.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_sounding_boots.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_sounding_boots.rsi/)
- [`Resources/Textures/_WG/Psionics/Clothing/esper_sounding_gloves.rsi/`](../../../Resources/Textures/_WG/Psionics/Clothing/esper_sounding_gloves.rsi/)
- [`Resources/Textures/_WG/Psionics/Echo/angler.rsi/`](../../../Resources/Textures/_WG/Psionics/Echo/angler.rsi/)
- [`Resources/Textures/_WG/Psionics/Echo/dread.swsl`](../../../Resources/Textures/_WG/Psionics/Echo/dread.swsl)
- [`Resources/Textures/_WG/Psionics/Equipment/collar_controller.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/collar_controller.rsi/)
- [`Resources/Textures/_WG/Psionics/Equipment/field_mantle.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/field_mantle.rsi/)
- [`Resources/Textures/_WG/Psionics/Equipment/isolation_chamber.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/isolation_chamber.rsi/)
- [`Resources/Textures/_WG/Psionics/Equipment/kinetic_balance.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/kinetic_balance.rsi/)
- [`Resources/Textures/_WG/Psionics/Equipment/mind_scanner.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/mind_scanner.rsi/)
- [`Resources/Textures/_WG/Psionics/Equipment/sensor_band.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/sensor_band.rsi/)
- [`Resources/Textures/_WG/Psionics/Equipment/suppression_collar.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/suppression_collar.rsi/)
- [`Resources/Textures/_WG/Psionics/Equipment/survey_fork.rsi/`](../../../Resources/Textures/_WG/Psionics/Equipment/survey_fork.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/astral_pin.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/astral_pin.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/bleed.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/bleed.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/dampers.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/dampers.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/field_meter.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/field_meter.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/relay_hood.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/relay_hood.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/relay_mantle.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/relay_mantle.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/test_floor.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/test_floor.rsi/)
- [`Resources/Textures/_WG/Psionics/Handler/test_mat.rsi/`](../../../Resources/Textures/_WG/Psionics/Handler/test_mat.rsi/)
- [`Resources/Textures/_WG/Psionics/Interface/disciplines.rsi/`](../../../Resources/Textures/_WG/Psionics/Interface/disciplines.rsi/)
- [`Resources/Textures/_WG/Psionics/Interface/fieldwork.rsi/`](../../../Resources/Textures/_WG/Psionics/Interface/fieldwork.rsi/)
- [`Resources/Textures/_WG/Psionics/Interface/holds.rsi/`](../../../Resources/Textures/_WG/Psionics/Interface/holds.rsi/)
- [`Resources/Textures/_WG/Psionics/Interface/powers.rsi/`](../../../Resources/Textures/_WG/Psionics/Interface/powers.rsi/)
- [`Resources/Textures/_WG/Psionics/Interface/undercurrent.rsi/`](../../../Resources/Textures/_WG/Psionics/Interface/undercurrent.rsi/)
- [`Resources/Textures/_WG/Psionics/Keystones/icons.rsi/`](../../../Resources/Textures/_WG/Psionics/Keystones/icons.rsi/)
- [`Resources/Textures/_WG/Psionics/Keystones/king_tide.rsi/`](../../../Resources/Textures/_WG/Psionics/Keystones/king_tide.rsi/)
- [`Resources/Textures/_WG/Psionics/Keystones/tempest.rsi/`](../../../Resources/Textures/_WG/Psionics/Keystones/tempest.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/crush.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/crush.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/ebb.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/ebb.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/ebb_floor.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/ebb_floor.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/grip.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/grip.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/lift.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/lift.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/manifest.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/manifest.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/pull.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/pull.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/slam.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/slam.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/surge.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/surge.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/surge_floor.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/surge_floor.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/throw.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/throw.rsi/)
- [`Resources/Textures/_WG/Psionics/Kinesis/wrest.rsi/`](../../../Resources/Textures/_WG/Psionics/Kinesis/wrest.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/bedside.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/bedside.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/calibration_coil.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/calibration_coil.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/cradle.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/cradle.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/Floor/cell.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/Floor/cell.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/Floor/marks.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/Floor/marks.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/Floor/response.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/Floor/response.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/heat_cell.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/heat_cell.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/instruments.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/instruments.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/interference.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/interference.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/interference_aura.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/interference_aura.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/lab_console.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/lab_console.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/perhaps.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/perhaps.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/relay_pad.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/relay_pad.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/reservoir.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/reservoir.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/scan_record.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/scan_record.rsi/)
- [`Resources/Textures/_WG/Psionics/Lab/test_plate.rsi/`](../../../Resources/Textures/_WG/Psionics/Lab/test_plate.rsi/)
- [`Resources/Textures/_WG/Psionics/Lantern/lantern_anchor.rsi/`](../../../Resources/Textures/_WG/Psionics/Lantern/lantern_anchor.rsi/)
- [`Resources/Textures/_WG/Psionics/Lantern/lantern_seal.rsi/`](../../../Resources/Textures/_WG/Psionics/Lantern/lantern_seal.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/cutters.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/cutters.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/driver.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/driver.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/knife.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/knife.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/probe.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/probe.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/pry.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/pry.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/sabre.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/sabre.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/spanner.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/spanner.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/twin.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/twin.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/ward.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/ward.rsi/)
- [`Resources/Textures/_WG/Psionics/Manifest/wheel.rsi/`](../../../Resources/Textures/_WG/Psionics/Manifest/wheel.rsi/)
- [`Resources/Textures/_WG/Psionics/Mind/signs.rsi/`](../../../Resources/Textures/_WG/Psionics/Mind/signs.rsi/)
- [`Resources/Textures/_WG/Psionics/Shaders/awakening.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/awakening.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/bleed.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/bleed.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/breach.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/breach.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/lantern_water.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/lantern_water.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/mind.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/mind.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/mind_body.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/mind_body.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/mind_felt.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/mind_felt.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/observation.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/observation.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/shrine_water.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/shrine_water.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/tell.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/tell.swsl)
- [`Resources/Textures/_WG/Psionics/Shaders/undercurrent.swsl`](../../../Resources/Textures/_WG/Psionics/Shaders/undercurrent.swsl)
- [`Resources/Textures/_WG/Psionics/Strain/attributions.yml`](../../../Resources/Textures/_WG/Psionics/Strain/attributions.yml)
- [`Resources/Textures/_WG/Psionics/Strain/critical.png`](../../../Resources/Textures/_WG/Psionics/Strain/critical.png)
- [`Resources/Textures/_WG/Psionics/Strain/fracture.png`](../../../Resources/Textures/_WG/Psionics/Strain/fracture.png)
- [`Resources/Textures/_WG/Psionics/Strain/hairline.png`](../../../Resources/Textures/_WG/Psionics/Strain/hairline.png)
- [`Resources/Textures/_WG/Psionics/Structures/shrine_afloat.rsi/`](../../../Resources/Textures/_WG/Psionics/Structures/shrine_afloat.rsi/)
- [`Resources/Textures/_WG/Psionics/Structures/shrine_lantern.rsi/`](../../../Resources/Textures/_WG/Psionics/Structures/shrine_lantern.rsi/)
- [`Resources/Textures/_WG/Psionics/Structures/shrine_mirror.png`](../../../Resources/Textures/_WG/Psionics/Structures/shrine_mirror.png)
- [`Resources/Textures/_WG/Psionics/Undertow/attributions.yml`](../../../Resources/Textures/_WG/Psionics/Undertow/attributions.yml)
- [`Resources/Textures/_WG/Psionics/Undertow/deep_floor.png`](../../../Resources/Textures/_WG/Psionics/Undertow/deep_floor.png)
- [`Resources/Textures/_WG/Psionics/Undertow/look.swsl`](../../../Resources/Textures/_WG/Psionics/Undertow/look.swsl)
- [`Resources/Textures/_WG/Psionics/Undertow/sunk.swsl`](../../../Resources/Textures/_WG/Psionics/Undertow/sunk.swsl)
- [`Resources/Textures/_WG/Psionics/Ways/lobe.rsi/`](../../../Resources/Textures/_WG/Psionics/Ways/lobe.rsi/)

### Fonts

- [`Resources/Fonts/_WG/Psionics/attributions.yml`](../../../Resources/Fonts/_WG/Psionics/attributions.yml)
- [`Resources/Fonts/_WG/Psionics/Gelasio-OFL.txt`](../../../Resources/Fonts/_WG/Psionics/Gelasio-OFL.txt)
- [`Resources/Fonts/_WG/Psionics/Gelasio.ttf`](../../../Resources/Fonts/_WG/Psionics/Gelasio.ttf)
- [`Resources/Fonts/_WG/Psionics/GelasioItalic.ttf`](../../../Resources/Fonts/_WG/Psionics/GelasioItalic.ttf)
- [`Resources/Fonts/_WG/Psionics/silence_code.ttf`](../../../Resources/Fonts/_WG/Psionics/silence_code.ttf)

### Audio

- [`Resources/Audio/_WG/Psionics/Awakening/attributions.yml`](../../../Resources/Audio/_WG/Psionics/Awakening/attributions.yml)
- [`Resources/Audio/_WG/Psionics/Awakening/heart.ogg`](../../../Resources/Audio/_WG/Psionics/Awakening/heart.ogg)
- [`Resources/Audio/_WG/Psionics/Awakening/star.ogg`](../../../Resources/Audio/_WG/Psionics/Awakening/star.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/attributions.yml`](../../../Resources/Audio/_WG/Psionics/Kinesis/attributions.yml)
- [`Resources/Audio/_WG/Psionics/Kinesis/crush.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/crush.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/ebb.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/ebb.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/grip.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/grip.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/lift.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/lift.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/manifest.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/manifest.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/pressure.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/pressure.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/pull.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/pull.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/release.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/release.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/slam.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/slam.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/surge.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/surge.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/throw.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/throw.ogg)
- [`Resources/Audio/_WG/Psionics/Kinesis/wrest.ogg`](../../../Resources/Audio/_WG/Psionics/Kinesis/wrest.ogg)
- [`Resources/Audio/_WG/Psionics/Strain/attributions.yml`](../../../Resources/Audio/_WG/Psionics/Strain/attributions.yml)
- [`Resources/Audio/_WG/Psionics/Strain/ringing.ogg`](../../../Resources/Audio/_WG/Psionics/Strain/ringing.ogg)

### Guidebook

- [`Resources/ServerInfo/_WG/Psionics/Guidebook/Psionics.md`](../../../Resources/ServerInfo/_WG/Psionics/Guidebook/Psionics.md)
- [`Resources/ServerInfo/_WG/Psionics/Lore/Arxum.md`](../../../Resources/ServerInfo/_WG/Psionics/Lore/Arxum.md)
- [`Resources/ServerInfo/_WG/Psionics/Lore/Psions.md`](../../../Resources/ServerInfo/_WG/Psionics/Lore/Psions.md)

### Tools

- [`Tools/_WG/Psionics/Afloat/draw_mote.py`](../../../Tools/_WG/Psionics/Afloat/draw_mote.py)
- [`Tools/_WG/Psionics/Breach/breach_glass.py`](../../../Tools/_WG/Psionics/Breach/breach_glass.py)
- [`Tools/_WG/Psionics/Celestial/draw_celestial.py`](../../../Tools/_WG/Psionics/Celestial/draw_celestial.py)
- [`Tools/_WG/Psionics/Clothing/esper_gloves_boots.py`](../../../Tools/_WG/Psionics/Clothing/esper_gloves_boots.py)
- [`Tools/_WG/Psionics/gen_angler.py`](../../../Tools/_WG/Psionics/gen_angler.py)
- [`Tools/_WG/Psionics/gen_anomaly.py`](../../../Tools/_WG/Psionics/gen_anomaly.py)
- [`Tools/_WG/Psionics/gen_awakening_sounds.py`](../../../Tools/_WG/Psionics/gen_awakening_sounds.py)
- [`Tools/_WG/Psionics/gen_certificate.py`](../../../Tools/_WG/Psionics/gen_certificate.py)
- [`Tools/_WG/Psionics/gen_deep.py`](../../../Tools/_WG/Psionics/gen_deep.py)
- [`Tools/_WG/Psionics/gen_icons.py`](../../../Tools/_WG/Psionics/gen_icons.py)
- [`Tools/_WG/Psionics/gen_icons_seventh.py`](../../../Tools/_WG/Psionics/gen_icons_seventh.py)
- [`Tools/_WG/Psionics/gen_mind_signs.py`](../../../Tools/_WG/Psionics/gen_mind_signs.py)
- [`Tools/_WG/Psionics/gen_ringing.py`](../../../Tools/_WG/Psionics/gen_ringing.py)
- [`Tools/_WG/Psionics/gen_shrine_afloat.py`](../../../Tools/_WG/Psionics/gen_shrine_afloat.py)
- [`Tools/_WG/Psionics/gen_silence_code.py`](../../../Tools/_WG/Psionics/gen_silence_code.py)
- [`Tools/_WG/Psionics/gen_ways.py`](../../../Tools/_WG/Psionics/gen_ways.py)
- [`Tools/_WG/Psionics/Lab/bedside_sprites.py`](../../../Tools/_WG/Psionics/Lab/bedside_sprites.py)
- [`Tools/_WG/Psionics/Lab/chamber_bed.py`](../../../Tools/_WG/Psionics/Lab/chamber_bed.py)
- [`Tools/_WG/Psionics/Lab/console/console.py`](../../../Tools/_WG/Psionics/Lab/console/console.py)
- [`Tools/_WG/Psionics/Lab/console/export.py`](../../../Tools/_WG/Psionics/Lab/console/export.py)
- [`Tools/_WG/Psionics/Lab/console/quantum.py`](../../../Tools/_WG/Psionics/Lab/console/quantum.py)
- [`Tools/_WG/Psionics/Lab/control_sprites.py`](../../../Tools/_WG/Psionics/Lab/control_sprites.py)
- [`Tools/_WG/Psionics/Lab/floors.py`](../../../Tools/_WG/Psionics/Lab/floors.py)
- [`Tools/_WG/Psionics/Lab/lab_sprites.py`](../../../Tools/_WG/Psionics/Lab/lab_sprites.py)
- [`Tools/_WG/Psionics/Lab/qpix.py`](../../../Tools/_WG/Psionics/Lab/qpix.py)
- [`Tools/_WG/Psionics/Lab/refine.py`](../../../Tools/_WG/Psionics/Lab/refine.py)
- [`Tools/_WG/Psionics/Manifest/export.py`](../../../Tools/_WG/Psionics/Manifest/export.py)
- [`Tools/_WG/Psionics/Manifest/look.py`](../../../Tools/_WG/Psionics/Manifest/look.py)
- [`Tools/_WG/Psionics/Manifest/man0.py`](../../../Tools/_WG/Psionics/Manifest/man0.py)
- [`Tools/_WG/Psionics/Manifest/manifest.py`](../../../Tools/_WG/Psionics/Manifest/manifest.py)
- [`Tools/_WG/Psionics/Manifest/preview.py`](../../../Tools/_WG/Psionics/Manifest/preview.py)
- [`Tools/_WG/Psionics/Playtest/console/bench.cfg`](../../../Tools/_WG/Psionics/Playtest/console/bench.cfg)
- [`Tools/_WG/Psionics/Playtest/console/coil.cfg`](../../../Tools/_WG/Psionics/Playtest/console/coil.cfg)
- [`Tools/_WG/Psionics/Playtest/console/esper.cfg`](../../../Tools/_WG/Psionics/Playtest/console/esper.cfg)
- [`Tools/_WG/Psionics/Playtest/console/lab.cfg`](../../../Tools/_WG/Psionics/Playtest/console/lab.cfg)
- [`Tools/_WG/Psionics/Playtest/console/labroom.cfg`](../../../Tools/_WG/Psionics/Playtest/console/labroom.cfg)
- [`Tools/_WG/Psionics/Playtest/console/pads.cfg`](../../../Tools/_WG/Psionics/Playtest/console/pads.cfg)
- [`Tools/_WG/Psionics/Playtest/console/quiet.cfg`](../../../Tools/_WG/Psionics/Playtest/console/quiet.cfg)
- [`Tools/_WG/Psionics/Playtest/console/refill.cfg`](../../../Tools/_WG/Psionics/Playtest/console/refill.cfg)
- [`Tools/_WG/Psionics/Playtest/README.txt`](../../../Tools/_WG/Psionics/Playtest/README.txt)
- [`Tools/_WG/Psionics/Playtest/Start-Esper.cmd`](../../../Tools/_WG/Psionics/Playtest/Start-Esper.cmd)
- [`Tools/_WG/Psionics/Waves/draw_wave.py`](../../../Tools/_WG/Psionics/Waves/draw_wave.py)
- [`Tools/_WG/Psionics/Waves/gen_sounds.py`](../../../Tools/_WG/Psionics/Waves/gen_sounds.py)

### Docs

- [`Docs/_WG/Psionics/LAB.md`](../../../Docs/_WG/Psionics/LAB.md)
- [`Docs/_WG/Psionics/STAFF.md`](../../../Docs/_WG/Psionics/STAFF.md)

## Non-modular edits

- [`.github/workflows/esper-playtest.yml`](../../../.github/workflows/esper-playtest.yml): isolated playtest build for the Esper controls
- [`.gitignore`](../../../.gitignore): a server's own lines for whispers and trial questions
- [`Content.Client/_Crescent/SpaceBiomes/SpaceBiomeTextOverlay.cs`](../../../Content.Client/_Crescent/SpaceBiomes/SpaceBiomeTextOverlay.cs): a place's name waits for an Esper's eyes to open
- [`Content.Client/_Goobstation/Research/UI/FancyTechnologyInfoPanel.xaml.cs`](../../../Content.Client/_Goobstation/Research/UI/FancyTechnologyInfoPanel.xaml.cs): a technology that unlocks something other than a recipe says what
- [`Content.Client/CombatMode/CombatModeIndicatorsOverlay.cs`](../../../Content.Client/CombatMode/CombatModeIndicatorsOverlay.cs): no crosshair over what an Esper sees with their eyes shut
- [`Content.Client/Hands/ShowHandItemOverlay.cs`](../../../Content.Client/Hands/ShowHandItemOverlay.cs): what is in the hand isn't drawn over what an Esper sees with their eyes shut
- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerBoundUserInterface.cs`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerBoundUserInterface.cs): so does an Esper's Sounding
- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml)
  - xmlns:academy on the window tag is the Espers' register row's namespace.
  - what the Espers' register says about them, under the readings.
- [`Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs`](../../../Content.Client/HealthAnalyzer/UI/HealthAnalyzerWindow.xaml.cs): what the Espers' register says about them
- [`Content.Client/Input/ContentContexts.cs`](../../../Content.Client/Input/ContentContexts.cs)
  - opens the psionic wheel
  - uses the power on the first shortcut
  - uses the power on the second shortcut
  - uses the power on the third shortcut
  - uses the power on the fourth shortcut
- [`Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs`](../../../Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs)
  - opens the psionic wheel
  - uses the power on the first shortcut
  - uses the power on the second shortcut
  - uses the power on the third shortcut
  - uses the power on the fourth shortcut
- [`Content.Client/Popups/PopupSystem.cs`](../../../Content.Client/Popups/PopupSystem.cs)
  - wgColor, the words in a colour of their own
  - WgColor
  - the words in a colour of their own, over the type's
- [`Content.Client/Popups/PopupUIController.cs`](../../../Content.Client/Popups/PopupUIController.cs): a popup's own colour, over the type's
- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs): the nearest shrine, for an Esper with Sense on.
- [`Content.Client/UserInterface/Systems/Alerts/Controls/AlertControl.cs`](../../../Content.Client/UserInterface/Systems/Alerts/Controls/AlertControl.cs): Keep the owner's strain visible even with the wheel closed.
- [`Content.Client/UserInterface/Systems/EscapeMenu/EscapeContextUIController.cs`](../../../Content.Client/UserInterface/Systems/EscapeMenu/EscapeContextUIController.cs): Escape opens an Esper's eyes before it opens the game menu.
- [`Content.IntegrationTests/PoolManager.Cvars.cs`](../../../Content.IntegrationTests/PoolManager.Cvars.cs)
  - shrines are something other tests' maps don't expect
  - the anomaly would change the field under other tests
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - each saved character's psionics
  - Coherency between two characters
  - Espers' certificates and the lab's register
  - a character's psionics and bonds, gone with them
  - the psion a character stays from round to round
- [`Content.Server/Body/Systems/BodySystem.cs`](../../Body/Systems/BodySystem.cs): nobody comes apart inside an Esper's Harbour
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - a voice a psion threw comes out where it was thrown
  - emotes in company count towards progression and eligibility for an offer
- [`Content.Server/Destructible/Thresholds/Behaviors/BurnBodyBehavior.cs`](../../Destructible/Thresholds/Behaviors/BurnBodyBehavior.cs): nobody burns away inside an Esper's Harbour
- [`Content.Server/Medical/HealthAnalyzerSystem.cs`](../../Medical/HealthAnalyzerSystem.cs): what the Espers' register says about them
- [`Content.Server/Pointing/EntitySystems/PointingSystem.cs`](../../Pointing/EntitySystems/PointingSystem.cs): what only Espers can see is pointed at as a place, or the line names it to everybody near
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs): one anonymous pulse per accepted Common transmission
- [`Content.Server/VendingMachines/VendingMachineSystem.cs`](../../VendingMachines/VendingMachineSystem.cs)
  - an Astral's clothes go to nobody else
  - a kicked or broken machine keeps an Astral's clothes
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): powers used, changes to Espers and field responses
- [`Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs`](../../../Content.Shared/MedicalScanner/HealthAnalyzerScannedUserMessage.cs): what the Espers' register says about them, null when it says nothing
- [`Content.Shared/Popups/SharedPopupSystem.cs`](../../../Content.Shared/Popups/SharedPopupSystem.cs): the words in a colour of their own, over the type's
- [`Resources/keybinds.yml`](../../../Resources/keybinds.yml): hold or tap to open the psionic wheel
- [`Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/security_guard.yml`](../../../Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/security_guard.yml)
  - there is a choice of boots now
  - the judges' Esper suit
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/cuffs.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/cuffs.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/bountyvend.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/bountyvend.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/nfsdtec.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/nfsdtec.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml`](../../../Resources/Prototypes/_NF/Entities/Clothing/Wallet/base_wallet.yml): an Esper's certificate goes in a wallet
- [`Resources/Prototypes/_NF/Entities/Markers/Spawners/Random/dungeon_items_medical.yml`](../../../Resources/Prototypes/_NF/Entities/Markers/Spawners/Random/dungeon_items_medical.yml): the quiescent lobe, found rarely in medical salvage
- [`Resources/Prototypes/_NF/Loadouts/security_guard_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/security_guard_groups.yml): the judges' Esper suit
- [`Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/hacked_mercenary_techfab.yml`](../../../Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/hacked_mercenary_techfab.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/mercenary_techfab.yml`](../../../Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/mercenary_techfab.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/nfsd_techfab.yml`](../../../Resources/Prototypes/_NF/Recipes/Lathes/Packs/Deprecated/nfsd_techfab.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/_NF/Research/arsenal.yml`](../../../Resources/Prototypes/_NF/Research/arsenal.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/_NF/Roles/Jobs/Frontier/security_guard.yml`](../../../Resources/Prototypes/_NF/Roles/Jobs/Frontier/security_guard.yml): judges can hold a Rogue Esper
- [`Resources/Prototypes/Catalog/VendingMachines/Inventories/sec.yml`](../../../Resources/Prototypes/Catalog/VendingMachines/Inventories/sec.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/Recipes/Lathes/Packs/security.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/security.yml): damping cuffs wherever cuffs are
- [`Resources/Prototypes/XenoArch/effects.yml`](../../../Resources/Prototypes/XenoArch/effects.yml): the relic that can leave whoever woke it a latent psion

<!-- WOLFGATE-GENERATED END -->

# Proteans

Proteans are a species of living metal around one solid seed. This module is the body,
its collapse, its plates, being worn and its other shapes (PRs B1 to F2 of the Protean workplan). The species
(`WGProtean`, mob `MobWGProtean`) is open at round start, and modsuits come only from Proteans, player ones or bonded
ones: see the Modsuits README for the lock. Guidebook page: `Resources/ServerInfo/_WG/Proteans/Guidebook/Protean.md`.

What a Protean is now:

- Built on `BaseMobSpecies`, not the organic base, so it has no blood, breathing, hunger, thirst, wounds or pain.
  It has the slime's body parts, markings and voice. Its body has the usual part layout with one organ, the seed
  (`WGProteanSeed`), and no part can be severed or destroyed.
- Fragile: damage set `WGProtean` (Blunt 1.2, Slash and Piercing 1.3, Heat and Shock 1.5; Cold, Poison, Radiation,
  Cellular, Asphyxiation and Bloodloss do nothing). Space and cold do nothing to it (`PressureProtection` and
  `Temperature` in `mobs.yml`); high pressure still hurts. At 75 damage it collapses; it never dies or gibs.
- Collapse (`WGProteanCollapseSystem`): the body sheds all its mass as slurry, worn gear falls off, the seed organ
  drops to the floor and the mob goes into a container on it, marked `WGProteanDormantComponent`. The entity never
  changes, so mind, bank account and records stay put. Inside, it can't be hurt or interact; its one action is Lurch,
  which rolls a loose seed about a tile. The seed glows in the accent colour, makes a sound now and then and says on
  examine how far along it is and whether its player is still there. Deleting the seed grows another, so nothing
  that deletes items can take the player; one that falls down a chasm grows back where the body collapsed, or is
  lost if that place is gone. `WGProteanCollapsingEvent` is raised on the Protean before anything moves.
- Waiting to respawn (`RespawnSystem.Proteans.cs`): a collapse starts the wait a death does, once, unless one is running
  or the player's last was for cryosleep. Being in the body when it stands up, or coming back to it afterwards, clears
  that wait and no other. Leaving the seed for good keeps it, and changing shape starts none.
  `TryCollapse(uid, voluntary: true)` skips it.
- Killed: a Protean never dies, so a dormant one answers `GetCharactedDeadIcEvent` as dead (`WGProteanSystem`), which
  completes kill objectives at once. A shipbreaker warrant on it pays only after 5 minutes in the seed
  (`WGShipbreakerWarrantSystem`); if it stands up first, the warrant and its hunters' claims stand.
- Reform: at 40 mass (fed by anyone, over the 3 s feeding do-after) it rebuilds over 40 s, then spends 7 s Freshly
  reformed: slowed and taking double damage. It stands up with 40 damage at 40 mass or less, falling evenly to none at
  100 (`ReformDamage`, `WholeMass`), and takes what it is fed during the rebuild. Unfed, after
  `wg.protean.self_reform_minutes` (8; 0 for never) it draws back
  the slurry within 2 tiles and rebuilds with whatever that comes to, so reforming never makes mass. It only rebuilds
  by itself while a connected player is in it or ghosted and able to return, so no empty body stands up. Until then a
  loose seed draws 0.045 mass a second from that slurry, and reaching 40 that way starts the rebuild. Inside anything
  its clock stops, for at most 5 minutes in any 30. `WGProteanHeldComponent` on the Protean counts those, so another
  collapse or a new seed doesn't start the count over. At 0 it neither draws nor counts. The player sees an alert with
  the mass against 40 and the clock.
  Ghosting from a seed is always returnable (`GhostAttemptHandleEvent`), unless it was forced.
- Look: the body's metal (`WGProteanBody`: Pot, Quicksilver or Swarm), an accent colour and a puddle, picked in the creator by
  Proteans only and kept on the profile (`protean_body`, `protean_accent`, `protean_puddle`). `WGProteanLookSystem` copies
  them to `WGProteanComponent` on spawn, and to `WGProteanPartComponent` on everything split off the body: the seed, puddle,
  pet, fetching blob and biter (`Paint`).
  - Body (`WGProteanVisualsSystem`, client): one shader a look (`shaders.yml`, `body_pot.swsl` and its siblings), with one
    shared instance for each step of damage, never one a Protean. It covers the body, every marking, anatomy and a custom
    body. Coloured art keeps its hue. Underwear keeps its own look, and so does anything that has a shader already: what a player made
    glow, a leg marking reshaped for digitigrade legs, and body parts a custom marking erases. `time` is a uniform, so
    reduced motion holds a still frame. The Liquid Metal Proteans graphics option turns the shaders off. The Shimmer
    emote makes the body sparkle (`glitter`).
  - The species draws from `MobWGProteanSprites`, which has no eyes, and the creator hides its Eyes card.
  - The seed's light (`WGProteanSeedLightSystem`, client) is two unshaded layers above everything on the sprite, in the accent,
    and a small point light on an entity of the client's own. It sits in the chest, goes to the head while the Protean types and for two
    seconds after it types or speaks, and to the arm of the active hand for `ReachTime` after a touch or a swing
    (`ReachUntil`, set by the server). Clothes dim it by half. Worn, it is on the host's back and dimmed at their chest. It goes
    out inside anything, in stealth and with a hidden sprite.
  - Plates (`WGProteanPlateGrowthSystem`, client), on the Protean or its host: a mask for each sheet a plate is drawn from
    (`Seams`, made by `Tools/_WG/Proteans/seams.py`; `ProteanLookTest` fails for a plate without one) lies over the plate in the
    accent. The Protean's own markings on HeadTop and HeadSide come through the helmet, and those on Tail, TailBehind and TailOversuit
    through the chestplate, in their own colours and its body treatment. They are read off the Protean's
    `HumanoidAppearanceComponent`, which reaches everyone who sees the host, since PVS sends what is inside containers. All these
    layers join the plate's own keys, so they leave with it. A bonded Protean shows no marks.
  - Size (`WGProteanSizeSystem`, client): `WGNanomassComponent.Girth` networks the mass in steps of 5, and
    `WGProteanSystem.SizeAt` turns it into a scale: 88% at 5 mass, whole from 60 to 90, 104% at 100.
  - Creator: `WGProteanLookPicker` has the picks over four dolls: standing, puddle, seed and worn.
  - Sprites are the module's own (`Resources/Textures/_WG/Proteans`), drawn by `Tools/_WG/Proteans/sprites.py`.
- Alerts: a figure that empties shows the mass, on the Protean and wherever its player is. Whoever wears a Protean, bonded or
  not, sees the same figure (`WGProteanSuitMass`), as a suit with `BodyPower` shows no power alert. One alert shows
  the traces, and its description lists those running (`AlertControl.Proteans.cs`). A trace is listed if it has a `name`.
- Harness (`WGProteanHarnessSystem`): a tick after it spawns, a Protean grows a modsuit control unit on its back that
  can't be taken off, with 8x5 Huge storage built in. Whatever bag was there is emptied into it and deleted. It has no
  core: the seed's battery answers `ModSuitGetBatteryEvent`, and `MassPerJoule` turns the suit's drain into mass, so a
  full load lasts about 25 minutes in plates. The one it spawns with holds ten steel sheets. Collapsing drops its
  contents beside the seed, not its modules. While the Protean is cuffed someone else can search it: a verb, 6 s with
  the usual strip warning, opens its storage (`WGProteanHarnessSystem.Search.cs`). Damage the plates stop costs mass too. Running thin retracts them; an EMP
  shuts them off. Chargers do nothing. Armour on a Protean covers only the part hit, as on a wound host
  (`SharedArmorSystem.Proteans.cs`, one marked line in `SharedArmorSystem.cs`), so the pieces never multiply.
- Weave: the jumpsuit slot fills with a layer of the body, so pockets and an ID work without clothes. It draws
  nothing until it is made to look like a jumpsuit through the chameleon menu. Clicking it with a jumpsuit wears that
  instead without emptying the pockets, and the weave comes back when the jumpsuit comes off.
- Plates (`WGProteanPlatesSystem`): a Protean knows Standard, and learns others by absorbing a plating (4 s). Shift
  plate regrows its plates as another one it knows for 10 mass. Civilian plates are kept past the round as a
  persistent flag on the character (`wg-protean-plate:<pattern>`). Platings it spawns with, in its hands or the bag
  the harness empties, are learned when the harness grows (`WGProteanHarnessGrownEvent`). Loadouts that once handed
  out a control unit hand out its plating in hand, to Proteans only (`WGEffectSpeciesProtean`, `loadouts.yml`).
  Everyone else who lost a modsuit gets a matching hardsuit (`hardsuits.yml`): the judge's hardsuit for judges, the
  engineering hardsuit for TSF engineers, the ATU T-23 for Medical Dispatch, the UF-16 from USSP advanced suits
  research, the spationaut and mercenary hardsuits from the ASF Field and Aegis research, grants and armoury, and the PDV's
  CV-53 beside the Rogue plating in the infiltrator's sabotage kit and in the uplink for 50 telecrystals (`uplink.yml`).
- Worn (`WGProteanWornSystem`): a Protean with its plates in offers itself to someone, who gets a yes or no window
  (`WGProteanAskEui`, `WGProteanWornSystem.Offer.cs`). The verb is on anyone with a player and greyed out with the reason
  when it would be refused. On yes the harness moves to the host's back with the Protean riding inside it
  (`WGProteanWornComponent`, `WGProteanHostComponent`), a weave fills an empty jumpsuit slot, and the plates deploy onto
  the host (`ModSuitSystem.DeployAll`), unless the Protean is thin. Sealing them is one more press, by either: both of them
  can run the suit (`ModSuitOperatorEvent`). Upkeep and soaked damage still come out of the
  Protean. Running thin or an EMP tells the host as loudly as the Protean, with the suit's broken seal line if they were
  sealed, and they are warned once at 25 mass. While worn it can't climb out as a thing in a bag can
  (`CanEscapeInventory` comes off it and goes back). It lets go whenever it likes, with a second press within 3 s if the
  host is sealed in, before it collapses, and when its host is deleted. However the harness comes
  off the host (the host, a stripper, a forced unequip), the Protean lets go with it and wears it again at the host's
  feet, and a host who was sealed gets the seal's alarm. Deleting a worn Protean deletes its harness and leaves the host as
  they were.
- The host's bag: the harness takes the place of anything with storage on their back. The contents go into the harness's
  storage, never merging into the Protean's stacks, and the bag into a container of its own there
  (`WGProteanWornComponent.BagContainer`). If something doesn't fit, the bag lands at their feet with that in it. When the
  Protean comes off, however it does, whatever is left of those contents goes back where it was in the bag and the bag back
  on the host; one on the floor or in their hands goes back only from within 2 tiles, else the contents land at their feet.
  What the host stored in the harness meanwhile leaves with it. Anything on their back that isn't storage (a jetpack, an oxygen
  tank, a gun), a harness or a bag that won't come off refuses the offer, and the verb says which.
- Hits: 30% (`ControlDamageShare`) of every blow, shot and blast that hurts a host lands on the Protean they wear, driving
  or not. Damage that passes `interruptsDoAfters` false (fire, cold, thin air, bleeding) isn't a hit and isn't shared;
  `BeforeDamageChangedEvent` tells which, as the wound rules drop it. If that collapses it, it lets go first and its seed
  drops beside the host.
- Examine: everyone sees on a host that something in their suit is awake, or while it drives them that the suit is walking.
- Shared protection: cold and vacuum hurt no Protean, worn or not. While worn, it feels the high pressure its host feels
  (`BarotraumaSystem.Proteans.cs`) and is insulated as its host is (`TemperatureSystem.Proteans.cs`), through the host's
  suit and body, no better and no worse; its own clothes count for nothing. It is in the host's air too, in a mech or a
  cryo pod. A rider on a Protean host fares as that host does.
- Binding is a tick box in the offer. A bound Protean doesn't come off like a bag: the host tears it free over 10 s, or
  can't at all while the "A Protean I wear may bind on" consent toggle is on. The toggle is read live, so turning it off gives
  Tear free back at once; the offer, the refusal and the toggle's own text say so. An unbound one comes straight off. A host
  going critical or disconnecting, or the Protean's own player leaving, only clears the binding: the Protean stays on and the
  suit stays sealed.
- Pulled off by others: anyone can take a Protean off a host who can't refuse (`WGProteanSystem.CanRefuse`: cuffed, asleep,
  knocked out or down) in the same 10 s (`TearTime`), bound or not and sealed or not, from the strip menu or with Pull the
  Protean off on the host, which is the only way to a rider inside a Protean host's harness. A bound one doesn't come off
  anyone else.
- Questions: one window at a time, which lapses unanswered after 30 s (`AskTime`). Whoever asks anything is told the answer,
  and a no can't be asked again for 30 s; silence can.
- Contact, only while worn: each part slot the Protean fills with nothing of the host's under it, and the weave, saves
  6% of the Protean's upkeep and of the suit's draw, seals 6% faster and keeps 7% of the Drift off the host. What it comes to
  shows to both on examining the harness, and to the Protean on examining its host. The host feeds it by clicking the harness
  with sheets, ingots or ore, or anything else it can absorb with the Feed verb there; other clicks fit modules or store things.
- Help: for as long as it is worn, its host treats and carries people in 0.8 of the time and works tools at 1.2 speed (one
  marked line in `HealingSystem.cs`), for nothing. The movement assist is a button: 7 s, faster, hands held still and no
  attacking or throwing, 60 s cooldown kept on the Protean across wearings. The host is told, with an alert that counts it
  down. A host's plates show the Protean's accent in their seams and its marks over them.
- A host going down (`IsDown`, below) is told to every rider, and lights its Take control for as long as it lasts.
- Control (`WGProteanWornSystem.Control.cs`, `control.yml`): a worn Protean's Take control drives its host's body.
  A host who is critical, dead, asleep or knocked out (`IsDown`: `SleepingComponent`, which forced sleep brings on, or
  `RMCUnconsciousComponent`) is taken at once (admin log High); a trip, a stun or lying down doesn't count. An awake one
  is asked through the same yes or no window, and a host can Offer control from their own action, which asks the Protean.
  Downed, the body walks and uses its hands until the host is Alive and awake again; critical bodies can't speak or
  emote, a sleeping one can speak, and a dead one only walks, at `ControlDeadSpeed` (half). A lent body stays lent until either side ends it, even if the host goes down. It ends
  when the Protean gives it back (the same Take control, lit, which comes along to the body), the host takes it back (an action on their passenger), the
  Protean runs thin or collapses, leaves or is taken off, or either is deleted. While driving, the Protean pays
  `ControlDownedUpkeep` (0.3 a second) or `ControlConsentedUpkeep` (0.1), on `WGProteanWearableComponent`.
  - How control moves: no mind changes owner. The Protean's mind visits the host (`SharedMindSystem.Visit`), as a
    ghost visits; the host's own mind, if it is in the body, visits a `WGProteanPassenger` inside the body first, so
    the host's player watches from where they stand, hears what is said, can't move, emote or speak aloud, and has
    Take back control. Ending unvisits both, so each player lands in the body their mind owns; the host can't be left
    unattached, and if they come back some other way (a revival prompt) the next update hands the body back. Mind
    swap (`TransferTo` both ways, as the cortical borer does) was ruled out: it moves ownership, so a deletion or a
    crash mid-swap leaves a mind in the wrong body or a fish. Relaying input (`RelayInputMover`) moves the body but
    can't use its hands.
  - Ghosting while driving, or from a passenger whose host isn't dead, gives the body back instead and returns the
    player to their own body, since ghosting from a critical body would kill the host. A dead host's player may
    ghost out of the passenger and the Protean keeps walking the body; returning to the body takes it back. Worn
    and host deletion run before `MindSystem`'s, so the minds are home before it reacts.
  - A downed body: `MobStateSystem` cancels moving, hands and consciousness for critical and dead mobs. Rather than
    run after it and un-cancel, which would also undo stuns, cuffs and buckles, `MobStateSystem.Proteans.cs` adds one
    check at the top of its `CheckAct` and `CheckConcious` (two marked checks): a critical body that is driven passes
    everything but speech and emotes, a dead one only moving, turning and standing. It is shared and networked, so
    the client predicts the walking. The body stands while driven and lies back down when let go.
  - A sleeping body (`WGProteanWornSystem.Downed.cs`): falling asleep stuns and knocks down with untimed components, so
    those come off while it is driven and go back on if it is let go still asleep; a stun with a timer of its own still
    holds the driver. A knockout's blindness, muteness and deafness go the same way. What `SleepingSystem` itself blocks
    (speech, sight, pointing, hands, unbuckling) it lets through for a driven body (`SleepingSystem.Proteans.cs`).
    Driving never wakes the sleeper: their Wake action is greyed out, their own hand can't shake them, and getting up
    from a bed doesn't. Damage, or someone else's hand, wakes them as ever, and the next tick hands the body back.
  - The host's critical actions (`ControlHiddenActions`: Succumb, Fake death and Last words, and Wolfmed's Let go, Last
    words and Wait as a ghost) are taken off the body each tick it is driven and put back at the end if they still stand.
  - The dying view of a critical or dead host isn't shown to the driver (`WGProteanControlledSystem.HidesDownedView`):
    neither the stock damage overlay nor Wolfmed's dying, dead, arrest, card and synthetic ones. The heartbeat still plays.
  - Consent: a driven body is nobody's to answer for (`WGProteanControlledSystem.IsDriven`). `GenitalConsentSystem` counts
    it as absent and refuses what it does to itself or others, the anatomy panel and its data are kept from the driver,
    and hemophage asks and the Choir get no answer from it. What a player has agreed to is kept on their own body
    (`PlayersBody`, which also covers a focused pet and a passenger), so a driver's saves land on the Protean and a
    passenger's on the host.
  - Word of its own body follows the Protean's player (`WGProteanSeatSystem`), into the host or the pet: the nanomass
    gauge, running thin, plates dropping, an EMP, and being hurt by anything but the shared damage, at most every
    5 s. A driver at 15 mass (`ControlWarnMass`) is warned. A driven Protean host shows its rider's gauge.
  - Tend your host (`DriverActions`) stays on the bar while driving, on the same cooldown.
- The private line (`WGProteanWornSystem.Inside.cs`): for as long as it is worn, a Protean and its host talk over the
  collective mind channel (`+`, mind `WGProteanInside`), from a focused pet too. While the Protean drives, the other end
  is the passenger, and anything they say or whisper goes down it. `ChatSystem` hands such messages over before it
  does anything with them, so only those two hear it, not ghosts or admins, and no emote slips out. It goes in the admin
  log as chat. A hivemind either of them has keeps its key, and has the bare `+` back when the Protean leaves.
- Abilities (`WGProteanAbilitiesSystem`, `abilities.yml`), each paid in mass on its own cooldown, kept on the Protean
  (`WGProteanAbilitiesComponent.Ready`). The attacks are six actions a Protean always has (`Actions`), so they keep their
  places on its bar: worn, they act from the host; unworn, from its own body, whose hands then have to be free
  (`SetWorn`). They don't work in its seed, in another shape or inside something (`ActsFrom`), or while the body they
  act from is dead or cuffed (`TryAttackFrom`). While its host's plates are out they won't spend below `PlateReserve` (20).
  - Spit (10 Blunt for 2) and Caustic shot (9 Caustic, 2 Blunt for 5). Shots ignore host and harness.
  - Throw plate (12 Blunt for 8, every 8 s) needs a plate out, its own or its host's, and leaves the target at 40% speed
    for 4 s. `plateShots` in `mobs.yml` changes it by pattern: Volta adds 14 Heat, Rogue throws six 4 Blunt pellets that
    don't stick, and Security and Head of Security drain 30 stamina in place of the slowdown. The button's description
    says which (`DescribePlateShot`).
  - Alloy whip, in a free hand (8 Slash, reach 2.5, 30 s, can't be let go, gone when the Protean is put on or leaves).
    Every 5 s a hit pulls its target up to 2 tiles closer, or drops what they hold if they are within 1.5
    (`WGProteanWhipSystem`).
  - Shed a double (the holo projector's decoy, 15 s, pops when struck) and Loose a biter (set on one creature, ignores
    the host, 20 s).
- Worn only: Fetch sends a fifth of the mass rolling to an item and back to the host's hands. The mass rejoins, or spills
  as slurry if the blob is destroyed. Tend your host (`WGProteanAbilitiesSystem.Tend.cs`) draws one lodged object out and
  eats it, then slows bleeding and closes 15 wound damage: 15 mass and 60 s if it closed anything, 5 and 15 s if it only
  drew, nothing if there was neither. Use console presses a console the host stands at (1.5 m) as the Protean, so power,
  locks, company and its own ID decide whether it opens, and a helm makes it the pilot. `WGProteanReachSystem` keeps what
  it has open in reach while the host stands by it, consoles and the host's own gear alike. Blobs and biters stay awake on
  their errand (`NPCSystem.Sleep.cs`).
- Sounds (`WGProteanSoundSystem`, `sounds.yml`): what each `WGProteanSound` plays, at volumes matched by ear-weighted
  loudness. Each is played where the thing happens, for anyone in earshot.
- A Protean wearing a Protean, one level only. The host's back holds its own harness, so the rider's harness goes into
  a container in the host's (`WGProteanWornComponent.StackContainer`) with the rider inside it, as usual. Unequipped,
  that harness has no wearer, so the rider's plates stay in and there is no weave on the host and no contact. The rider
  keeps its worn abilities and assist, acting from the host, and can run the host's suit. With no contact, it keeps no
  Drift off them. Each keeps its own mass and upkeep; the host feeds the rider by using material on its own
  harness, which then doesn't store it, and opens the rider's storage with a verb on it. The rider's harness is two
  containers deep, so `WGProteanControlledSystem` makes it reachable for the host alone, and refuses to let it be pulled
  out by that. A worn Protean can't take a rider and a Protean carrying one can't be worn or
  change form (`wg-protean-stack-worn`, `wg-protean-stack-carrying`). Binding works as on any host, and the tear-free
  verb is on the host's own harness. The rider leaves the usual ways and also when the host collapses (it stands up in its own
  harness beside the seed), when the host is deleted, and when the host's harness is forced off or deleted. Shifting
  the host's plates replates the harness in place, so the rider stays. Deleting the rider deletes its harness.
- Guns: a Protean fires light guns as anyone does. A heavy one (wielded in both hands, or Large and up) kicks mass loose as
  slurry, in one to three blobs on clear tiles one to three away (`WGNanomassSystem.Splatter.cs`), by what it fires: 0.04 for each point of damage, pellets and the gun's modifier counted and damage to
  structures not, at least 0.25, and at least 3 for anything with a warhead. Beams and bolts count like bullets. One too
  thin to spare it can't fire (`SelfBeforeGunShotEvent`).
- Ship work (`WGProteanWorkSystem`, `WGProteanWorkComponent`, `work.yml`): four actions, granted once and the same worn and
  unworn. A worn Protean works from where its host stands, whatever state the host is in, and keeps all but Fold down on
  the body while it drives. Unworn it has to be able to interact.
  - Plug a breach (`WGProteanPlugSystem`): 4 s and 15 mass on a hole or lattice with hull on two of its sides, or on a floor
    with a side open to space, such as where a wall was. Not a planet's ground, nor under a sky with air. Over a hole it
    lays the tile `WGProteanPatch`, which can be walked on; the entity of the same name on it closes the
    sides that face space (`AirtightSystem.Proteans.cs`), worked out again each second. Plating goes straight over it
    (`wgAlsoOnTurf`). It ends when a floor lies there and no side is open, when something else holds the open sides, when a
    blast does 30 damage, or after 10 minutes, with a warning to everyone near every 20 s of the last one. However it goes,
    its tile becomes what was there before. Any Protean draws one in, by the action or a verb, in 2 s for 10 mass.
  - Feel it out (`WGProteanFeelSystem`): 2 s, free. On a door, the air in the tile past it and roughly how many of the living
    have moved there meanwhile, in sight of that tile; someone standing still isn't felt. On an item or furniture, its
    materials and the mass they come to.
  - Eat (`WGProteanChewSystem`, `appetite.yml`): loose material as Absorb takes it, which a worn Protean can't otherwise
    reach, or furniture, also by the Take a bite verb, 10 mass every 2 s. `WGProteanAppetitePrototype.Dishes` lists the
    families it may eat and their materials: tables, racks, seats, shelves, closets and lockers, machine and computer
    frames, and destroyed machines. It refuses what holds anything, has someone buckled to it, is locked, belongs to a
    station or outpost, or is within 7 tiles of a trader. A bitten thing says so on examine and can't be deconstructed. On a
    ship with an owner, unless the Protean or its host is crew, everyone aboard is told, at most every 30 s. Each thing
    begun and finished is logged at Medium.
  - Fold down (`WGProteanFoldSystem`, `WGProteanFoldedComponent`): 3 s, with at least 25 mass, unworn, uncuffed, with no pet
    out and no rider. It goes through a collapse with its mass taken out first and put back after (`EnterSeed`), so
    clothes and stored things drop and nothing spills. It speaks only in a whisper, has no rebuild clock and isn't killed or
    down for an objective or a warrant. Standing up takes 5 s and 10 mass, brings its damage back and can't be done inside a
    locker or crate.
- Hunger (`WGProteanHungerSystem`): below 40 mass it tells itself something every 3 to 5 minutes about a thing within 4 tiles
  it can see (`Cravings`), or an idle thought, and stops once thin. The first time in a round it takes in each material it
  is told the taste (`WGNanomassSystem.Taste.cs`).
- The Coda: a Protean feels 60% of the Drift it would (`WGDriftResistEvent`, raised by `WGLatticeSystem.Felt.cs`), and
  its host keeps off 7% for each slot the Protean covers on bare skin (`HostDriftPerContact`). It can't say "Coda" either.
- Forms (`WGProteanFormsSystem`), each 5 mass, plates in and suit off first. What it holds stays behind, and so does what
  it carries in the harness, other storage it wears, pockets, belt and suit storage, but for 8 cells of Small items, the
  smallest first (`CarrySize`, `CarryCells`). The button that made the shape is on the shape, lit, and changes it back.
  Puddle: a polymorph into the small slime or spill the player picked, slow, able to crawl vents and to seep under an
  adjacent door, which never opens. That takes 5 s, or 12 if the ID on the body couldn't open the door. Welded doors stop
  it, and so do doors made to hold people: `cellDoors` in `mobs.yml`, brig access, or a timer linked to the door. The body waits
  paused, so the form charges its upkeep, a sixteenth while a puddle; running thin gathers it back. A form that is
  eaten, recycled or deleted brings the body back where it was, with the mind, and collapses it into its seed.
  Damage goes in and out by share: a shape at what takes it down equals the body at 75, and only what changed while in
  the shape comes back, so changing heals nothing (`CarryInto`, `CarryBack`; the polymorphs transfer none themselves).
  An animal shape loses its breath, hunger and thirst and feels no low pressure or cold, as the body doesn't.
  Animals: ten small mobs through polymorph, picked on the harness's radial menu. Objects: the chameleon projector's
  disguise, through a hidden `WGProteanMimicProjector` spawned into a container on the Protean, so breaking a copy
  removes only the copy's own actions; never a person, not from inside a container, its surface crawls on close
  examine, and a touch, damage, or an attack, shot or throw of its own breaks it and staggers the Protean. A change that would be refused costs nothing.
- Sludge pet (`WGProteanPetSystem`, `WGProteanPetsComponent`, `pets.yml`): any Protean, worn or not, splits off a small
  sludge mob carrying 15 mass, one at a time. It follows the Protean, or the host it rides (HTN follow, awake through
  `NPCSystem.Sleep.cs`), and costs 0.02 mass a second. One action splits it off and, lit and renamed while one is out, recalls it. Focus is on the bar while one is. A recalled pet rolls back to rejoin, or dissolves it after 5 s if it
  can't get there; either way the mass comes back. It also dissolves back when the Protean runs thin, or when it is
  more than 30 tiles away or on another map (a form's paused body counts). Collapse or deletion of the Protean, or the
  pet being destroyed, spills its mass as slurry. It has one hand (`GiveHands`) and is clumsy, as clowns are, so a player
  focused on it can pick up, carry and use things, guns at their own risk: one going off in its hand nearly destroys it.
  Its NPC only follows. It reaches nobody's harness, and wears a hat in its head slot (Smile's inventory and head
  displacement), put on through the strip menu. What it holds and wears drops where it is however it ends. It has
  the Protean's body colour and look, with the accent in its light. It starts out humming (`WGProteanHum` accent); Speak
  plainly, an action on the pet, switches to plain speech in the Protean's languages and back. Focus moves the player into it with `MindSystem.Visit`: the mind stays owned by the body,
  which stays where it is, worn or standing, and is marked `WGProteanAwayComponent` while the player is connected: no SSD
  icon, and an examine line saying their attention is elsewhere. Nobody is in it, though, so `SSDIndicatorComponent.IsSSD`
  stays true for everything else that asks, such as consent checks and mail. A worn Protean's binding holds. The pet's Return action
  un-visits. A pet that ends for any reason un-visits before `MindSystem` sees it go (which would otherwise take a
  still-visiting mind out of the body), so a destroyed pet always sends the player back; collapse and deletion of the
  body end the pet first, so the seed or ghost rules apply as usual. Ghosting from the pet un-visits too (`GameTicker.OnGhostAttempt`). Splits and focus swaps are admin
  logged. The sprite is the baby slime from `Mobs/Aliens/slimes.rsi` (CC-BY-SA-3.0, tgstation) in grey.
- Bonded Proteans (`WGProteanBondedSystem`, `bonded.yml`): the luxury modsuit, bought in the creator (below). Players and
  logs read "bonded", as do the code and prototype IDs.
  `WGBondedHarness`, a child of the Protean harness, spawns `MobWGProteanBonded` into its rider slot at map init. The mob is
  `BaseMobWGProteanBody` only (`mobs.yml` splits the body from the player layer in `BaseMobWGProtean`): no plates to
  learn, no abilities, forms, pets, actions, mind or binding. The harness is a plain modsuit for whoever wears it, who
  becomes its `Host` and so feeds it by using material on it (`OnHostFeeds`, now ordered before storage). Upkeep is
  the usual 0.05 a second with plates out and a sixteenth with them stowed (`Pooled`); the suit draws a fifth more
  (`massPerJoule` 1/5000). Thin drops the plates and tells the wearer. At 0 mass it collapses in place
  (`WGProteanCollapseSystem.Bonded.cs`): suit off, plates in, the seed stays in the body and the body in the harness,
  and the suit gets no power, until the wearer feeds it to 40; it never rebuilds by itself. A starvation counts as
  neglect (`WGProteanBondedHarnessComponent.NeglectCollapses`, `WGProteanBondedNeglectedEvent`) only if it had been thin for
  60 s and its buyer was the last to wear it (`WGProteanBondedNeglectAttemptEvent`), so an EMP, a beating or a thief, even
  one who drops it, doesn't count. A buyer who puts it back on after someone else has 60 s before it can. The wearer is told of an EMP. A shield built into the plates (Aegis) costs the Protean behind it 0.2
  mass a point stopped, as the plates do, and stops nothing while it is thin (`WGEnergyShieldStoppedEvent`).
  - Framing is stapled: a damper in its seed. Examine says so, with its mass or its rebuild progress, and an extra line
    for a Protean. Its accent is a flat grey-white, so a wearer's plates show grey seams. They flicker while it is
    hungry (below 25; thin itself drops the plates), or only dim with reduced motion
    (`WGProteanPlateGrowthSystem.SeamGlow`; `WGProteanBondedComponent.Hungry` is networked).
  - Voice (`WGProteanBondedSystem.Voice.cs`): it reacts to being worn or taken off, fed, going hungry (below 25), thin,
    collapsing, reforming, its wearer being hit for 5 or more, vacuum around its wearer, and now and then while worn.
    It answers with sounding emotes (Squish, Bubble, Pop, Sigh, Gasp; lists on `WGProteanBondedComponent`), each kind
    20 s apart and any two 2 s apart, and with a 30% chance one short fixed line, no more than one every 4 minutes.
    There is no darkness reaction: nothing cheap measures light server-side. Starved twice, its idle sounds are only Sigh
    and Gasp and it speaks 5% of the time; it recovers as starvations come off. The wearer can quiet it with a verb, for
    the round: no idle, vacuum, hurt or reach sounds.
  - Reach for it (`WGProteanBondedSystem.Reach.cs`): a verb on the harness for its wearer, or for a player
    Protean on a loose harness or on whoever wears it, over 2 s. It answers with the Reached reaction, or not at all if it
    just reacted, and about half the time once it has starved; nothing else changes.
  - Guardrails: it never leaves the harness, so nothing reaches it on the map; it has no mind, and at map init every
    consent toggle is set off on it, because a mob without `ConsentComponent` consents to everything. It is immune to
    pressure and temperature while bonded, as a contained mob otherwise feels the tile's air and vacuum would wear it down.
  - Freeing (`WGProteanBondedSystem.Staple.cs`): a player Protean's Pull the staple verb, on a bonded harness nobody wears,
    takes 60 s, or 6 s if the Protean inside has collapsed, with the harness shaking and everyone near told. One that
    hasn't collapsed spills its mass and does, which is no neglect. The mob loses its marker and gets the player layer from `MobWGProtean`, a ghost role and an ordinary
    collapse into its own seed, wearing the harness as its own (`ReleaseBonded`). `WGProteanBondedFreedEvent` goes out on
    the harness and as a broadcast; admin log High.
- Buying a bonded suit (`WGBondedSuitSystem`, `ServerPreferencesManager.BondedSuit.cs`, `bonded_shop.yml`): its own
  Bonded suit tab in the creator, after Augments (`WGBondedSuitEditor`, added by `HumanoidProfileEditor.BondedSuit.cs`), in
  the augments' cards and bill. Proteans see one line saying they grow their own.
  - Paid once, like augments: the profile's `BondedSuit` (`WGBondedSuit`) holds what the creator asks for (`Wanted`,
    `Plates`, the starting `Plate`) and what the server says is owned (`Owned`, `OwnedPlates`, `Modules`, `Neglect`), found
    (`Found`, `FoundPlates`) and last lost (`Lost`).
    `SettleBondedSuit` runs after `SettleAugments` on a client save: what is owned only comes from the stored profile;
    a suit or plate no longer asked for sells back for `WGAugmentRules.RefundPercent`, less a third for each starvation, and
    for nothing if it was found; then one asked for is bought
    from the bank or dropped, and a dropped purchase validates the profile again so its loadout goes too. Prices are
    the owner's, in `WGBondedSuitShop`: 800,000 with Standard, 150,000 a civilian plate, and by tier a faction plate:
    400,000 for Volta, Varyag, Mercenary and ASF Field, 600,000 for Rogue, 800,000 for Zastavnik and ASF Aegis.
    Antagonist plates are not sold. Stored in the `bonded_*` columns (migrations `WolfgateBondedSuit`,
    `WolfgateProteanReview`).
  - Not sold in the round (`WGBondedSuitSystem.InRound.cs`): a character slot counts from its spawn until the round
    restarts, whether it is then dead, ghosted, in cryo, disconnected or back in the lobby, as its harness can still be
    worn or taken and is saved on the scoreboard. `Settle` then keeps everything owned, pays nothing and saves the rest;
    buying still works. The player is sent their slots (`WGBondedSuitInRoundEvent`), and the tab locks what is owned.
  - One bill: a save settles augments first and the suit from what they left, so both tabs show and check the sum
    (`WGBondedSuitRules.CreatorBill`, `WGCreatorBill.Covered`).
  - Brought in from a back loadout at price 0, gated by `WGOwnsBondedSuitLoadoutEffect`: `WGLoadoutBondedHarness` in
    `ContractorBackpack` only, for the roles of no faction, and one loadout per faction plate listed only by that
    faction's groups (TSF, USSP, PDV and ASF). The Mercenary plate is in `MercenaryBackpack`, shown to contractors and
    mercenaries. The TSF's and PDV's civilians dress from those shared groups, so `factionRoles` on the plain loadout
    refuses them, with the reason on its tile, and each has its faction's plate in `MercenaryBackpack` as a loadout
    hidden from every other role (`WGLoadoutBondedHarnessVoltaCivilian`, `WGLoadoutBondedHarnessRogueCivilian`). Companies can't issue one to their ranks (`WGCompanyLoadouts`). Judges
    (`SecurityGuard`, `StationRepresentative`) list none. On spawn the harness takes the
    faction loadout's plate, else the starting plate (civilian or Standard), then the saved modules
    (`ModSuitSystem.TryFitModule`), the neglect count and a serial worked out from the player and slot, so it is the same
    Protean every round, and is marked as the buyer's (`WGBondedSuitOwnerComponent`).
  - One at a time (`WGBondedSuitSystem.OneOut.cs`): while a harness marked as theirs exists, a buyer who spawns gets their
    back group's first free bag instead, with the harness's contents, and is told why. A deleted, freed or lapsed one
    doesn't count, nor one going with a cryo body; one aboard a sold ship is deleted, not copied with it.
  - Faction plates each have something of their own: Volta insulated gauntlets, Varyag flash protection, Mercenary a jump
    jet, Rogue and Zastavnik 20 module room, ASF Field insulation, void boots and 20 room, Aegis those and its shield. The
    creator's cards say what a plate does, read off its prototypes (`WGBondedPlateText`).
  - Change plates (`WGBondedSuitSystem.Swap.cs`): a verb on the harness for its buyer, in the body they spawned in,
    wearing it with the suit off and its plates in, over 5 s. It offers the plates they own that their job's loadouts
    could have brought (`WGBondedSuitRules.RolePlates`), so a faction role never reaches a civilian plate, nor anyone
    another faction's. It goes through `TrySetPattern`; modules that no longer fit drop into the storage.
  - Round end, as augments are kept: a marked harness worn or carried by a played character who is alive, uncuffed
    and in their own body (or ghosted out of it, or asleep in cryo) is saved. Held by its buyer, its modules and
    neglect are written; held by anyone else who wore it for `claimTime` (5 minutes) this round, it is theirs (with the
    plate it wears and its modules), marked as found, and the buyer loses it. If they would gain nothing, as with that plate
    owned already, a Protean, who can't own one, or a judge (`claimBarred`), nobody loses anything.
    Anything else changes nothing, and a harness destroyed in a round doesn't end the purchase. Writes share the augments'
    per-player queue.
  - Saved modules follow the harness (`WGBondedSuitSystem.Modules.cs`): one that comes out leaves the buyer's list at once,
    whoever took it, and a harness destroyed empties the list, so none is both in the world and back next round. New ones
    join it only at a safe round end. A harness put away for good with a cryo body keeps the list, as its modules go too.
  - Each starvation from neglect is written to the buyer's profile; `NeglectLapse` (3) of them lapse the purchase, and freeing
    its Protean loses it. A round it ends held safely by its buyer, neither thin nor collapsed and with no starvation
    counted in it, takes one off, once a round and never below 0. The player is told in chat, and admins see theft,
    lapse and freeing as `WGProtean`. Whatever ends a purchase notes it in `Lost`, plates and all, for staff to restore.
- Staff (`WGProteanStaffSystem`, `WGBondedSuitSystem.Staff.cs`): a Protean category under the admin verbs, and the same in two
  commands. Everything done is logged as High with who did it.
  - `protean <entity> <action>`: `mass`, `collapse`, `rebuild`, `release` (end control), `eject` (the seal alarm, no damage),
    `ride <host>`, `shape` (end a puddle, animal or copy), `unstaple` and `staple`. The entity may be the Protean, its shape,
    seed or harness, or whoever wears it. To put one on someone with the verbs, pick it first, then use the verb on the host,
    whose bag goes into the harness as usual; anything else on their back comes off. `staple` undoes a pull: a new bonded harness with the same plates, modules and contents replaces
    the freed Protean, whose player is ghosted, and its buyer gets the purchase back.
  - `bondedsuit <player> <action> [plates...] [slot=N]`: `show`, `give`, `take`, `restore`, `clear` (starvations) and `bring`
    (hand the harness over now), for a player online or not. What staff give is marked as found, so it can't be sold.
  - The draft rule that goes with them is `WGRuleRoleplayProteans`, listed in the ruleset as Roleplay Rule 9.
- In the setting: Ullman Industries sells bonded suits, and nobody asks where the Proteans come from. The Common Writ makes
  keeping a person a crime (`WGLawUnlawfulKeeping`, in the Bench module) and says no person is unlawful material. The lore
  page is `Resources/ServerInfo/_WG/LoreBook/Peoples/Proteans.md`.
- Synthetic and locked there: `biotypeLocked` on the species makes `WGBiotypeRules.Resolve` ignore a stored Organic,
  and the creator greys out the other button.
- Nanomass is the charge of the seed's battery (0 to 100). `WGNanomassSystem` spends it on upkeep (a full load
  lasts about 33 minutes, 16 times longer as a puddle) and healing (above 30 mass, 30 s after the last hit; three times
  as fast and with no wait for 15 s after being fed, `WGNanomassSystem.Fed.cs`),
  sheds it as `WGProteanSlurry` on the floor under it when hurt, even while carried (0.3 a point), burns it on an EMP
  (10 heavy, 5 light, and a knockdown; the seed itself ignores EMPs) and slows the Protean below 5. Falling below 30 is told once. Any Protean takes slurry back by moving onto it or
  standing on it, but not within 5 s of its last hit; a mop destroys it in 2 s (`WGNanomassSystem.Mop.cs`).
- It eats: the Absorb verb on anything whose materials are in the `WGProtean` diet (`nanomass.yml`), in bites
  of 25 mass a second until it is full, the item is gone or it moves or is hit (ten steel sheets fill an empty body);
  someone else can Feed it the item in
  their hand over 3 s, like force-feeding a drink, which speeds up its healing. Food goes in too, for half a point of mass and no
  healing. Another Protean can Share mass (empty hand, 3 s, `WGNanomassSystem.Share.cs`): up to 10 at a time, never
  below the giver's 15 reserve, which speeds up healing as feeding does, or into a collapsed Protean's seed
  towards its reform. Living things show the verb too, so the refusal can be read. It refuses the living, containers holding things, paid
  augments, keys, IDs and money, MODsuit modules and platings (any `ModsuitPlating*` or `WGModsuitPlating*` tag), and anything anchored
  or with a static body. Plasteel, glass, silver or gold, plasma and uranium leave a ten-minute trace
  status effect (`WGProteanTraceComponent`): Hardened takes 0.8 damage, Surging heals three times as fast and
  takes 1.5 Heat, Self-sustaining halves upkeep and glows, Limber halves how long changing plates takes, Conductive
  cuts what the harness draws.
- No augments: `WGNoAugmentsComponent` (Augments module) closes every slot in the creator, shows why on the
  Augments tab and makes autosurgeons refuse. No surgery: `WGProteanSystem` strips `SurgeryTargetComponent`, which
  every surgery and the autodoc need, and answers a surgical tool with `wg-protean-surgery-refuse`.
- No hardsuits, as a joke: anything tagged `Hardsuit`, or attached to such a suit, is refused on
  `IsEquippingAttemptEvent`, whoever is dressing the Protean. The line shows above the Protean, not at the cursor:
  `InventorySystem.WgEquipRefusalOnMob` (marked calls in `InventorySystem.Equip.cs` and the strip menu). Forced equips (job loadouts) skip that event; the
  harness PR handles loadouts.

Entry points: `WGProteanSystem` (shared: surgery, hardsuits, examine, seed EMP, thin slowdown) on
`WGProteanComponent`; `WGNanomassSystem` (server: everything that moves mass; `GetMass`, `SetMass`, `TryAbsorb`,
`SpillSlurry`, `Reclaim`) on `WGNanomassComponent`; `WGProteanCollapseSystem` (`TryCollapse`, `Reform`);
`WGProteanLookSystem` (profile look, `Shimmer`); `WGProteanHarnessSystem` (`GetHarness`);
`WGProteanPlatesSystem` (`TryLearn`, `TryShift`); `WGProteanBondedSystem` (`React`, `CanFree`, `StartFree`, `TryFree`,
`TrySetPattern`, `GetModules`, `IsFed`, `StartReach`); `WGBondedSuitSystem` (`Outfit`, `Outstanding`, `SaveAllAtRoundEnd`, `InRound`,
`TrySwap`) and `WGBondedSuitRules` (`Settle`, `Bill`, `CreatorBill`, `RolePlates`, `Validate`, `Lost`, `Restored`); `WGProteanStaffSystem` (`Do`, `ProteanOf`); `WGProteanWornSystem` (`TryWear`, `Leave`, `Contact`, `TryStartControl`, `EndControl`); `WGProteanFormsSystem` (`TryPuddle`,
`Gather`, `FinishSeep`, `TrySelectAnimal`); `WGProteanWorkSystem` (`Body`, `TryBody`), `WGProteanPlugSystem` (`StartPlug`, `Lay`, `PatchOn`,
`Refusal`), `WGProteanFeelSystem` (`StartFeel`), `WGProteanChewSystem` (`StartEat`, `TryBite`, `DishOf`), `WGProteanFoldSystem` (`TryFold`, `TryUnfold`); `WGProteanPetSystem` (`TrySplit`, `Recall`, `TryFocus`, `Unfocus`, `Dissolve`); `WGProteanDietPrototype` (`wgProteanDiet`) and
`WGProteanTraceComponent` for what materials give. Prototypes: `species.yml` (species, speech verb, damage set),
`body.yml` (body, parts, seed), `mobs.yml` (mob and creator dummy), `nanomass.yml` (diet, slurry, traces, alerts),
`collapse.yml` (lurch, Freshly reformed, the shimmer emote), `control.yml` (driving the host: actions, passenger, the private line), `harness.yml` (harness, weave), `bonded.yml` (the bonded harness and its Protean), `bonded_shop.yml` (its prices, loadouts and display stand-ins), `hardsuits.yml` (hardsuits
for those who lost a modsuit), `worn.yml` (actions, the consent toggle), `forms.yml` (puddles, animal polymorphs, form
actions), `pets.yml` (the sludge pet, its actions, the hum accent), `shaders.yml`, `loadouts.yml` (the Protean-only loadout gate), `guidebook.yml`, `wolfmed.yml` (excused from Wolfmed's wound host
check). A Protean is never rolled as a medical bounty patient: hurt, it would collapse to its seed.
Every tuning number is a DataField on those components or prototypes. Strings are in
`Resources/Locale/en-US/_WG/Proteans`: `proteans.ftl`, `worn.ftl`, `fighting.ftl`, `work.ftl` (ship work and hunger), `look.ftl`, `bonded.ftl` and `staff.ftl`; groups the owner hasn't seen are headed as drafts.

Absorbing, feeding, collapsing, reforming and every take, ask, offer, answer and release of control go in the admin
log as `WGProtean`. Tests: `ProteanBodyTest` (body, damage, biotype, augments,
hardsuits) and `ProteanNanomassTest` (upkeep, absorbing and refusals, feeding, slurry, traces, EMP)
`ProteanCollapseTest` (collapse, the collapsing event, reform, how hurt it stands up, feeding a rebuild, self-reform with and without a player, ghosting and
coming back, a held seed and its limit across collapses, drawing slurry, a lost seed, a seed down a chasm, the profile fields),
`ProteanHarnessTest` (harness, its steel, spilling on collapse, searching a cuffed one, weave, power, plates),
`ProteanWornTest` (offers, wearing, leaving, the host's bag, climbing out, binding, being pulled off, shared hits, collapsing on a host, feeding through the harness, warnings,
contact, the movement assist, shared protection), `ProteanRespawnTest` (what a collapse does to the respawn wait), `ProteanAbilitiesTest` (the abilities worn and unworn, a host dead or cuffed, plate shots, the whip's catch, tending, the plate reserve),
`ProteanPetTest` (split, follow, recall, a destroyed pet's slurry, focus and its returns, a hat, its hand, dropping its
things, accent and speech, the body awake meanwhile), `ProteanControlTest` (a critical host, a dead host walking slower,
sleeping and knocked-out hosts, critical actions, the hidden view, the private line, a driver's warnings and tending,
release, ask and take back, offer, upkeep and shared damage, running thin, collapsing, leaving, host deletion),
`ProteanConsentTest` (consent checks and settings while driven and from a pet), `ProteanStackTest` (a Protean wearing a
Protean, its rider's storage, line and gauge), `ProteanBondedTest` (the bonded harness worn, upkeep and thin, feeding,
collapse and reform, what counts as neglect, its neglected and hushed voice, the Aegis shield's cost, examine, reactions,
reaching for it, seams, freeing, consent and verbs), `ProteanBondedShopTest`
(buying and selling back, no selling in the round, the shared bill, the loadout gate, each role's plates and judges,
spawning, one at a time, a sold ship, plate cards, changing plates, round-end saving, theft and what it sells for, a judge or
Protean holder, modules that follow the harness, neglect, freeing, the profile and database) with
`BondedSuitSettleTest` in `Content.Tests`, `ProteanStaffTest` (what staff do to a suit and to a body, and the staple put back), `ProteanFormsTest` (puddle, what a shape carries, the button back, seeping and cell doors, animals and what they don't feel, damage
carried, what breaks a copy), `ProteanWorkTest` (a patch holding air, ending and refused, worn work, feeling a door and an
item, eating furniture and the whole menu, folding down, hunger's thoughts), `ProteanLockTest` (no spawnable control unit but the bonded harness, every one migrates, no
gear hands one out but the bought bonded harness) and `ProteanKilledTest` (a collapse completes a kill objective, and pays
a shipbreaker warrant once it has stayed down).

A new species makes `WolfmedRangeMapTest` fail until the range map is regenerated (`WolfmedRangeMapGenerator`,
explicit, with `WOLFMED_RANGE_OUT` set).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Proteans/AirtightSystem.Proteans.cs`](AirtightSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/BarotraumaSystem.Proteans.cs`](BarotraumaSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/HealingSystem.Proteans.cs`](HealingSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/RespawnSystem.Proteans.cs`](RespawnSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/ServerPreferencesManager.BondedSuit.cs`](ServerPreferencesManager.BondedSuit.cs)
- [`Content.Server/_WG/Proteans/TemperatureSystem.Proteans.cs`](TemperatureSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitOwnerComponent.cs`](WGBondedSuitOwnerComponent.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitStore.cs`](WGBondedSuitStore.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.cs`](WGBondedSuitSystem.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.InRound.cs`](WGBondedSuitSystem.InRound.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.Modules.cs`](WGBondedSuitSystem.Modules.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.OneOut.cs`](WGBondedSuitSystem.OneOut.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.Staff.cs`](WGBondedSuitSystem.Staff.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.Swap.cs`](WGBondedSuitSystem.Swap.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.cs`](WGNanomassSystem.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Fed.cs`](WGNanomassSystem.Fed.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Mop.cs`](WGNanomassSystem.Mop.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Share.cs`](WGNanomassSystem.Share.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Splatter.cs`](WGNanomassSystem.Splatter.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Taste.cs`](WGNanomassSystem.Taste.cs)
- [`Content.Server/_WG/Proteans/WGProteanAbilitiesSystem.cs`](WGProteanAbilitiesSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanAbilitiesSystem.Tend.cs`](WGProteanAbilitiesSystem.Tend.cs)
- [`Content.Server/_WG/Proteans/WGProteanAskEui.cs`](WGProteanAskEui.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.cs`](WGProteanBondedSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.Reach.cs`](WGProteanBondedSystem.Reach.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.Staple.cs`](WGProteanBondedSystem.Staple.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.Voice.cs`](WGProteanBondedSystem.Voice.cs)
- [`Content.Server/_WG/Proteans/WGProteanChewSystem.cs`](WGProteanChewSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanCollapseSystem.Bonded.cs`](WGProteanCollapseSystem.Bonded.cs)
- [`Content.Server/_WG/Proteans/WGProteanCollapseSystem.cs`](WGProteanCollapseSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanFeelSystem.cs`](WGProteanFeelSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanFoldSystem.cs`](WGProteanFoldSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanFormsSystem.cs`](WGProteanFormsSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanFreedComponent.cs`](WGProteanFreedComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanGlowComponent.cs`](WGProteanGlowComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanHarnessSystem.cs`](WGProteanHarnessSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanHarnessSystem.Search.cs`](WGProteanHarnessSystem.Search.cs)
- [`Content.Server/_WG/Proteans/WGProteanHeldComponent.cs`](WGProteanHeldComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanHungerSystem.cs`](WGProteanHungerSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanLookSystem.cs`](WGProteanLookSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanPetSystem.cs`](WGProteanPetSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanPlatesSystem.cs`](WGProteanPlatesSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanPlugSystem.cs`](WGProteanPlugSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanSeatSystem.cs`](WGProteanSeatSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanSlurryComponent.cs`](WGProteanSlurryComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanSoundSystem.cs`](WGProteanSoundSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanStaffCommands.cs`](WGProteanStaffCommands.cs)
- [`Content.Server/_WG/Proteans/WGProteanStaffSystem.cs`](WGProteanStaffSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanWhipComponent.cs`](WGProteanWhipComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanWhipSystem.cs`](WGProteanWhipSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanWorkSystem.cs`](WGProteanWorkSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.Control.cs`](WGProteanWornSystem.Control.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.cs`](WGProteanWornSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.Downed.cs`](WGProteanWornSystem.Downed.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.Inside.cs`](WGProteanWornSystem.Inside.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.Offer.cs`](WGProteanWornSystem.Offer.cs)

### Shared

- [`Content.Shared/_WG/Proteans/HumanoidCharacterProfile.BondedSuit.cs`](../../../Content.Shared/_WG/Proteans/HumanoidCharacterProfile.BondedSuit.cs)
- [`Content.Shared/_WG/Proteans/HumanoidCharacterProfile.Proteans.cs`](../../../Content.Shared/_WG/Proteans/HumanoidCharacterProfile.Proteans.cs)
- [`Content.Shared/_WG/Proteans/InventorySystem.Proteans.cs`](../../../Content.Shared/_WG/Proteans/InventorySystem.Proteans.cs)
- [`Content.Shared/_WG/Proteans/MobStateSystem.Proteans.cs`](../../../Content.Shared/_WG/Proteans/MobStateSystem.Proteans.cs)
- [`Content.Shared/_WG/Proteans/SharedArmorSystem.Proteans.cs`](../../../Content.Shared/_WG/Proteans/SharedArmorSystem.Proteans.cs)
- [`Content.Shared/_WG/Proteans/SleepingSystem.Proteans.cs`](../../../Content.Shared/_WG/Proteans/SleepingSystem.Proteans.cs)
- [`Content.Shared/_WG/Proteans/WGBondedSuit.cs`](../../../Content.Shared/_WG/Proteans/WGBondedSuit.cs)
- [`Content.Shared/_WG/Proteans/WGBondedSuitRules.cs`](../../../Content.Shared/_WG/Proteans/WGBondedSuitRules.cs)
- [`Content.Shared/_WG/Proteans/WGBondedSuitShopPrototype.cs`](../../../Content.Shared/_WG/Proteans/WGBondedSuitShopPrototype.cs)
- [`Content.Shared/_WG/Proteans/WGNanomassComponent.cs`](../../../Content.Shared/_WG/Proteans/WGNanomassComponent.cs)
- [`Content.Shared/_WG/Proteans/WGOwnsBondedSuitLoadoutEffect.cs`](../../../Content.Shared/_WG/Proteans/WGOwnsBondedSuitLoadoutEffect.cs)
- [`Content.Shared/_WG/Proteans/WGProteanAbilitiesComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanAbilitiesComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanAbsorbDoAfterEvent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanAbsorbDoAfterEvent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanAppetitePrototype.cs`](../../../Content.Shared/_WG/Proteans/WGProteanAppetitePrototype.cs)
- [`Content.Shared/_WG/Proteans/WGProteanBondedComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanBondedComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanControlledComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanControlledComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanControlledSystem.cs`](../../../Content.Shared/_WG/Proteans/WGProteanControlledSystem.cs)
- [`Content.Shared/_WG/Proteans/WGProteanCVars.cs`](../../../Content.Shared/_WG/Proteans/WGProteanCVars.cs)
- [`Content.Shared/_WG/Proteans/WGProteanDietPrototype.cs`](../../../Content.Shared/_WG/Proteans/WGProteanDietPrototype.cs)
- [`Content.Shared/_WG/Proteans/WGProteanDormantComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanDormantComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanEvents.cs`](../../../Content.Shared/_WG/Proteans/WGProteanEvents.cs)
- [`Content.Shared/_WG/Proteans/WGProteanFormsComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanFormsComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanHarnessComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanHarnessComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanPartComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanPartComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanPatternsComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanPatternsComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanPetsComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanPetsComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanReachSystem.cs`](../../../Content.Shared/_WG/Proteans/WGProteanReachSystem.cs)
- [`Content.Shared/_WG/Proteans/WGProteanSearcherComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanSearcherComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanSeedComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanSeedComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanSoundsPrototype.cs`](../../../Content.Shared/_WG/Proteans/WGProteanSoundsPrototype.cs)
- [`Content.Shared/_WG/Proteans/WGProteanSystem.cs`](../../../Content.Shared/_WG/Proteans/WGProteanSystem.cs)
- [`Content.Shared/_WG/Proteans/WGProteanTraceComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanTraceComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanWorkComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanWorkComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanWorkEvents.cs`](../../../Content.Shared/_WG/Proteans/WGProteanWorkEvents.cs)
- [`Content.Shared/_WG/Proteans/WGProteanWornComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanWornComponent.cs)

### Client

- [`Content.Client/_WG/Proteans/AlertControl.Proteans.cs`](../../../Content.Client/_WG/Proteans/AlertControl.Proteans.cs)
- [`Content.Client/_WG/Proteans/HumanoidProfileEditor.BondedSuit.cs`](../../../Content.Client/_WG/Proteans/HumanoidProfileEditor.BondedSuit.cs)
- [`Content.Client/_WG/Proteans/HumanoidProfileEditor.Proteans.cs`](../../../Content.Client/_WG/Proteans/HumanoidProfileEditor.Proteans.cs)
- [`Content.Client/_WG/Proteans/UI/WGBondedPlateText.cs`](../../../Content.Client/_WG/Proteans/UI/WGBondedPlateText.cs)
- [`Content.Client/_WG/Proteans/UI/WGBondedSuitEditor.cs`](../../../Content.Client/_WG/Proteans/UI/WGBondedSuitEditor.cs)
- [`Content.Client/_WG/Proteans/WGBondedSuitInRoundSystem.cs`](../../../Content.Client/_WG/Proteans/WGBondedSuitInRoundSystem.cs)
- [`Content.Client/_WG/Proteans/WGProteanAskEui.cs`](../../../Content.Client/_WG/Proteans/WGProteanAskEui.cs)
- [`Content.Client/_WG/Proteans/WGProteanLookPicker.cs`](../../../Content.Client/_WG/Proteans/WGProteanLookPicker.cs)
- [`Content.Client/_WG/Proteans/WGProteanPlateGrowthSystem.cs`](../../../Content.Client/_WG/Proteans/WGProteanPlateGrowthSystem.cs)
- [`Content.Client/_WG/Proteans/WGProteanPlateGrowthSystem.Marks.cs`](../../../Content.Client/_WG/Proteans/WGProteanPlateGrowthSystem.Marks.cs)
- [`Content.Client/_WG/Proteans/WGProteanSeedLightSystem.cs`](../../../Content.Client/_WG/Proteans/WGProteanSeedLightSystem.cs)
- [`Content.Client/_WG/Proteans/WGProteanSizeSystem.cs`](../../../Content.Client/_WG/Proteans/WGProteanSizeSystem.cs)
- [`Content.Client/_WG/Proteans/WGProteanVisualsSystem.cs`](../../../Content.Client/_WG/Proteans/WGProteanVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Proteans/BondedFreedProbeSystem.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/BondedFreedProbeSystem.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanAbilitiesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanAbilitiesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanArmourTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanArmourTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanBodyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanBondedShopTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanBondedShopTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanBondedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanBondedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanCallsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanCallsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanCollapseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanCollapseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanConsentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanConsentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanControlTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanControlTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanFormsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanFormsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanHarnessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanHarnessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanKilledTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanKilledTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanLockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanLockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanLookTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanLookTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanNanomassTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanNanomassTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanPetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanPetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanPopupProbeSystem.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanPopupProbeSystem.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanRespawnTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanRespawnTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanShareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanShareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanStackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanStackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanStaffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanStaffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanWorkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanWorkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanWornTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanWornTest.cs)

### Unit tests

- [`Content.Tests/_WG/Proteans/BondedSuitSettleTest.cs`](../../../Content.Tests/_WG/Proteans/BondedSuitSettleTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Proteans/abilities.yml`](../../../Resources/Prototypes/_WG/Proteans/abilities.yml)
- [`Resources/Prototypes/_WG/Proteans/appetite.yml`](../../../Resources/Prototypes/_WG/Proteans/appetite.yml)
- [`Resources/Prototypes/_WG/Proteans/body.yml`](../../../Resources/Prototypes/_WG/Proteans/body.yml)
- [`Resources/Prototypes/_WG/Proteans/bonded.yml`](../../../Resources/Prototypes/_WG/Proteans/bonded.yml)
- [`Resources/Prototypes/_WG/Proteans/bonded_shop.yml`](../../../Resources/Prototypes/_WG/Proteans/bonded_shop.yml)
- [`Resources/Prototypes/_WG/Proteans/collapse.yml`](../../../Resources/Prototypes/_WG/Proteans/collapse.yml)
- [`Resources/Prototypes/_WG/Proteans/control.yml`](../../../Resources/Prototypes/_WG/Proteans/control.yml)
- [`Resources/Prototypes/_WG/Proteans/forms.yml`](../../../Resources/Prototypes/_WG/Proteans/forms.yml)
- [`Resources/Prototypes/_WG/Proteans/guidebook.yml`](../../../Resources/Prototypes/_WG/Proteans/guidebook.yml)
- [`Resources/Prototypes/_WG/Proteans/hardsuits.yml`](../../../Resources/Prototypes/_WG/Proteans/hardsuits.yml)
- [`Resources/Prototypes/_WG/Proteans/harness.yml`](../../../Resources/Prototypes/_WG/Proteans/harness.yml)
- [`Resources/Prototypes/_WG/Proteans/loadouts.yml`](../../../Resources/Prototypes/_WG/Proteans/loadouts.yml)
- [`Resources/Prototypes/_WG/Proteans/mobs.yml`](../../../Resources/Prototypes/_WG/Proteans/mobs.yml)
- [`Resources/Prototypes/_WG/Proteans/nanomass.yml`](../../../Resources/Prototypes/_WG/Proteans/nanomass.yml)
- [`Resources/Prototypes/_WG/Proteans/pets.yml`](../../../Resources/Prototypes/_WG/Proteans/pets.yml)
- [`Resources/Prototypes/_WG/Proteans/shaders.yml`](../../../Resources/Prototypes/_WG/Proteans/shaders.yml)
- [`Resources/Prototypes/_WG/Proteans/sounds.yml`](../../../Resources/Prototypes/_WG/Proteans/sounds.yml)
- [`Resources/Prototypes/_WG/Proteans/species.yml`](../../../Resources/Prototypes/_WG/Proteans/species.yml)
- [`Resources/Prototypes/_WG/Proteans/uplink.yml`](../../../Resources/Prototypes/_WG/Proteans/uplink.yml)
- [`Resources/Prototypes/_WG/Proteans/wolfmed.yml`](../../../Resources/Prototypes/_WG/Proteans/wolfmed.yml)
- [`Resources/Prototypes/_WG/Proteans/work.yml`](../../../Resources/Prototypes/_WG/Proteans/work.yml)
- [`Resources/Prototypes/_WG/Proteans/worn.yml`](../../../Resources/Prototypes/_WG/Proteans/worn.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Proteans/bonded.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/bonded.ftl)
- [`Resources/Locale/en-US/_WG/Proteans/fighting.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/fighting.ftl)
- [`Resources/Locale/en-US/_WG/Proteans/look.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/look.ftl)
- [`Resources/Locale/en-US/_WG/Proteans/proteans.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/proteans.ftl)
- [`Resources/Locale/en-US/_WG/Proteans/staff.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/staff.ftl)
- [`Resources/Locale/en-US/_WG/Proteans/work.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/work.ftl)
- [`Resources/Locale/en-US/_WG/Proteans/worn.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/worn.ftl)

### Textures

- [`Resources/Textures/_WG/Proteans/actions.rsi/`](../../../Resources/Textures/_WG/Proteans/actions.rsi/)
- [`Resources/Textures/_WG/Proteans/alerts.rsi/`](../../../Resources/Textures/_WG/Proteans/alerts.rsi/)
- [`Resources/Textures/_WG/Proteans/goo.rsi/`](../../../Resources/Textures/_WG/Proteans/goo.rsi/)
- [`Resources/Textures/_WG/Proteans/light.rsi/`](../../../Resources/Textures/_WG/Proteans/light.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_apocryphal.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_apocryphal.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_engineering-responsory.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_engineering-responsory.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_inquisitory.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_inquisitory.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_janitorial-responsory.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_janitorial-responsory.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_leader-responsory.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_leader-responsory.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_medical-responsory.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_medical-responsory.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_praetorian.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_praetorian.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_security-responsory.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/einsteinengines_clothing_nanotrasen_modsuits_security-responsory.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_atmostech.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_atmostech.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_brigmed.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_brigmed.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_captain.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_captain.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_engineer.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_engineer.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_headofsecurity.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_headofsecurity.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_paramedic.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_paramedic.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_researchdirector.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_researchdirector.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_security.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_security.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_standard.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_hands_modsuits_standard.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_atmostech.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_atmostech.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_brigmed.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_brigmed.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_captain.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_captain.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_engineer.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_engineer.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_headofsecurity.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_headofsecurity.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_paramedic.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_paramedic.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_researchdirector.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_researchdirector.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_security.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_security.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_standard.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_head_modsuits_standard.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_atmostech.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_atmostech.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_brigmed.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_brigmed.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_captain.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_captain.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_contractor.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_contractor.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_corporate.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_corporate.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_elite.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_elite.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_engineer.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_engineer.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_headofsecurity.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_headofsecurity.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_loader.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_loader.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_mining.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_mining.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_nct.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_nct.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_paramedic.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_paramedic.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_researchdirector.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_researchdirector.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_security.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_security.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_standard.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_standard.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_syndicate.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_outerclothing_modsuits_syndicate.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_atmostech.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_atmostech.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_brigmed.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_brigmed.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_captain.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_captain.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_engineer.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_engineer.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_headofsecurity.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_headofsecurity.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_paramedic.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_paramedic.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_researchdirector.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_researchdirector.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_security.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_security.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_standard.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/goobstation_clothing_shoes_modsuits_standard.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_mercenary.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_mercenary.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_rogue.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_rogue.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_tsfmc-volta.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_tsfmc-volta.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_ussp-varyag.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_ussp-varyag.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_ussp-zastavnik.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_hands_modsuits_ussp-zastavnik.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_mercenary.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_mercenary.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_rogue.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_rogue.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_tsfmc-volta.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_tsfmc-volta.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_ussp-varyag.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_ussp-varyag.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_ussp-zastavnik.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_head_modsuits_ussp-zastavnik.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_mercenary.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_mercenary.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_rogue.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_rogue.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_tsfmc-volta.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_tsfmc-volta.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_ussp-varyag.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_ussp-varyag.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_ussp-zastavnik.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_outerclothing_modsuits_ussp-zastavnik.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_mercenary.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_mercenary.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_rogue.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_rogue.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_tsfmc-volta.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_tsfmc-volta.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_ussp-varyag.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_ussp-varyag.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_ussp-zastavnik.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/mono_clothing_shoes_modsuits_ussp-zastavnik.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_hands_modsuit.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_hands_modsuit.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_hands_modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_hands_modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_head_modsuit.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_head_modsuit.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_head_modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_head_modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_outerclothing_modsuit.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_outerclothing_modsuit.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_outerclothing_modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_outerclothing_modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_shoes_modsuit.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_shoes_modsuit.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_shoes_modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_asf_clothing_shoes_modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_boots.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_boots.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_chestplate.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_chestplate.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_gauntlets.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_gauntlets.rsi/)
- [`Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_helmet.rsi/`](../../../Resources/Textures/_WG/Proteans/Seams/wg_clowncosmetics_clothing_eva_modsuit_clown_helmet.rsi/)
- [`Resources/Textures/_WG/Proteans/seed.rsi/`](../../../Resources/Textures/_WG/Proteans/seed.rsi/)
- [`Resources/Textures/_WG/Proteans/Shaders/body_pot.swsl`](../../../Resources/Textures/_WG/Proteans/Shaders/body_pot.swsl)
- [`Resources/Textures/_WG/Proteans/Shaders/body_quicksilver.swsl`](../../../Resources/Textures/_WG/Proteans/Shaders/body_quicksilver.swsl)
- [`Resources/Textures/_WG/Proteans/Shaders/body_swarm.swsl`](../../../Resources/Textures/_WG/Proteans/Shaders/body_swarm.swsl)
- [`Resources/Textures/_WG/Proteans/Shaders/grow.swsl`](../../../Resources/Textures/_WG/Proteans/Shaders/grow.swsl)
- [`Resources/Textures/_WG/Proteans/shots.rsi/`](../../../Resources/Textures/_WG/Proteans/shots.rsi/)
- [`Resources/Textures/_WG/Proteans/spill.rsi/`](../../../Resources/Textures/_WG/Proteans/spill.rsi/)
- [`Resources/Textures/_WG/Proteans/whip.rsi/`](../../../Resources/Textures/_WG/Proteans/whip.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/Proteans/Guidebook/Protean.md`](../../../Resources/ServerInfo/_WG/Proteans/Guidebook/Protean.md)
- [`Resources/ServerInfo/_WG/Proteans/Guidebook/Rules/Roleplay/Proteans.md`](../../../Resources/ServerInfo/_WG/Proteans/Guidebook/Rules/Roleplay/Proteans.md)

### Tools

- [`Tools/_WG/Proteans/seams.py`](../../../Tools/_WG/Proteans/seams.py)
- [`Tools/_WG/Proteans/sprites.py`](../../../Tools/_WG/Proteans/sprites.py)

## Non-modular edits

- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml)
  - a Protean's look, accent and puddle with dolls that show them, filled in by HumanoidProfileEditor.Proteans.cs
  - named, as a Protean has no eyes to colour
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - its dolls change with the preview
  - only Proteans have these controls
  - a bought bonded suit stays too, or the import would sell it back
- [`Content.Client/SSDIndicator/SSDIndicatorSystem.cs`](../../../Content.Client/SSDIndicator/SSDIndicatorSystem.cs): a Protean focused on its sludge pet is awake
- [`Content.Client/UserInterface/Systems/Alerts/Controls/AlertControl.cs`](../../../Content.Client/UserInterface/Systems/Alerts/Controls/AlertControl.cs): a Protean's one traces alert lists the traces that are running
- [`Content.IntegrationTests/Pair/TestPair.cs`](../../../Content.IntegrationTests/Pair/TestPair.cs): records a bonded Protean being freed
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - a Protean's accent colour as hex, null for the default, its puddle look and its body look.
  - the bonded suit owned, its plates, the one it starts in, saved modules and neglect, what of it was found, and the last one lost.
- [`Content.Server/_Common/Consent/ConsentSystem.cs`](../../_Common/Consent/ConsentSystem.cs)
  - a driven host, a sludge pet and a passenger aren't the player's own body
  - read by the player, not the body they drive
- [`Content.Server/_Corvax/Respawn/RespawnSystem.cs`](../../_Corvax/Respawn/RespawnSystem.cs): a Protean changing shape hasn't left, and leaving its seed for good keeps the wait its collapse started
- [`Content.Server/Atmos/EntitySystems/BarotraumaSystem.cs`](../../Atmos/EntitySystems/BarotraumaSystem.cs): a worn Protean feels high pressure as its host does
- [`Content.Server/Bed/BedSystem.cs`](../../Bed/BedSystem.cs): a Protean walking a sleeping host out of bed doesn't wake them
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - a host waiting inside their body and the Protean driving it talk between themselves
  - a Protean folded down into its seed has no more voice than a whisper
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
- [`Content.Server/Medical/HealingSystem.cs`](../../Medical/HealingSystem.cs): a worn Protean steadies its host's hands while they treat someone
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs): the bonded suit is bought and sold the same way, from what the augments left
- [`Content.Server/Temperature/Systems/TemperatureSystem.cs`](../../Temperature/Systems/TemperatureSystem.cs): a worn Protean is as insulated as its host
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): what a Protean absorbs, and later its collapses and form changes
- [`Content.Shared/Armor/SharedArmorSystem.cs`](../../../Content.Shared/Armor/SharedArmorSystem.cs): a Protean's armour covers only the part hit
- [`Content.Shared/Bed/Sleep/SleepingSystem.cs`](../../../Content.Shared/Bed/Sleep/SleepingSystem.cs)
  - a Protean driving a sleeping host gets them out of bed
  - the Protean driving a sleeping host talks with their mouth
  - the Protean driving a sleeping host sees through their eyes
  - the Protean driving a sleeping host points with their hand
  - the Protean driving a sleeping host uses their hands
  - a driven sleeper's own hands can't shake them awake
- [`Content.Shared/Inventory/InventorySystem.Equip.cs`](../../../Content.Shared/Inventory/InventorySystem.Equip.cs)
  - a Protean's hardsuit refusal shows above it
  - an item's own reason for staying on was never shown
- [`Content.Shared/Mobs/Systems/MobStateSystem.Subscribers.cs`](../../../Content.Shared/Mobs/Systems/MobStateSystem.Subscribers.cs)
  - a critical host a worn Protean drives still uses their hands
  - a downed host a worn Protean drives still moves
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): plates no longer sold are dropped, and a Protean asks for none
- [`Content.Shared/Strip/SharedStrippableSystem.cs`](../../../Content.Shared/Strip/SharedStrippableSystem.cs): a Protean's hardsuit refusal shows its own line above it
- [`Resources/Prototypes/_Mono/Catalogs/selectable_sets.yml`](../../../Resources/Prototypes/_Mono/Catalogs/selectable_sets.yml): and a hardsuit for anyone who isn't a Protean
- [`Resources/Prototypes/_Mono/Guidebook/rules.yml`](../../../Resources/Prototypes/_Mono/Guidebook/rules.yml)
- [`Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/security_guard.yml`](../../../Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/security_guard.yml)
  - shown, so a guard can pick a hardsuit now the security modsuit is gone
  - the guard's space suit, now the security modsuit is gone
  - the judge's hardsuit, for the Soldat modsuit only Proteans grow now
- [`Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/StationRep/bags.yml`](../../../Resources/Prototypes/_Mono/Loadouts/ColonialOutpost/StationRep/bags.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/MedicalDispatch/bags.yml`](../../../Resources/Prototypes/_Mono/Loadouts/MedicalDispatch/bags.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/MedicalDispatch/role_loadouts_mdd.yml`](../../../Resources/Prototypes/_Mono/Loadouts/MedicalDispatch/role_loadouts_mdd.yml): the contractor outer group plus the ATU tacsuit, now the sanitater modsuit is Protean-only
- [`Resources/Prototypes/_Mono/Loadouts/Mercenary/back.yml`](../../../Resources/Prototypes/_Mono/Loadouts/Mercenary/back.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/outer.yml`](../../../Resources/Prototypes/_Mono/Loadouts/outer.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/PDV/universal_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/PDV/universal_groups.yml): the bonded suit in the PDV's own plate, for a character who bought both
- [`Resources/Prototypes/_Mono/Loadouts/TSFMC/bags.yml`](../../../Resources/Prototypes/_Mono/Loadouts/TSFMC/bags.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/TSFMC/role_loadouts_tsfmc.yml`](../../../Resources/Prototypes/_Mono/Loadouts/TSFMC/role_loadouts_tsfmc.yml): the TSF outer group plus the engineering hardsuit, now the engineer modsuits are Protean-only
- [`Resources/Prototypes/_Mono/Loadouts/TSFMC/universal_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/TSFMC/universal_groups.yml): the bonded suit in the TSF's own plate, for a character who bought both
- [`Resources/Prototypes/_Mono/Loadouts/USSP/bags.yml`](../../../Resources/Prototypes/_Mono/Loadouts/USSP/bags.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/USSP/universal_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/USSP/universal_groups.yml)
  - the bonded suit in the USSP's own plates, for a character who bought it and one
  - the UF-16 stands in for the Zastavnik modsuit
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/Factions/ussp.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/Factions/ussp.yml): the UF-16 for whoever can't wear the platings
- [`Resources/Prototypes/_Mono/Research/USSP/ussp_suits.yml`](../../../Resources/Prototypes/_Mono/Research/USSP/ussp_suits.yml): the UF-16 for whoever can't wear the platings
- [`Resources/Prototypes/_NF/Entities/Mobs/Corpses/medical_corpse.yml`](../../../Resources/Prototypes/_NF/Entities/Mobs/Corpses/medical_corpse.yml): a hurt Protean collapses to its seed, so it can't be a patient
- [`Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/contractor_loadout_groups.yml): the bonded suit, for a character who bought one
- [`Resources/Prototypes/_NF/Loadouts/mercenary_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/mercenary_loadout_groups.yml)
  - the bonded suit in the mercenary plate, for a contractor or mercenary who bought both
  - the bonded suit in the Volta plate, for TSF civilians, who share this group
  - the bonded suit in the Rogue plate, for PDV civilians, who share this group
- [`Resources/Prototypes/_NF/Loadouts/role_loadouts.yml`](../../../Resources/Prototypes/_NF/Loadouts/role_loadouts.yml): the contractor outer group plus the ATU tacsuit, now the sanitater modsuit is Protean-only
- [`Resources/Prototypes/_NF/Loadouts/stationrep_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/stationrep_loadout_groups.yml): the plating for a Protean, else a backpack; the overseer's hardsuit stands in for the Bulwark
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/undershirt.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/undershirt.yml): WGProtean added wherever SlimePerson is listed, as it has the same body art
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/underwear.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/underwear.yml): WGProtean added wherever SlimePerson is listed, as it has the same body art
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/undergarments.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/undergarments.yml): WGProtean added wherever SlimePerson is listed, as it has the same body art
- [`Resources/Prototypes/Entities/Mobs/Player/humanoid.yml`](../../../Resources/Prototypes/Entities/Mobs/Player/humanoid.yml): event roles spawn in hardsuits, which Proteans don't wear
- [`Resources/Prototypes/Guidebook/species.yml`](../../../Resources/Prototypes/Guidebook/species.yml)
- [`Resources/Prototypes/Tiles/plating.yml`](../../../Resources/Prototypes/Tiles/plating.yml): plating goes straight over a Protean's patch on a breach

<!-- WOLFGATE-GENERATED END -->

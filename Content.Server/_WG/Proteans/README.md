# Proteans

Proteans are a nanite-slime species: a swarm of machines around one solid seed. This module is the body,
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
- Killed: a Protean never dies, so a dormant one answers `GetCharactedDeadIcEvent` as dead (`WGProteanSystem`), which
  completes kill objectives at once. A shipbreaker warrant on it pays only after 5 minutes in the seed
  (`WGShipbreakerWarrantSystem`); if it stands up first, the warrant and its hunters' claims stand.
- Reform: at 40 mass (fed by anyone, over the 3 s feeding do-after) it rebuilds over 40 s, then spends 7 s Freshly
  reformed: slowed and taking double damage. Unfed, after `wg.protean.self_reform_minutes` (0 for never) it draws back
  the slurry within 2 tiles and rebuilds with whatever that comes to, so reforming never makes mass. It only rebuilds
  by itself while a connected player is in it or ghosted and able to return, so no empty body stands up. Until then a
  loose seed draws 0.045 mass a second from that slurry, and reaching 40 that way starts the rebuild. Inside anything
  its clock stops, for 10 more minutes at most. At 0 it neither draws nor counts. The player sees an alert with the mass against 40 and the clock.
  Ghosting from a seed is always returnable (`GhostAttemptHandleEvent`), unless it was forced.
- Look: the body's metal (`WGProteanBody`: Pot, Quicksilver or Swarm), an accent colour and a puddle, picked in the creator by
  Proteans only and kept on the profile (`protean_body`, `protean_accent`, `protean_puddle`). `WGProteanLookSystem` copies
  them to `WGProteanComponent` on spawn, and to `WGProteanPartComponent` on everything split off the body: the seed, puddle,
  pet, fetching blob and biting cell (`Paint`).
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
  research, and the spationaut and mercenary hardsuits from the ASF Field and Aegis research, grants and armoury.
- Worn (`WGProteanWornSystem`): a Protean with its plates in offers itself to someone with an empty back, who gets a
  yes or no window (`WGProteanAskEui`). On yes the harness moves to the host's back with the Protean riding inside it
  (`WGProteanWornComponent`, `WGProteanHostComponent`), a weave fills an empty jumpsuit slot, and the plates deploy onto
  the host. Both of them can run the suit (`ModSuitOperatorEvent`); upkeep and soaked damage still come out of the
  Protean. Running thin or an EMP tells the host as loudly as the Protean, with the suit's broken seal line if they were
  sealed, and they are warned once at 25 mass. While worn it can't climb out as a thing in a bag can
  (`CanEscapeInventory` comes off it and goes back). It lets go whenever it likes, before it collapses, and when its host is deleted. However the harness comes
  off the host (the host, a stripper, a forced unequip), the Protean lets go with it and wears it again at the host's
  feet. Deleting a worn Protean deletes its harness and leaves the host as they were.
- Shared protection: cold and vacuum hurt no Protean, worn or not. While worn, it feels the high pressure its host feels
  (`BarotraumaSystem.Proteans.cs`) and is insulated as its host is (`TemperatureSystem.Proteans.cs`), through the host's
  suit and body, no better and no worse; its own clothes count for nothing. It is in the host's air too, in a mech or a
  cryo pod. A rider on a Protean host fares as that host does.
- Binding asks the host again, one window at a time, and only binds the host it asked. Whoever asks anything is told
  the answer, and a no can't be asked again for 30 s. A bound Protean doesn't come
  off like a bag: the host tears it free over 10 s, or can't at all with the "A Protean I wear may bind on" consent
  toggle on (the window says which). Anyone else can strip it, sealed suit or not, in the same 10 s, but only off a host who can't refuse
  (`WGProteanSystem.CanRefuse`: cuffed, asleep, knocked out or down). An unbound one comes straight off. A host going critical or disconnecting, or the Protean's own player
  leaving, only clears the binding: the Protean stays on and the suit stays sealed.
- Contact, only while worn: each part slot the Protean fills with nothing of the host's under it, and the weave, saves
  6% of the Protean's upkeep and of the suit's draw, and seals 6% faster; the count shows to both on examining the
  harness, and to the Protean on examining its host. The host feeds it by clicking the harness with sheets, ingots or
  ore, or anything else it can absorb with the Feed verb there; other clicks fit modules or store things. Three
  assists, ended when it leaves: movement (7 s, faster, hands held still and no attacking or throwing, 60 s cooldown kept on the Protean across wearings), and
  medical (quicker treatment and carrying; one marked line in `HealingSystem.cs`) or construction (quicker tools), one
  at a time, on until switched off or thin, 0.05 mass a second. A host's plates show the Protean's accent in their seams and its marks over them.
- Control (`WGProteanWornSystem.Control.cs`, `control.yml`): a worn Protean's Take control drives its host's body.
  A host who is critical, dead, asleep or knocked out (`IsDown`: `SleepingComponent`, which forced sleep brings on, or
  `RMCUnconsciousComponent`) is taken at once (admin log High); a trip, a stun or lying down doesn't count. An awake one
  is asked through the same yes or no window, and a host can Offer control from their own action, which asks the Protean.
  Downed, the body walks and uses its hands until the host is Alive and awake again; critical bodies can't speak or
  emote, a sleeping one can speak, and a dead one only walks, at `ControlDeadSpeed` (half). A lent body stays lent until either side ends it, even if the host goes down. It ends
  when the Protean gives it back (an action on the body), the host takes it back (an action on their passenger), the
  Protean runs thin or collapses, leaves or is taken off, or either is deleted. While driving, the Protean pays
  `ControlDownedUpkeep` (0.3 a second) or `ControlConsentedUpkeep` (0.1), and `ControlDamageShare` (30%) of every hit
  on the body lands on it too; all on `WGProteanWearableComponent`.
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
  - Knit wounds and Draw shrapnel (`DriverActions`) stay on the bar while driving, on the same cooldowns.
- The private line (`WGProteanWornSystem.Inside.cs`): for as long as it is worn, a Protean and its host talk over the
  collective mind channel (`+`, mind `WGProteanInside`), from a focused pet too. While the Protean drives, the other end
  is the passenger, and anything they say or whisper goes down it. `ChatSystem` hands such messages over before it
  does anything with them, so only those two hear it, not ghosts or admins, and no emote slips out. It goes in the admin
  log as chat. A hivemind either of them has keeps its key, and has the bare `+` back when the Protean leaves.
- Worn abilities (`WGProteanAbilitiesSystem`, `abilities.yml`), each paid in mass, acting from the host and on its own
  cooldown kept on the Protean (`WGProteanAbilitiesComponent.Ready`, re-applied by `WGProteanWornEvent`): shoot mass
  in three modes from `mobs.yml` (heavy 22 Blunt for 8, spray of four 4 Blunt globs for 4, steady 10 Blunt for 2),
  shots ignoring host and harness; an alloy whip in a free hand (reach 2.5, 30 s, can't be let go, gone when the
  Protean leaves); a decoy of the host (the holo projector's decoy, 15 s, pops when struck); a hostile cell set on one
  creature (ignores the host, 20 s); fetch, a fifth of the mass rolling to an item and back to the host's hands, the
  mass rejoining (or spilling as slurry if the blob is destroyed); knit wounds (bleeding and 15 wound damage); draw
  shrapnel (one lodged object, cleanly). Blobs and cells stay awake on their errand (`NPCSystem.Sleep.cs`).
  Two more shots: caustic (9 Caustic, 2 Blunt for 5) for anyone, and a charged stun shot (30 stamina for 6) only on
  police plates (`stunPlates`: Security, Head of Security). Plates change shots through `plateShots`: TSF's Volta
  superheats the heavy shot (18 Heat, 6 Blunt), the pirates' Rogue turns the spray into six 6 Blunt pellets. Use
  console presses a console the host stands at (1.5 m) as the Protean, so power, locks, company and its own ID decide
  whether it opens, and a helm makes it the pilot. `WGProteanReachSystem` keeps what it has open in reach while the
  host stands by it, consoles and the host's own gear alike.
  While its host's plates are out, the shots, whip, decoy and cell won't spend below `PlateReserve` (20 mass).
- Action wheels (`WGProteanWheelSystem`, `wheels.yml`): while worn, the shot modes, the three assists and the two tending
  actions are in three wheels, so thirteen buttons are on the bar and not sixteen. A wheel's event lists the actions it holds. They stay in
  `WGProteanWornComponent.Actions` with their cooldowns and lights but come off the bar, and the harness's radial menu
  performs the one picked. The shot wheel sets the mode, listing only what the plates can fire; unworn, Change shot
  still cycles. The assist wheel lights while an assist is on.
- Sounds (`WGProteanSoundSystem`, `sounds.yml`): what each `WGProteanSound` plays, at volumes matched by ear-weighted
  loudness. Each is played where the thing happens, for anyone in earshot.
- The same abilities unworn: the shots in `OwnShots` (steady, caustic), the whip, decoy and cell also act from the
  Protean's own body at the same cost, through actions of their own (`OwnActions`, `ActionWGProteanOwn*`) that swap
  places with the worn ones and share their cooldowns. Not in its seed, in another shape or inside something (`ActsFrom`).
- A Protean wearing a Protean, one level only. The host's back holds its own harness, so the rider's harness goes into
  a container in the host's (`WGProteanWornComponent.StackContainer`) with the rider inside it, as usual. Unequipped,
  that harness has no wearer, so the rider's plates stay in and there is no weave on the host and no contact. The rider
  keeps its worn abilities and assists, acting from the host, and can run the host's suit. The host keeps the flat
  Drift share a host gets. Each keeps its own mass and upkeep; the host feeds the rider by using material on its own
  harness, which then doesn't store it, and opens the rider's storage with a verb on it. The rider's harness is two
  containers deep, so `WGProteanControlledSystem` makes it reachable for the host alone, and refuses to let it be pulled
  out by that. A worn Protean can't take a rider and a Protean carrying one can't be worn or
  change form (`wg-protean-stack-worn`, `wg-protean-stack-carrying`). Binding works as on any host, and the tear-free
  verb is on the host's own harness. The rider leaves the usual ways and also when the host collapses (it stands up in its own
  harness beside the seed), when the host is deleted, and when the host's harness is forced off or deleted. Shifting
  the host's plates replates the harness in place, so the rider stays. Deleting the rider deletes its harness.
- Guns: a Protean fires light guns as anyone does. A heavy one (wielded in both hands, or Large and up) kicks mass loose as
  slurry by what it fires: 0.04 for each point of damage, pellets and the gun's modifier counted and damage to
  structures not, at least 0.25, and at least 3 for anything with a warhead. Beams and bolts count like bullets. One too
  thin to spare it can't fire (`SelfBeforeGunShotEvent`).
- The Coda: a Protean feels 60% of the Drift it would (`WGDriftResistEvent`, raised by `WGLatticeSystem.Felt.cs`), and
  its host keeps 10% off, plus 5% for each slot the Protean covers on bare skin. It can't say "Coda" either.
- Forms (`WGProteanFormsSystem`), each 5 mass, plates in and suit off first, held items and anything larger than
  Normal in the harness left behind. Puddle: a polymorph into the small slime or spill the player picked, slow, able
  to crawl vents and to seep under an adjacent door in 5 s (welded doors stop it, the door never opens). The body waits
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
  `NPCSystem.Sleep.cs`), and costs 0.02 mass a second. Split off pet is on the bar while none is out, Recall and Focus while one is. Recall rolls it back to rejoin, or dissolves it after 5 s if it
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
  - Loosening (`WGProteanBondedSystem.Loosen.cs`): a player Protean's verb on a bonded harness nobody wears whose Protean
    hasn't collapsed, over 60 s beside it, with the harness shaking and everyone near told. Its mass spills as slurry and
    it collapses, which is no neglect, so the staple can be pulled. Admin log High.
  - Freeing: a player Protean's Pull the staple verb, on a bonded harness nobody wears whose Protean has collapsed, takes
    6 s. The mob loses its marker and gets the player layer from `MobWGProtean`, a ghost role and an ordinary
    collapse into its own seed, wearing the harness as its own (`ReleaseBonded`). `WGProteanBondedFreedEvent` goes out on
    the harness and as a broadcast; admin log High.
- Buying a bonded suit (`WGBondedSuitSystem`, `ServerPreferencesManager.BondedSuit.cs`, `bonded_shop.yml`): its own
  Bonded suit tab in the creator, after Augments (`WGBondedSuitEditor`, added by `HumanoidProfileEditor.BondedSuit.cs`), in
  the augments' cards and bill. Proteans see one line saying they grow their own.
  - Paid once, like augments: the profile's `BondedSuit` (`WGBondedSuit`) holds what the creator asks for (`Wanted`,
    `Plates`, the starting `Plate`) and what the server says is owned (`Owned`, `OwnedPlates`, `Modules`, `Neglect`).
    `SettleBondedSuit` runs after `SettleAugments` on a client save: what is owned only comes from the stored profile;
    a suit or plate no longer asked for sells back for `WGAugmentRules.RefundPercent`, then one asked for is bought
    from the bank or dropped, and a dropped purchase validates the profile again so its loadout goes too. Prices are
    the owner's, in `WGBondedSuitShop`: 800,000 with Standard, 150,000 a civilian plate, and by tier a faction plate:
    400,000 for Volta, Varyag, Mercenary and ASF Field, 600,000 for Rogue, 800,000 for Zastavnik and ASF Aegis.
    Antagonist plates are not sold. Stored in the `bonded_*` columns (migration `WolfgateBondedSuit`).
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
    plate it wears and its modules) and the buyer loses it. If they would gain nothing, as with that plate owned already or
    a Protean, who can't own one, nobody loses anything.
    Anything else changes nothing, and a harness destroyed in a round is not lost. Writes share the augments'
    per-player queue.
  - Each starvation from neglect is written to the buyer's profile; `NeglectLapse` (3) of them lapse the purchase, and freeing
    its Protean loses it. A round it ends held safely by its buyer, neither thin nor collapsed and with no starvation
    counted in it, takes one off, once a round and never below 0. The player is told in chat, and admins see theft,
    lapse and freeing as `WGProtean`.
- Synthetic and locked there: `biotypeLocked` on the species makes `WGBiotypeRules.Resolve` ignore a stored Organic,
  and the creator greys out the other button.
- Nanomass is the charge of the seed's battery (0 to 100). `WGNanomassSystem` spends it on upkeep (a full load
  lasts about 33 minutes, 16 times longer as a puddle) and healing (above 30 mass, 30 s after the last hit),
  sheds it as `WGProteanSlurry` on the floor under it when hurt, even while carried (0.3 a point), burns it on an EMP
  (10 heavy, 5 light, and a knockdown; the seed itself ignores EMPs) and slows the Protean below 5. Falling below 30 is told once. Any Protean takes slurry back by moving onto it or
  standing on it, but not within 5 s of its last hit; a mop destroys it in 2 s (`WGNanomassSystem.Mop.cs`).
- It eats: the Absorb verb on anything whose materials are in the `WGProtean` diet (`nanomass.yml`), in bites
  of 25 mass a second until it is full, the item is gone or it moves or is hit (ten steel sheets fill an empty body);
  someone else can Feed it the item in
  their hand over 3 s, like force-feeding a drink. A feeding banks 20 healing (40 at most), digested at a rate that
  climbs to 2 a second over 10 s; a hit starts the climb over. Food goes in too, for half a point of mass and no
  healing. Another Protean can Share mass (empty hand, 3 s, `WGNanomassSystem.Share.cs`): up to 10 at a time, never
  below the giver's 15 reserve, banked as digest healing a point for a point, or into a collapsed Protean's seed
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
`TrySetPattern`, `GetModules`, `IsFed`, `StartReach`, `StartLoosen`); `WGBondedSuitSystem` (`Outfit`, `Outstanding`, `SaveAllAtRoundEnd`, `InRound`,
`TrySwap`) and `WGBondedSuitRules` (`Settle`, `Bill`, `CreatorBill`, `RolePlates`, `Validate`); `WGProteanWornSystem` (`TryWear`, `Leave`, `Contact`, `TryStartControl`, `EndControl`); `WGProteanFormsSystem` (`TryPuddle`,
`Gather`, `FinishSeep`, `TrySelectAnimal`); `WGProteanPetSystem` (`TrySplit`, `Recall`, `TryFocus`, `Unfocus`, `Dissolve`); `WGProteanDietPrototype` (`wgProteanDiet`) and
`WGProteanTraceComponent` for what materials give. Prototypes: `species.yml` (species, speech verb, damage set),
`body.yml` (body, parts, seed), `mobs.yml` (mob and creator dummy), `nanomass.yml` (diet, slurry, traces, alerts),
`collapse.yml` (lurch, Freshly reformed, the shimmer emote), `control.yml` (driving the host: actions, passenger, the private line), `harness.yml` (harness, weave), `bonded.yml` (the bonded harness and its Protean), `bonded_shop.yml` (its prices, loadouts and display stand-ins), `hardsuits.yml` (hardsuits
for those who lost a modsuit), `worn.yml` (actions, the consent toggle), `forms.yml` (puddles, animal polymorphs, form
actions), `pets.yml` (the sludge pet, its actions, the hum accent), `shaders.yml`, `loadouts.yml` (the Protean-only loadout gate), `guidebook.yml`, `wolfmed.yml` (excused from Wolfmed's wound host
check). A Protean is never rolled as a medical bounty patient: hurt, it would collapse to its seed.
Every tuning number is a DataField on those components or prototypes. Strings are in
`Resources/Locale/en-US/_WG/Proteans/proteans.ftl`; lines Moon hasn't seen sit under its `## Draft` heading.

Absorbing, feeding, collapsing, reforming and every take, ask, offer, answer and release of control go in the admin
log as `WGProtean`. Tests: `ProteanBodyTest` (body, damage, biotype, augments,
hardsuits) and `ProteanNanomassTest` (upkeep, absorbing and refusals, feeding, slurry, traces, EMP)
`ProteanCollapseTest` (collapse, the collapsing event, reform, self-reform with and without a player, ghosting and
coming back, a held seed, drawing slurry, a lost seed, a seed down a chasm, the profile fields),
`ProteanHarnessTest` (harness, its steel, spilling on collapse, searching a cuffed one, weave, power, plates),
`ProteanWornTest` (wearing, leaving, climbing out, binding, stripping, asking, feeding through the harness, warnings,
contact, assists, the action wheels, shared protection), `ProteanAbilitiesTest` (the worn abilities, the same unworn, the plate reserve),
`ProteanPetTest` (split, follow, recall, a destroyed pet's slurry, focus and its returns, a hat, its hand, dropping its
things, accent and speech, the body awake meanwhile), `ProteanControlTest` (a critical host, a dead host walking slower,
sleeping and knocked-out hosts, critical actions, the hidden view, the private line, a driver's warnings and tending,
release, ask and take back, offer, upkeep and shared damage, running thin, collapsing, leaving, host deletion),
`ProteanConsentTest` (consent checks and settings while driven and from a pet), `ProteanStackTest` (a Protean wearing a
Protean, its rider's storage, line and gauge), `ProteanBondedTest` (the bonded harness worn, upkeep and thin, feeding,
collapse and reform, what counts as neglect, its neglected and hushed voice, the Aegis shield's cost, examine, reactions,
reaching for it, seams, loosening and freeing, consent and verbs), `ProteanBondedShopTest`
(buying and selling back, no selling in the round, the shared bill, the loadout gate, each role's plates and judges,
spawning, one at a time, a sold ship, plate cards, changing plates, round-end saving, theft, a Protean holder, neglect, freeing, the profile and database) with
`BondedSuitSettleTest` in `Content.Tests`, `ProteanFormsTest` (puddle, seep, animals and what they don't feel, damage
carried, what breaks a copy), `ProteanLockTest` (no spawnable control unit but the bonded harness, every one migrates, no
gear hands one out but the bought bonded harness) and `ProteanKilledTest` (a collapse completes a kill objective, and pays
a shipbreaker warrant once it has stayed down).

A new species makes `WolfmedRangeMapTest` fail until the range map is regenerated (`WolfmedRangeMapGenerator`,
explicit, with `WOLFMED_RANGE_OUT` set).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Proteans/BarotraumaSystem.Proteans.cs`](BarotraumaSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/HealingSystem.Proteans.cs`](HealingSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/ServerPreferencesManager.BondedSuit.cs`](ServerPreferencesManager.BondedSuit.cs)
- [`Content.Server/_WG/Proteans/TemperatureSystem.Proteans.cs`](TemperatureSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitOwnerComponent.cs`](WGBondedSuitOwnerComponent.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitStore.cs`](WGBondedSuitStore.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.cs`](WGBondedSuitSystem.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.InRound.cs`](WGBondedSuitSystem.InRound.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.OneOut.cs`](WGBondedSuitSystem.OneOut.cs)
- [`Content.Server/_WG/Proteans/WGBondedSuitSystem.Swap.cs`](WGBondedSuitSystem.Swap.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.cs`](WGNanomassSystem.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Mop.cs`](WGNanomassSystem.Mop.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Share.cs`](WGNanomassSystem.Share.cs)
- [`Content.Server/_WG/Proteans/WGProteanAbilitiesSystem.cs`](WGProteanAbilitiesSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanAskEui.cs`](WGProteanAskEui.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.cs`](WGProteanBondedSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.Loosen.cs`](WGProteanBondedSystem.Loosen.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.Reach.cs`](WGProteanBondedSystem.Reach.cs)
- [`Content.Server/_WG/Proteans/WGProteanBondedSystem.Voice.cs`](WGProteanBondedSystem.Voice.cs)
- [`Content.Server/_WG/Proteans/WGProteanCollapseSystem.Bonded.cs`](WGProteanCollapseSystem.Bonded.cs)
- [`Content.Server/_WG/Proteans/WGProteanCollapseSystem.cs`](WGProteanCollapseSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanFormsSystem.cs`](WGProteanFormsSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanGlowComponent.cs`](WGProteanGlowComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanHarnessSystem.cs`](WGProteanHarnessSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanHarnessSystem.Search.cs`](WGProteanHarnessSystem.Search.cs)
- [`Content.Server/_WG/Proteans/WGProteanLookSystem.cs`](WGProteanLookSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanPetSystem.cs`](WGProteanPetSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanPlatesSystem.cs`](WGProteanPlatesSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanSeatSystem.cs`](WGProteanSeatSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanSlurryComponent.cs`](WGProteanSlurryComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanSoundSystem.cs`](WGProteanSoundSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanWheelSystem.cs`](WGProteanWheelSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.Control.cs`](WGProteanWornSystem.Control.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.cs`](WGProteanWornSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.Downed.cs`](WGProteanWornSystem.Downed.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.Inside.cs`](WGProteanWornSystem.Inside.cs)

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
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanShareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanShareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanStackTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanStackTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanWornTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanWornTest.cs)

### Unit tests

- [`Content.Tests/_WG/Proteans/BondedSuitSettleTest.cs`](../../../Content.Tests/_WG/Proteans/BondedSuitSettleTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Proteans/abilities.yml`](../../../Resources/Prototypes/_WG/Proteans/abilities.yml)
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
- [`Resources/Prototypes/_WG/Proteans/wheels.yml`](../../../Resources/Prototypes/_WG/Proteans/wheels.yml)
- [`Resources/Prototypes/_WG/Proteans/wolfmed.yml`](../../../Resources/Prototypes/_WG/Proteans/wolfmed.yml)
- [`Resources/Prototypes/_WG/Proteans/worn.yml`](../../../Resources/Prototypes/_WG/Proteans/worn.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Proteans/look.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/look.ftl)
- [`Resources/Locale/en-US/_WG/Proteans/proteans.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/proteans.ftl)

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
  - a Protean's accent colour as hex, null for the default, and its puddle look.
  - the bonded suit owned, its plates, the one it starts in, saved modules and neglect.
- [`Content.Server/_Common/Consent/ConsentSystem.cs`](../../_Common/Consent/ConsentSystem.cs)
  - a driven host, a sludge pet and a passenger aren't the player's own body
  - read by the player, not the body they drive
- [`Content.Server/Atmos/EntitySystems/BarotraumaSystem.cs`](../../Atmos/EntitySystems/BarotraumaSystem.cs): a worn Protean feels high pressure as its host does
- [`Content.Server/Bed/BedSystem.cs`](../../Bed/BedSystem.cs): a Protean walking a sleeping host out of bed doesn't wake them
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs): a host waiting inside their body and the Protean driving it talk between themselves
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
- [`Content.Server/Medical/HealingSystem.cs`](../../Medical/HealingSystem.cs): a worn Protean's medical assist speeds its host's treatment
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

<!-- WOLFGATE-GENERATED END -->

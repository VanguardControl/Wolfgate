# Proteans

Proteans are a nanite-slime species: a swarm of machines around one solid seed. This module is the body,
its collapse, its plates, being worn and its other shapes (PRs B1 to F2 of the Protean workplan). The species
(`WGProtean`, mob `MobWGProtean`) is open at round start, and modsuits come only from Proteans: see the Modsuits
README for the lock. Guidebook page: `Resources/ServerInfo/_WG/Proteans/Guidebook/Protean.xml`.

What a Protean is now:

- Built on `BaseMobSpecies`, not the organic base, so it has no blood, breathing, hunger, thirst, wounds or pain.
  Slime sprites, markings and voice for now. Its body has the usual part layout with one organ, the seed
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
- Look: an accent colour and a puddle look, picked in the creator by Proteans only, kept on the profile
  (`protean_accent`, `protean_puddle`) and copied to `WGProteanComponent` on spawn. `WGProteanVisualsSystem` (client)
  draws the body layers with one of four shared goo shaders (`shaders.yml`, all `goo.swsl`): plain, dripping from
  30 damage, gaps from 55, glitter during a shimmer. The Gooey Proteans graphics option turns them off. The Shimmer
  emote glitters on demand.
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
  at a time, on until switched off or thin, 0.05 mass a second. A host's plates show the Protean's accent in their seams.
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
- The same abilities unworn: the shots in `OwnShots` (steady, caustic), the whip, decoy and cell also act from the
  Protean's own body at the same cost, through actions of their own (`OwnActions`, `ActionWGProteanOwn*`) that swap
  places with the worn ones and share their cooldowns. Not in its seed, in another shape or inside something (`ActsFrom`).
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
  healing. Living things show the verb too, so the refusal can be read. It refuses the living, containers holding things, paid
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
`WGProteanPlatesSystem` (`TryLearn`, `TryShift`); `WGProteanWornSystem` (`TryWear`, `Leave`, `Contact`); `WGProteanFormsSystem` (`TryPuddle`,
`Gather`, `FinishSeep`, `TrySelectAnimal`); `WGProteanDietPrototype` (`wgProteanDiet`) and
`WGProteanTraceComponent` for what materials give. Prototypes: `species.yml` (species, speech verb, damage set),
`body.yml` (body, parts, seed), `mobs.yml` (mob and creator dummy), `nanomass.yml` (diet, slurry, traces, alerts),
`collapse.yml` (lurch, Freshly reformed, the shimmer emote), `harness.yml` (harness, weave), `hardsuits.yml` (hardsuits
for those who lost a modsuit), `worn.yml` (actions, the consent toggle), `forms.yml` (puddles, animal polymorphs, form
actions), `shaders.yml`, `loadouts.yml` (the Protean-only loadout gate), `guidebook.yml`, `wolfmed.yml` (excused from Wolfmed's wound host
check). A Protean is never rolled as a medical bounty patient: hurt, it would collapse to its seed.
Every tuning number is a DataField on those components or prototypes. Strings are in
`Resources/Locale/en-US/_WG/Proteans/proteans.ftl`; lines Moon hasn't seen sit under its `## Draft` heading.

Absorbing, feeding, collapsing and reforming go in the admin log as `WGProtean`. Tests: `ProteanBodyTest` (body, damage, biotype, augments,
hardsuits) and `ProteanNanomassTest` (upkeep, absorbing and refusals, feeding, slurry, traces, EMP)
`ProteanCollapseTest` (collapse, the collapsing event, reform, self-reform with and without a player, ghosting and
coming back, a held seed, drawing slurry, a lost seed, a seed down a chasm, the profile fields),
`ProteanHarnessTest` (harness, its steel, spilling on collapse, searching a cuffed one, weave, power, plates),
`ProteanWornTest` (wearing, leaving, climbing out, binding, stripping, asking, feeding through the harness, warnings,
contact, assists), `ProteanAbilitiesTest` (the worn abilities, the same unworn, the plate reserve),
`ProteanFormsTest` (puddle, seep, animals and what they don't feel, damage carried, what breaks a copy),
`ProteanLockTest` (no spawnable control unit, every one migrates, no gear hands one out) and `ProteanKilledTest` (a collapse
completes a kill objective, and pays a shipbreaker warrant once it has stayed down).

A new species makes `WolfmedRangeMapTest` fail until the range map is regenerated (`WolfmedRangeMapGenerator`,
explicit, with `WOLFMED_RANGE_OUT` set).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Proteans/HealingSystem.Proteans.cs`](HealingSystem.Proteans.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.cs`](WGNanomassSystem.cs)
- [`Content.Server/_WG/Proteans/WGNanomassSystem.Mop.cs`](WGNanomassSystem.Mop.cs)
- [`Content.Server/_WG/Proteans/WGProteanAbilitiesSystem.cs`](WGProteanAbilitiesSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanAskEui.cs`](WGProteanAskEui.cs)
- [`Content.Server/_WG/Proteans/WGProteanCollapseSystem.cs`](WGProteanCollapseSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanFormsSystem.cs`](WGProteanFormsSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanGlowComponent.cs`](WGProteanGlowComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanHarnessSystem.cs`](WGProteanHarnessSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanHarnessSystem.Search.cs`](WGProteanHarnessSystem.Search.cs)
- [`Content.Server/_WG/Proteans/WGProteanLookSystem.cs`](WGProteanLookSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanPlatesSystem.cs`](WGProteanPlatesSystem.cs)
- [`Content.Server/_WG/Proteans/WGProteanSlurryComponent.cs`](WGProteanSlurryComponent.cs)
- [`Content.Server/_WG/Proteans/WGProteanWornSystem.cs`](WGProteanWornSystem.cs)

### Shared

- [`Content.Shared/_WG/Proteans/HumanoidCharacterProfile.Proteans.cs`](../../../Content.Shared/_WG/Proteans/HumanoidCharacterProfile.Proteans.cs)
- [`Content.Shared/_WG/Proteans/InventorySystem.Proteans.cs`](../../../Content.Shared/_WG/Proteans/InventorySystem.Proteans.cs)
- [`Content.Shared/_WG/Proteans/SharedArmorSystem.Proteans.cs`](../../../Content.Shared/_WG/Proteans/SharedArmorSystem.Proteans.cs)
- [`Content.Shared/_WG/Proteans/WGNanomassComponent.cs`](../../../Content.Shared/_WG/Proteans/WGNanomassComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanAbilitiesComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanAbilitiesComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanAbsorbDoAfterEvent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanAbsorbDoAfterEvent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanCVars.cs`](../../../Content.Shared/_WG/Proteans/WGProteanCVars.cs)
- [`Content.Shared/_WG/Proteans/WGProteanDietPrototype.cs`](../../../Content.Shared/_WG/Proteans/WGProteanDietPrototype.cs)
- [`Content.Shared/_WG/Proteans/WGProteanDormantComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanDormantComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanEvents.cs`](../../../Content.Shared/_WG/Proteans/WGProteanEvents.cs)
- [`Content.Shared/_WG/Proteans/WGProteanFormsComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanFormsComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanHarnessComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanHarnessComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanPatternsComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanPatternsComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanReachSystem.cs`](../../../Content.Shared/_WG/Proteans/WGProteanReachSystem.cs)
- [`Content.Shared/_WG/Proteans/WGProteanSearcherComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanSearcherComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanSeedComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanSeedComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanSystem.cs`](../../../Content.Shared/_WG/Proteans/WGProteanSystem.cs)
- [`Content.Shared/_WG/Proteans/WGProteanTraceComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanTraceComponent.cs)
- [`Content.Shared/_WG/Proteans/WGProteanWornComponent.cs`](../../../Content.Shared/_WG/Proteans/WGProteanWornComponent.cs)

### Client

- [`Content.Client/_WG/Proteans/HumanoidProfileEditor.Proteans.cs`](../../../Content.Client/_WG/Proteans/HumanoidProfileEditor.Proteans.cs)
- [`Content.Client/_WG/Proteans/WGProteanAskEui.cs`](../../../Content.Client/_WG/Proteans/WGProteanAskEui.cs)
- [`Content.Client/_WG/Proteans/WGProteanLookPicker.cs`](../../../Content.Client/_WG/Proteans/WGProteanLookPicker.cs)
- [`Content.Client/_WG/Proteans/WGProteanPlateGrowthSystem.cs`](../../../Content.Client/_WG/Proteans/WGProteanPlateGrowthSystem.cs)
- [`Content.Client/_WG/Proteans/WGProteanVisualsSystem.cs`](../../../Content.Client/_WG/Proteans/WGProteanVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanAbilitiesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanAbilitiesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanArmourTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanArmourTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanBodyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanCallsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanCallsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanCollapseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanCollapseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanFormsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanFormsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanHarnessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanHarnessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanKilledTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanKilledTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanLockTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanLockTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanNanomassTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanNanomassTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Proteans/ProteanWornTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Proteans/ProteanWornTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Proteans/abilities.yml`](../../../Resources/Prototypes/_WG/Proteans/abilities.yml)
- [`Resources/Prototypes/_WG/Proteans/body.yml`](../../../Resources/Prototypes/_WG/Proteans/body.yml)
- [`Resources/Prototypes/_WG/Proteans/collapse.yml`](../../../Resources/Prototypes/_WG/Proteans/collapse.yml)
- [`Resources/Prototypes/_WG/Proteans/forms.yml`](../../../Resources/Prototypes/_WG/Proteans/forms.yml)
- [`Resources/Prototypes/_WG/Proteans/guidebook.yml`](../../../Resources/Prototypes/_WG/Proteans/guidebook.yml)
- [`Resources/Prototypes/_WG/Proteans/hardsuits.yml`](../../../Resources/Prototypes/_WG/Proteans/hardsuits.yml)
- [`Resources/Prototypes/_WG/Proteans/harness.yml`](../../../Resources/Prototypes/_WG/Proteans/harness.yml)
- [`Resources/Prototypes/_WG/Proteans/loadouts.yml`](../../../Resources/Prototypes/_WG/Proteans/loadouts.yml)
- [`Resources/Prototypes/_WG/Proteans/mobs.yml`](../../../Resources/Prototypes/_WG/Proteans/mobs.yml)
- [`Resources/Prototypes/_WG/Proteans/nanomass.yml`](../../../Resources/Prototypes/_WG/Proteans/nanomass.yml)
- [`Resources/Prototypes/_WG/Proteans/shaders.yml`](../../../Resources/Prototypes/_WG/Proteans/shaders.yml)
- [`Resources/Prototypes/_WG/Proteans/species.yml`](../../../Resources/Prototypes/_WG/Proteans/species.yml)
- [`Resources/Prototypes/_WG/Proteans/wolfmed.yml`](../../../Resources/Prototypes/_WG/Proteans/wolfmed.yml)
- [`Resources/Prototypes/_WG/Proteans/worn.yml`](../../../Resources/Prototypes/_WG/Proteans/worn.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Proteans/proteans.ftl`](../../../Resources/Locale/en-US/_WG/Proteans/proteans.ftl)

### Textures

- [`Resources/Textures/_WG/Proteans/Shaders/goo.swsl`](../../../Resources/Textures/_WG/Proteans/Shaders/goo.swsl)
- [`Resources/Textures/_WG/Proteans/Shaders/grow.swsl`](../../../Resources/Textures/_WG/Proteans/Shaders/grow.swsl)
- [`Resources/Textures/_WG/Proteans/Shaders/seam.swsl`](../../../Resources/Textures/_WG/Proteans/Shaders/seam.swsl)

### Guidebook

- [`Resources/ServerInfo/_WG/Proteans/Guidebook/Protean.xml`](../../../Resources/ServerInfo/_WG/Proteans/Guidebook/Protean.xml)

## Non-modular edits

- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): a Protean's accent and puddle look, filled in by HumanoidProfileEditor.Proteans.cs
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs): only Proteans have these controls
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs): a Protean's accent colour as hex, null for the default, and its puddle look.
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
- [`Content.Server/Medical/HealingSystem.cs`](../../Medical/HealingSystem.cs): a worn Protean's medical assist speeds its host's treatment
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): what a Protean absorbs, and later its collapses and form changes
- [`Content.Shared/Armor/SharedArmorSystem.cs`](../../../Content.Shared/Armor/SharedArmorSystem.cs): a Protean's armour covers only the part hit
- [`Content.Shared/Inventory/InventorySystem.Equip.cs`](../../../Content.Shared/Inventory/InventorySystem.Equip.cs)
  - a Protean's hardsuit refusal shows above it
  - an item's own reason for staying on was never shown
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs)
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
- [`Resources/Prototypes/_Mono/Loadouts/TSFMC/bags.yml`](../../../Resources/Prototypes/_Mono/Loadouts/TSFMC/bags.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/TSFMC/role_loadouts_tsfmc.yml`](../../../Resources/Prototypes/_Mono/Loadouts/TSFMC/role_loadouts_tsfmc.yml): the TSF outer group plus the engineering hardsuit, now the engineer modsuits are Protean-only
- [`Resources/Prototypes/_Mono/Loadouts/USSP/bags.yml`](../../../Resources/Prototypes/_Mono/Loadouts/USSP/bags.yml): modsuits come only from Proteans, so a Protean takes the plating instead
- [`Resources/Prototypes/_Mono/Loadouts/USSP/universal_groups.yml`](../../../Resources/Prototypes/_Mono/Loadouts/USSP/universal_groups.yml): the UF-16 stands in for the Zastavnik modsuit
- [`Resources/Prototypes/_Mono/Recipes/Lathes/Packs/Factions/ussp.yml`](../../../Resources/Prototypes/_Mono/Recipes/Lathes/Packs/Factions/ussp.yml): the UF-16 for whoever can't wear the platings
- [`Resources/Prototypes/_Mono/Research/USSP/ussp_suits.yml`](../../../Resources/Prototypes/_Mono/Research/USSP/ussp_suits.yml): the UF-16 for whoever can't wear the platings
- [`Resources/Prototypes/_NF/Entities/Mobs/Corpses/medical_corpse.yml`](../../../Resources/Prototypes/_NF/Entities/Mobs/Corpses/medical_corpse.yml): a hurt Protean collapses to its seed, so it can't be a patient
- [`Resources/Prototypes/_NF/Loadouts/role_loadouts.yml`](../../../Resources/Prototypes/_NF/Loadouts/role_loadouts.yml): the contractor outer group plus the ATU tacsuit, now the sanitater modsuit is Protean-only
- [`Resources/Prototypes/_NF/Loadouts/stationrep_loadout_groups.yml`](../../../Resources/Prototypes/_NF/Loadouts/stationrep_loadout_groups.yml): the plating for a Protean, else a backpack; the overseer's hardsuit stands in for the Bulwark
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/undershirt.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/undershirt.yml): WGProtean added wherever SlimePerson is listed, as it has the same body art
- [`Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/underwear.yml`](../../../Resources/Prototypes/_RMC14/Entities/Mobs/Customization/Markings/underwear.yml): WGProtean added wherever SlimePerson is listed, as it has the same body art
- [`Resources/Prototypes/Entities/Mobs/Customization/Markings/undergarments.yml`](../../../Resources/Prototypes/Entities/Mobs/Customization/Markings/undergarments.yml): WGProtean added wherever SlimePerson is listed, as it has the same body art
- [`Resources/Prototypes/Entities/Mobs/Player/humanoid.yml`](../../../Resources/Prototypes/Entities/Mobs/Player/humanoid.yml): event roles spawn in hardsuits, which Proteans don't wear
- [`Resources/Prototypes/Guidebook/species.yml`](../../../Resources/Prototypes/Guidebook/species.yml)

<!-- WOLFGATE-GENERATED END -->

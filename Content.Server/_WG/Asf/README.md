# Asf

The Astraeus Solar Federation (ASF): a noblebright, multispecies federation with a minor presence in the
sector. It coexists with the TSF rather than replacing or fighting it. Purple is its colour, and its doctrine is
good shields, lasers first and a few self-loading torpedoes.

Players join at ASF Lantern Post (`WGAsfLantern`, `Resources/Prototypes/_WG/Asf/lantern.yml`) as Envoy (one slot),
Concord, Pathfinders, Stewards or Wardens, and pick their job as an ID card in the loadout (Roles and ID cards below). Their IDs are keyed to a crew record at the post, for ship doors, but they are left out of
the sector's records and the bounty board's list of targets. It is a base ship that spawns as a mobile POI (no ForceAnchor) with gyroscopes and a
station anchor. Its hull follows the Starsector Apogee at about Saturn size (35x74 tiles): a hammerhead bow, a narrow
spine, flared shoulders with the docks, a pinched waist and a wide engineering stern. From bow to stern:

- Command, private: the bridge in the forward dome, fire control (gunnery server and a second gunnery console) in the
  raised starboard sensor block, the shipyard hall in the port arm tip, and the envoy office behind the bridge with the
  envoy's cabin and the wardrobe room (`WGAsfDrobe`) off a port hall. The starboard arm holds the post and its armoury:
  three suit storage units (`WGAsfSuitStoragePathfinder`, ASF security access) each with a Pathfinder hardsuit,
  a breath mask and tanks; a rifle rack (`WGAsfGunRackFilled`, three coil rifles), a sidearm rack
  (`WGAsfPistolRackFilled`, four coil pistols) and a table with four slug boxes and a box each of rifle and pistol
  magazines. Racks and suit units are in `Entities/armory.yml`.
- Crew, private, behind a transverse corridor: the colonists' bunk room with cryo and a lounge pod, washroom, EVA ready
  room, commons, galley with a freezer, and a chapel.
- The spine, public: consular office, library, and two cabins where Wardens and Pathfinders wake. Concord wakes in
  the consular office.
- The shoulders, public: the dock concourse runs out into a port docking arm (3 docks; a FuelVend and a FlatpackVend)
  and a starboard annex (2 docks). Below it are the clinic, an atrium garden on the spine, and the cargo bay: four
  sell pallets and a sale console, the ASF bounty console, the grant kiosk and a hand labeler, with an artifact vault.
- Aft, private: farm and stores, gyroscopes with the gravity generator and station anchor, engineering lockers, the R&D
  lab with a server room, a workshop, and an anomaly pair (an observation room looking through plasma glass into a test
  chamber with an artifact analyzer and an APE). The lab's material silo is mapped linked to all three lathes
  (protolathe, `WGAsfLathe`, circuit imprinter), so they share its materials.
- Stern: atmos, the SMES room, a sealed reactor chamber with two 200 kW bluespace reactors (`MachineOutpostCore`, as on
  Halcyon and Helios) around the shield generator, the engine bay and engine maintenance. LargeAPCs feed the shield,
  thrusters and science wing.
- Outside: nine large thrusters in three stern clusters, two reverse thrusters on the bow arms and two lateral
  thrusters on each flank (`WGAsfThrusterLarge`). Guns follow the Apogee's mounts: a TPC Scylla superheavy on the
  sensor block and a Cerberus heavy on the port arm, six Hummingbirds around the hull, six Flutters for point defence,
  and three self-recharging Serpent torpedo launchers, one of them on a heavy missile mount on the port shoulder
  (firepower 40 on the scale below).

- Disk drop (`Entities/disk_chute.yml`): a disk chute (`WGAsfDiskChute`) and its DISKS HERE sign (`WGAsfSignDisks`), for
  visitors to donate research. It takes research and technology disks only, so nobody rides it past the lab's doors. To
  map one, put a powered chute on a `DisposalTrunk` at each end of a run of disposal pipe, one in public under the sign
  and one by the research server. Not on Lantern Post yet. Checked by `AsfDiskChuteTest`.
- Fleet (`fleet.yml`; civilian hulls are "ASF", armed ones "ASFN" like the TSF's "TSFN"), sold at `WGAsfComputerShipyard` in the shipyard hall (a purple recolour of the USSP
  shipyard screen). Prices and loadouts were set against other factions' hulls of similar tile count, scoring
  firepower by hardpoint size (light 1, medium 2, heavy 4):

  | Hull | Tiles | Firepower | Shield | Price |
  |---|---|---|---|---|
  | Gleaner (mining pod) | 33 | - | - | 25k |
  | Lamplighter (survey, research bay) | 131 | - | - | 38k |
  | Porter (hauler) | 130 | - | - | 40k |
  | Vigil (escort fighter) | 64 | 3: Hummingbird, Flutter | - | 40k |
  | Bulwark (gunship) | 99 | 4: Hummingbird, Serpent | small | 75k |
  | Guardian (corvette) | 237 | 12: Apollo, 2 Hummingbird, 2 Tarnyx | small | 123k |
  | Revelation (research, drone hunter) | 313 | 6: 2 Hummingbird, 2 Flutter | small | 162k |
  | Surveyor (mining) | 189 | 2: Flutter | small | 86k |
  | Lodestar (flagship frigate) | 479 | 22: 2 Apollo, 4 Hummingbird, 2 Serpent, 2 Flutter | MS-250 Aegis | 250k, voucher only |

  Peers at those sizes: QJ340/Bazalt (fighters), QJ270/Strayk/Reaver (gunships), Paladin/Kite/Shiv (corvettes),
  Calypso/Senkusha/Neptune (voucher frigates). Each hull's gunnery server is sized to its guns.
- Purple LPCs redeem only at the ASF console: civilian (Gleaner, Porter, Lamplighter), escort (Vigil, Bulwark) and
  Lodestar. Only the Envoy starts with one (escort), like the VG Commander's Wolf voucher. The rest are earned like
  other factions' LPCs: research `WGAsfLPCCivilian`, `WGAsfLPCEscort` and `WGAsfLPCLodestar` (tier 2) on the lab's
  `WGAsfResearchServer` (its own `WGAsf` discipline), then print them at `WGAsfLathe` (`research.yml`). The
  fabricator also prints universal shipgun ammo.
- Astraeus Reward Grants (ARG, `grants.yml`, `bounties.yml`): the cargo bay's bounty console offers only ASF
  bounties, which pay ARG tickets (`WGAsfRewardGrant`, a purple recolour of the MMC ticket) instead of cash. They ask
  for monolithic crystals by size (tagged `WGMonolithicCrystal*` in Mono's `loot.yml`; about 1.25 ARG per 1,000 of
  sale value), for artifact fragments (six, a little over the four that craft an artifact) or for alien artifacts, either
  any artifact or one with a lasting effect (holds liquid, wanders, speed, drill, multitool, lamp, rainbow lamp,
  radiation, gravity well, stealth). Like other bounties, items handed in are
  paid by the reward only. ASF crew spend ARG at the grant kiosk (`WGAsfGrantKiosk`, the MMC requisition kiosk in
  purple): hull vouchers (civilian 30, escort 60, Lodestar 250), coil arms and ammo, phasers and Comets, both hardsuits and
  xenoarchaeology tools. ARG has no cash payout. Checked by `AsfGrantsTest`.
- Coda survey fittings (`coda_survey.yml`, `coda_survey.ftl`): the Federation's own answers to the Coda, built on
  bluespace crystal where the sector's take exotic matter, so the post can outfit an expedition from a mining run in
  safe space. They are weaker than the exotic matter versions on purpose, so those stay worth bringing home.
  - `WGAsfCodaShelter` (tier 1): the lantern-pattern stabiliser (`WGAsfLatticeStabiliser`: keeps 60% of Drift gain and
    hull soak off its ship for 9 kW, against the exotic matter stabiliser's 100% for 6 kW), the lantern pendant
    (`WGAsfLatticePendant`: 35% off its wearer, against the anchor charm's 50%) and Mooring pens (`WGAsfLodestarPen`). The Homeward
    pendant (`WGAsfHomewardPendant`) is the lantern pendant in another shape.
  - `WGAsfCodaHardening` (tier 2): the surge bus (`WGAsfSurgeBus`: no tripped breakers and no flicker), the watch lamp
    (`WGAsfWatchLamp`: nothing boards within 5 tiles of it, and it sounds when something boards elsewhere) and the
    hull scrubber (`WGAsfHullScrubber`: a point of soaked-in Drift a minute, once the ship is out of the Coda).
  - The survey array (`WGAsfSurveyArray`: scopes read clear for 1.5 km round the ship, and no blind wedges) is never
    researched. Its plans (`WGAsfBlueprintSurveyArray`) lie on each piece of Fallowstone (CodaSites), and only
    `WGAsfLathe` takes them.
  - The machines print as flatpacks, so anyone can be handed or sold one; only the ASF can make them. What each does
    is in the Lattice module (`WGCodaGearSystem`), tested by `WGCodaGearTest`. The pendant is drawn for the
    ASF; the other sprites are existing ones recoloured, standing in until they are drawn.
  - `WGAsfBountyFallowstone` pays 40 ARG for one record of Fallowstone (LostWorlds), what three of any other earn.
- Lantern Post clears drones within 1.5 km and keeps world-gen debris out of 800 m, like Hokkaido and Camelot.
- Roles and ID cards: a role takes the slot and carries the places, the pay, the playtime and the general doors
  (`Roles/jobs.yml`). The job is the ID card picked in the role's first loadout group (`Roles/cards.yml`, JobCards
  module), which carries the title, the icon, the tools and any door of its own.

  | Role | Job ID | Doors on top of `WGAsf` | Cards |
  |---|---|---|---|
  | Envoy (one slot) | `WGAsfEnvoy` | all of them | Envoy |
  | Concord | `WGAsfConcord` | infirmary, Esper Lab | Watch Officer (and the bridge), Medic (and the hangar), Handler |
  | Pathfinders | `WGAsfFieldResearcher` | bridge, hangar | Surveyor, Field Researcher, Pilot |
  | Stewards | `WGAsfColonist` | engineering and stores | Engineer, Quartermaster, Cook, Colonist (off duty, unpaid) |
  | Wardens | `WGAsfEnforcer` | bridge, security (the armoury) | Warden, Escort (and the hangar), Rescue (and the hangar and infirmary) |

  Medic is the doctor and paramedic; Rescue is the fire and rescue crew, with the jaws of life, an extinguisher and
  inflatable barriers and no medicine. The Envoy does the diplomacy, so there is no card for it. The Handler looks after
  Espers, with a health analyser, a clipboard, an echo meter, a portable test mat and a noise survey fork (Psionics
  module).

  Three roles keep the job ID they had before the cards, so saved characters, playtime, bans and saved crews carry over
  untouched: a character saved without a card gets the group's fallback, which is their old job. To tell a Handler or
  an Envoy from anyone else, ask `WGJobCardSystem.HasCard(user, "WGAsfHandler")`; access can't, since a whole role
  shares it.
- Access (`faction.yml`): every role has `WGAsf` (private rooms), and only the Envoy has `WGAsfCommand` (the envoy
  office, and the job slots at the station records console). `WGAsfInfirmary`, `WGAsfEsperLab`, `WGAsfHangar` and `WGAsfEngineering` have airlocks for the mapper but no
  door on Lantern Post yet. The shipyard console checks the ASF company, not ID access, since the buyer's ID sits in its
  slot; `AsfAccessTest` covers this.
- Each role has a purple PDA with its own trim, and each job an ID card whose symbol copies its job icon. The icons,
  symbols and the Concord trim are drawn by `Tools/_WG/Asf/gen_job_cards.py`.
- Official clothing: `WGAsfClothingUniformService`, `WGAsfClothingHeadBeret`, `WGAsfClothingOuterGreatcoat`.
  `Entities/clothing_wardrobe.yml` adds 19 more pieces, including the backpack, satchel and duffel the drobe sells.
- Cloaks (`Entities/cloaks.yml`): Lantern, Lantern open, Relay, Breakwater and Lumia, each with a hood its wearer
  raises from the cloak (`WGAsfClothingNeckCloak*`, `WGAsfClothingHeadHood*`). Sold at the drobe and in the neck
  loadouts. The outer loadouts offer the handler mantle and the same lab coats contractors get, armoured ones aside. The
  drobe also stocks the Esper wetsuits; those and their research live in the Psionics module.
- The Long Watch (`LongWatch/tailoring.yml`, `long_watch.ftl`), by Claude and Dot for Kiki: a uniform and a dress for each
  job, told apart by the shoulders (brass watch, teal science, ivory relief, lavender crew), three Luna lab coats, the
  Envoy's First Light coat, a parka, cap, scarf, gloves, boots, belt, lantern pack and the Lamplighter vacuum suit. The
  lantern guard plate is a light bulletproof vest and only in the Wardens' loadout; the drobe sells the
  rest. Each keeps the stats of the item it inherits. The set's phasers and gadgets are below. The drobe also has a few Dr. Luna plushies (`WGAsfPlushieLuna`), a moth plushie to hug or wear on the head. The
  Longest Night tree (`WGAsfLongestNightTree`) is winter scenery with lit lanterns, for admins and the mapper to place.
- Field gadgets (`Entities/gadgets.yml`, `gadgets.ftl`). Rollback: nothing about them is saved between rounds.
  - Ephemeris (`WGAsfEphemeris`, `WGEphemerisSystem`; Watch Officer, Surveyor): a GPS that also shows an arrow and the
    distance to the station that keeps the ASF Watch. On a map without it, the arrow goes to the nearest lit Vesper.
    Used in the hand, it swaps between the two.
  - Vesper (`WGAsfVesper`; in every ASF loadout): a lantern without a battery. It guides an Ephemeris only while it is
    lit and on the floor, so it can't be used to track a person.
  - Clef (`WGAsfClef`, `WGClefSystem`; Field Researcher): struck, it leans for six seconds to the nearest anomaly or
    artifact within 20 tiles that its user isn't carrying. Touched to an artifact, it is a node scanner.
  - Cadence (`WGAsfCadence`; Medic, Handler, Field Researcher): a health analyzer.
  - Eden (`WGAsfEden`; printed at `WGAsfLathe` without research): holds one seed, plant, organ or piece of meat and
    stops it rotting. Today only meat rots by itself.
  - First Snow (`WGAsfFirstSnow`; in the drobe): a light for the neck with room for one tiny item.
  - The arrow (`WGBearingComponent`) is shared by the Ephemeris and the Clef, and any item can use it.
- Lab room kit (`Lab/architecture.yml`, `lab.ftl`), for the mapper: ceramic, service, sensor and threshold floors, an
  older deck, a padded bulkhead, a smoked panel wall and a recessed window (`WGEsperLab*`). Its decals are tape, scuffs,
  paw prints, a tally, a mug ring and the cut edges that lay the ceramic over the older deck. All of it is scenery:
  nothing lights or reacts. Not on Lantern Post yet.
- Coilguns (`Entities/weapons.yml`): the Type-3 coil rifle (`WGAsfWeaponRifleCoil`) and Type-2 coil pistol
  (`WGAsfWeaponPistolCoil`), white frames after the Star Trek Type-3B phaser rifle. They are ballistic, but they fire
  caseless 4mm ferrite slugs from a coil barrel: nothing is ejected (`deleteOnSpawn`) and there is no bolt
  (`boltClosed: null`). Both share one slug (20 piercing, 0.15 AP). The rifle's longer coil gives x1.4 damage (28), speed 70,
  semi or fast 3-round bursts (about 210 dps sustained against the TSF Lecter's 192), 24 rounds; the pistol gives x1.1
  (22) at 5 shots a second, 15 rounds (about 110 dps against the TSF Mk58's 100). Faction gear tier 2 and 1, allowed for the ASF
  department. Research `WGAsfCoilArms` and print guns and magazines at `WGAsfLathe`. Wardens start with a pistol
  and a spare magazine.
  Loose slugs come in 60-round boxes (`WGAsfBoxCoilSlug`), printed under the same research.
- Phasers (`Entities/phasers.yml`, `phasers.ftl`): energy guns that trade the coilguns' damage for a choice of settings.
  Each starts on stun, a lilac bolt that tires as a disabler's does, and switches to kill, a violet beam, with a use in
  hand (the Voyager's first use wields it) or from the setting menu. Contraband as the coilguns are.

  | | Wisp (`WGAsfWeaponPhaserWisp`) | Meridian (`WGAsfWeaponPhaserMeridian`) | Voyager (`WGAsfWeaponPhaserVoyager`) |
  |---|---|---|---|
  | Role | pocket sidearm | service sidearm | two-handed carbine |
  | Stun hits to drop someone unarmoured | 4 | 3 | 3 |
  | Kill beam, heat | 22 | 28 | 32 |
  | Shots a second | 1.4 | 2 | 2.75 |
  | Full charge, stun or kill | 12 or 8 | 20 or 15 | 40 or 25 |
  | Power | its own, full again in 100 s | Comet power cell | Comet power cell |
  | Strength in the BalanceClasses arena, stun and kill | 0.8 and 0.5 (class 2) | 1.3 and 0.9 (class 3) | 1.6 and 1.2 (class 4), the coil rifle 1.6 |

  The Voyager's third setting, sweep, is a fan of seven weak stun bolts, 20 to a charge, for
  crowds up close. The light cells along each phaser go dark from the nose as it drains.

  The Meridian and Voyager take only the Comet (`WGAsfCometCell`), but the Comet runs anything an ordinary power cell
  does and refills in the same chargers, so it is worth having outside the ASF. It is a workhorse and not the best at
  any one thing:

  | Cell | Charge | A standard EMP leaves | |
  |---|---|---|---|
  | High-capacity | 1080 | nothing | |
  | Combat | 1080 | three quarters | the toughest |
  | **Comet** | **1500** | **over half** | the only one a phaser takes; printed by the ASF alone |
  | Hyper-capacity | 1800 | nothing | holds the most |
  | Microreactor | 720 | nothing | refills itself |

  A cell's EMP resistance now works for every cell that has one, which also covers the small power cage: a standard EMP
  leaves it most of its charge.

  Research `WGAsfPhaserArms` (tier 1) and `WGAsfPhaserVoyager` (tier 2),
  printed at `WGAsfLathe`, or bought with ARG. Wardens start with a Meridian and a spare Comet in place of a disabler,
  beside their coil pistol; every other role can pick a Wisp, a coil pistol or neither (`WGAsfSidearm`). The phaser sprites are
  placeholders until Cephalo's own are ready: the Long Watch's, after a pistol by Toriate and Cephalo; the beam and bolts are recoloured from the game's own.
  Checked by `AsfPhaserTest`. Rollback: nothing is saved.
- Hardsuits (`Entities/hardsuit.yml`), which replaced the modsuits below in the armoury, research, fabricator and grant
  kiosk, and which Pathfinders and Wardens can start in (`WGAsfLoadoutHardsuitPathfinder`). Both have a pop-up helmet
  with ear lamps and lilac dual-tube night vision, and lit parts (`WGGlowPartnerLayers`) that show in the dark. Values
  follow `Docs/_WG/ArmorBalance`.
  - Pathfinder (`WGAsfClothingOuterHardsuitPathfinder`, research `WGAsfFieldModsuit`, tier 1): ivory and violet with a
    honey lantern on the chest. Spends the T2 budget on blunt and heat, takes a fifth of a blast and a quarter of acid and
    radiation, and has a blast liner and a sealed layer.
  - Aegis (`WGAsfClothingOuterHardsuitAegis`, research `WGAsfAegisModsuit`, tier 2): the same frame in grey with less
    blast and acid protection and a built-in hardlight shield (300 charge) on the EnergyShield rules, raised by its action
    or by alt-clicking the worn suit. It leaves the neck slot free, but only one energy shield can run on a body.

  Harpies (plated wings), vox (room for the beak) and resomi have worn views of their own. Vulpkanin and canines,
  reptilians, feroxi and avali have their own helmets, with room for the muzzle, fin or ears that a sealed helmet hides.
  Pathfinders can pick a half-cape for the suit (`WGAsfClothingNeckHalfCapePathfinder`), which is looks only. The
  Pathfinder follows a design by Kiki (Layla-Veridian) and Dot. The sprites were drawn for the ASF; the layered files are in the team's Aseprite library. Checked by `AsfHardsuitTest`, `AsfHardsuitGlowTest` and `WGEnergyShieldTest`.
- Field modsuits (`Entities/modsuit.yml`), retired but kept for suits already owned: recolours of Goob's Minerva (RD) modsuit with a visor
  added (the Minerva's face is a plain plate). The Pathfinder
  (`WGAsfClothingModsuitField`, research `WGAsfFieldModsuit`, tier 1) is dark plating with bright violet trim and has the
  TSF M82c's armour (0.65 blunt and slash, 0.6 piercing, 0.95 speed) with better radiation cover; its chestplate takes no
  armour plates (Monolith#4845 removed them from every modsuit), and it covers harpy and IPC wings (`HarpyHideWings`) as hardsuits do. Both helmets have dual-tube night vision (lilac phosphor, toggled by action) and both boots are
  voidboots (`Magboots` with `requiresGrid: false`), so the magboots action holds them in place even off a hull. The sprites
  are repainted by colour role from the old recolour, with lower contrast and interior rivets folded into the plates,
  which had made them noisy; the silhouette edge stays a dark rim (as on the Minerva) so the suit reads against the
  floor. The Aegis (`WGAsfClothingModsuitAegis`, `WGAsfAegisModsuit`, tier 2) is grey plating
  with violet trim and a lit visor, keeps that armour and adds an M86 Mk.4-class personal shield (250
  charge, violet). The shield sits on the control unit (back slot), not the chestplate: a chestplate's item toggle also
  drives its seal, so toggling a shield there would drop the suit's pressure protection. `ShieldRequiresSeal`
  (`ShieldRequiresSealSystem`, the module's only C#) keeps the shield down until the suit is sealed and drops it when
  the suit unseals.

## Ported from Hullrot: Eclipsion

The wardrobe sprites and the seven hulls come from
[Eclipsion](https://github.com/eclipsion-team/eclipsion)'s DSM faction, renamed and rewritten for the ASF.

- Only assets whose `meta.json` gives an open licence (CC-BY-SA-3.0, Shiptest, tgstation and Baystation derived)
  were taken. Anything marked "all rights reserved" or under the Eclipsion Restricted Asset License was left out;
  don't port those without written permission from their team.
- The hulls (DSM Peasant, Impel, Gnosis, Redemptor, Imparator, Dragoon and Praxis; AGPL-3.0) were converted with
  prototypes Wolfgate lacks swapped for local ones and each DSM mount armed.
- The converted hulls were then fixed by hand: diagonal corners
  turned to fit the hull (Eclipsion's corner-specific diagonals all came in unrotated), cable nets pruned to loop-free
  trees that still reach every machine, and air supply added where the DSM layouts had none or too little (Porter,
  Bulwark, Lodestar, Guardian's gun bay, Lamplighter's engine room). Vigil and Gleaner stay without vents, like
  other fighters and pods their size. The Lamplighter also gained a research bay between the bridge corridor and the
  engine room (R&D server, protolathe, circuit imprinter, R&D and analysis consoles, an artifact analyzer pad and two
  extra APCs for the pad's 12 kW). The Bulwark's Serpent and the Guardian's Apollo sat on DSM mounts inside the
  hull behind blast doors, where ship rounds hit their own hull; they were moved to the Bulwark's starboard pad (3,2)
  and the Guardian's bow tip (8,20).
- The DSM thruster sprite was dropped: its fore and aft frames are 3/4 views, so no plume could leave the nozzle.
  `WGAsfThruster` and `WGAsfThrusterLarge` are the plan-view vanilla (Baystation) and Mono large thrusters recoloured
  to the ASF palette.

## Lore

- The ASF spans the solar system and a collection of alien species. Humanity is one member, not the driver.
- The moth fleet ended a human conflict and let humanity join.
- The ASF comes from our SS13 server, so its history overlaps the TSF's. In-game the two are not rivals.

## Pip

The ASF wardrobe sells two survey moths. Wear one in the neck slot and use Send Pip on a clear deck tile
within five tiles. Use it again on a nearby tile for an early return. The moth samples the air over the selected
tile and gives the reading to its wearer on landing. It cannot retrieve items, travel between ships or see
through doors. A pair of idle moths can meet briefly within three tiles.

`WGSurveyMothSystem` owns the trip and its temporary sprite. The item stays equipped with the brass perch
showing. The social partial handles light sources, idle taps and paired greetings. Both RSIs under
`LongWatch` are original AI-assisted artwork for this draft, awaiting a human finishing pass.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Asf/WGClefSystem.cs`](WGClefSystem.cs)
- [`Content.Server/_WG/Asf/WGEphemerisComponents.cs`](WGEphemerisComponents.cs)
- [`Content.Server/_WG/Asf/WGEphemerisSystem.cs`](WGEphemerisSystem.cs)
- [`Content.Server/_WG/Asf/WGSurveyMothComponent.cs`](WGSurveyMothComponent.cs)
- [`Content.Server/_WG/Asf/WGSurveyMothSystem.cs`](WGSurveyMothSystem.cs)
- [`Content.Server/_WG/Asf/WGSurveyMothSystem.Social.cs`](WGSurveyMothSystem.Social.cs)

### Shared

- [`Content.Shared/_WG/Asf/ShieldRequiresSealComponent.cs`](../../../Content.Shared/_WG/Asf/ShieldRequiresSealComponent.cs)
- [`Content.Shared/_WG/Asf/ShieldRequiresSealSystem.cs`](../../../Content.Shared/_WG/Asf/ShieldRequiresSealSystem.cs)
- [`Content.Shared/_WG/Asf/WGBearingComponent.cs`](../../../Content.Shared/_WG/Asf/WGBearingComponent.cs)
- [`Content.Shared/_WG/Asf/WGPip.cs`](../../../Content.Shared/_WG/Asf/WGPip.cs)

### Client

- [`Content.Client/_WG/Asf/WGBearingControl.cs`](../../../Content.Client/_WG/Asf/WGBearingControl.cs)
- [`Content.Client/_WG/Asf/WGBearingSystem.cs`](../../../Content.Client/_WG/Asf/WGBearingSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Asf/AsfAccessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfAccessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfCoilgunTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfCoilgunTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfDiskChuteTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfDiskChuteTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfFleetTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfFleetTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfGadgetsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfGadgetsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfGrantsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfGrantsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfHardsuitGlowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfHardsuitGlowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfHardsuitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfHardsuitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfLanternTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfLanternTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfModsuitTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfModsuitTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfPhaserTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfPhaserTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfPillarContractsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfPillarContractsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfRolesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfRolesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfShipWeaponsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfShipWeaponsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Asf/AsfSurveyMothTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Asf/AsfSurveyMothTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Asf/bounties.yml`](../../../Resources/Prototypes/_WG/Asf/bounties.yml)
- [`Resources/Prototypes/_WG/Asf/coda_survey.yml`](../../../Resources/Prototypes/_WG/Asf/coda_survey.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/armory.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/armory.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/banners.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/banners.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/cloaks.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/cloaks.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/clothing.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/clothing.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/clothing_wardrobe.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/clothing_wardrobe.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/devices.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/devices.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/disk_chute.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/disk_chute.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/drobe.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/drobe.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/gadgets.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/gadgets.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/hardsuit.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/hardsuit.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/modsuit.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/modsuit.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/phasers.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/phasers.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/ship_weapons.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/ship_weapons.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/vouchers.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/vouchers.yml)
- [`Resources/Prototypes/_WG/Asf/Entities/weapons.yml`](../../../Resources/Prototypes/_WG/Asf/Entities/weapons.yml)
- [`Resources/Prototypes/_WG/Asf/faction.yml`](../../../Resources/Prototypes/_WG/Asf/faction.yml)
- [`Resources/Prototypes/_WG/Asf/fleet.yml`](../../../Resources/Prototypes/_WG/Asf/fleet.yml)
- [`Resources/Prototypes/_WG/Asf/grants.yml`](../../../Resources/Prototypes/_WG/Asf/grants.yml)
- [`Resources/Prototypes/_WG/Asf/guidebook.yml`](../../../Resources/Prototypes/_WG/Asf/guidebook.yml)
- [`Resources/Prototypes/_WG/Asf/Lab/architecture.yml`](../../../Resources/Prototypes/_WG/Asf/Lab/architecture.yml)
- [`Resources/Prototypes/_WG/Asf/lantern.yml`](../../../Resources/Prototypes/_WG/Asf/lantern.yml)
- [`Resources/Prototypes/_WG/Asf/LongWatch/pip.yml`](../../../Resources/Prototypes/_WG/Asf/LongWatch/pip.yml)
- [`Resources/Prototypes/_WG/Asf/LongWatch/tailoring.yml`](../../../Resources/Prototypes/_WG/Asf/LongWatch/tailoring.yml)
- [`Resources/Prototypes/_WG/Asf/research.yml`](../../../Resources/Prototypes/_WG/Asf/research.yml)
- [`Resources/Prototypes/_WG/Asf/Roles/cards.yml`](../../../Resources/Prototypes/_WG/Asf/Roles/cards.yml)
- [`Resources/Prototypes/_WG/Asf/Roles/jobs.yml`](../../../Resources/Prototypes/_WG/Asf/Roles/jobs.yml)
- [`Resources/Prototypes/_WG/Asf/Roles/loadouts.yml`](../../../Resources/Prototypes/_WG/Asf/Roles/loadouts.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Asf/cloaks.ftl`](../../../Resources/Locale/en-US/_WG/Asf/cloaks.ftl)
- [`Resources/Locale/en-US/_WG/Asf/coda_survey.ftl`](../../../Resources/Locale/en-US/_WG/Asf/coda_survey.ftl)
- [`Resources/Locale/en-US/_WG/Asf/disk_chute.ftl`](../../../Resources/Locale/en-US/_WG/Asf/disk_chute.ftl)
- [`Resources/Locale/en-US/_WG/Asf/faction.ftl`](../../../Resources/Locale/en-US/_WG/Asf/faction.ftl)
- [`Resources/Locale/en-US/_WG/Asf/gadgets.ftl`](../../../Resources/Locale/en-US/_WG/Asf/gadgets.ftl)
- [`Resources/Locale/en-US/_WG/Asf/grants.ftl`](../../../Resources/Locale/en-US/_WG/Asf/grants.ftl)
- [`Resources/Locale/en-US/_WG/Asf/hardsuit.ftl`](../../../Resources/Locale/en-US/_WG/Asf/hardsuit.ftl)
- [`Resources/Locale/en-US/_WG/Asf/lab.ftl`](../../../Resources/Locale/en-US/_WG/Asf/lab.ftl)
- [`Resources/Locale/en-US/_WG/Asf/long_watch.ftl`](../../../Resources/Locale/en-US/_WG/Asf/long_watch.ftl)
- [`Resources/Locale/en-US/_WG/Asf/modsuit.ftl`](../../../Resources/Locale/en-US/_WG/Asf/modsuit.ftl)
- [`Resources/Locale/en-US/_WG/Asf/phasers.ftl`](../../../Resources/Locale/en-US/_WG/Asf/phasers.ftl)
- [`Resources/Locale/en-US/_WG/Asf/pip.ftl`](../../../Resources/Locale/en-US/_WG/Asf/pip.ftl)
- [`Resources/Locale/en-US/_WG/Asf/roles.ftl`](../../../Resources/Locale/en-US/_WG/Asf/roles.ftl)
- [`Resources/Locale/en-US/_WG/Asf/wardrobe.ftl`](../../../Resources/Locale/en-US/_WG/Asf/wardrobe.ftl)
- [`Resources/Locale/en-US/_WG/Asf/weapons.ftl`](../../../Resources/Locale/en-US/_WG/Asf/weapons.ftl)

### Textures

- [`Resources/Textures/_WG/Asf/Clothing/Back/backpack.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/backpack.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/duffel.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/duffel.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Back/satchel.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Back/satchel.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Hands/gloves.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Hands/gloves.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Hands/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Hands/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Hands/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Hands/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/beret.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/beret.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/beret_plumed.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/beret_plumed.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/cap.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/cap.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/conductor_cap.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/conductor_cap.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/eva.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/eva.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hardsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hardsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hardsuit_pathfinder.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hardsuit_pathfinder.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hood_breakwater.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hood_breakwater.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hood_lantern.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hood_lantern.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hood_lantern_open.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hood_lantern_open.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hood_lumia.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hood_lumia.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/hood_relay.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/hood_relay.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Head/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Head/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/cape.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/cape.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/capelet.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/capelet.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/cloak_breakwater.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/cloak_breakwater.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/cloak_lantern.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/cloak_lantern.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/cloak_lumia.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/cloak_lumia.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/cloak_relay.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/cloak_relay.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/envoy_shroud.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/envoy_shroud.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/half_cape_pathfinder.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/half_cape_pathfinder.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/lantern_pendant.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/lantern_pendant.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Neck/researcher_shroud.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Neck/researcher_shroud.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/eva.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/eva.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/explorer_labcoat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/explorer_labcoat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/greatcoat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/greatcoat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/haori.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/haori.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/hardsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/hardsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/hardsuit_pathfinder.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/hardsuit_pathfinder.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/labcoat.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/labcoat.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/parade.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/parade.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/OuterClothing/robe.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/OuterClothing/robe.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Shoes/boots.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Shoes/boots.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit_aegis.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Shoes/modsuit_aegis.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/casual.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/casual.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/colonist.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/colonist.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/formal.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/formal.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/medic.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/medic.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/researcher.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/researcher.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/service.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/service.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt.rsi/)
- [`Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt_black.rsi/`](../../../Resources/Textures/_WG/Asf/Clothing/Uniforms/starfleet_jumpskirt_black.rsi/)
- [`Resources/Textures/_WG/Asf/Effects/phaser.rsi/`](../../../Resources/Textures/_WG/Asf/Effects/phaser.rsi/)
- [`Resources/Textures/_WG/Asf/Effects/ship_beams.rsi/`](../../../Resources/Textures/_WG/Asf/Effects/ship_beams.rsi/)
- [`Resources/Textures/_WG/Asf/Interface/job_icons.rsi/`](../../../Resources/Textures/_WG/Asf/Interface/job_icons.rsi/)
- [`Resources/Textures/_WG/Asf/Interface/research_disciplines.rsi/`](../../../Resources/Textures/_WG/Asf/Interface/research_disciplines.rsi/)
- [`Resources/Textures/_WG/Asf/Lab/Floor/marks.rsi/`](../../../Resources/Textures/_WG/Asf/Lab/Floor/marks.rsi/)
- [`Resources/Textures/_WG/Asf/Lab/Tiles/attributions.yml`](../../../Resources/Textures/_WG/Asf/Lab/Tiles/attributions.yml)
- [`Resources/Textures/_WG/Asf/Lab/Tiles/ceramic.png`](../../../Resources/Textures/_WG/Asf/Lab/Tiles/ceramic.png)
- [`Resources/Textures/_WG/Asf/Lab/Tiles/old_deck.png`](../../../Resources/Textures/_WG/Asf/Lab/Tiles/old_deck.png)
- [`Resources/Textures/_WG/Asf/Lab/Tiles/sensitive.png`](../../../Resources/Textures/_WG/Asf/Lab/Tiles/sensitive.png)
- [`Resources/Textures/_WG/Asf/Lab/Tiles/service.png`](../../../Resources/Textures/_WG/Asf/Lab/Tiles/service.png)
- [`Resources/Textures/_WG/Asf/Lab/Tiles/threshold.png`](../../../Resources/Textures/_WG/Asf/Lab/Tiles/threshold.png)
- [`Resources/Textures/_WG/Asf/Lab/Walls/bulkhead.rsi/`](../../../Resources/Textures/_WG/Asf/Lab/Walls/bulkhead.rsi/)
- [`Resources/Textures/_WG/Asf/Lab/Walls/observation.rsi/`](../../../Resources/Textures/_WG/Asf/Lab/Walls/observation.rsi/)
- [`Resources/Textures/_WG/Asf/Lab/Windows/recessed.rsi/`](../../../Resources/Textures/_WG/Asf/Lab/Windows/recessed.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/beacon.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/beacon.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/belt.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/belt.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/boots.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/boots.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/cap.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/cap.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/cell.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/cell.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/clef.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/clef.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/dress_crew.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/dress_crew.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/dress_relief.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/dress_relief.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/dress_science.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/dress_science.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/dress_watch.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/dress_watch.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/envoy_coat.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/envoy_coat.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/gloves.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/gloves.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/guard_plate.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/guard_plate.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/lamplighter_helmet.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/lamplighter_helmet.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/lamplighter_suit.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/lamplighter_suit.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/lantern_pack.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/lantern_pack.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/longest_night_tree.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/longest_night_tree.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/luna_dawn.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/luna_dawn.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/luna_dusk.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/luna_dusk.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/luna_tide.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/luna_tide.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/meridian.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/meridian.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/moth.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/moth.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/orrery.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/orrery.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/parka.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/parka.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/pen.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/pen.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/pendant.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/pendant.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/pip_flight.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/pip_flight.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/plush.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/plush.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/pulse.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/pulse.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/scarf.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/scarf.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/seed.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/seed.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/uniform_crew.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/uniform_crew.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/uniform_relief.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/uniform_relief.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/uniform_science.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/uniform_science.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/uniform_watch.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/uniform_watch.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/voyager.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/voyager.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/voyager_carry.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/voyager_carry.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/winter.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/winter.rsi/)
- [`Resources/Textures/_WG/Asf/LongWatch/wisp.rsi/`](../../../Resources/Textures/_WG/Asf/LongWatch/wisp.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Devices/pda.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Devices/pda.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/grant_ticket.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/grant_ticket.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Misc/id_cards.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Misc/id_cards.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/flutter.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/flutter.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/hummingbird.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/ShuttleWeapons/hummingbird.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_pistol_mag.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_pistol_mag.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_rifle_mag.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_rifle_mag.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug_box.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/Ammunition/coil_slug_box.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_pistol.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_pistol.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle.rsi/)
- [`Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle_inhands_32x.rsi/`](../../../Resources/Textures/_WG/Asf/Objects/Weapons/Guns/coil_rifle_inhands_32x.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Banners/federation.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Banners/federation.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Banners/marine.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Banners/marine.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/drobe.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/drobe.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/fabricator.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/fabricator.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/grant_kiosk.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/grant_kiosk.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Piping/asf_disposal.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Piping/asf_disposal.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/shipyard_screen.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/shipyard_screen.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/thruster.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/thruster.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/thruster_large.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/thruster_large.rsi/)
- [`Resources/Textures/_WG/Asf/Structures/Wallmounts/asf_disk_sign.rsi/`](../../../Resources/Textures/_WG/Asf/Structures/Wallmounts/asf_disk_sign.rsi/)

### Maps

- [`Resources/Maps/_WG/Asf/lantern.yml`](../../../Resources/Maps/_WG/Asf/lantern.yml)

### Shared maps

- [`Resources/SharedMaps/_WG/Asf/bulwark.yml`](../../../Resources/SharedMaps/_WG/Asf/bulwark.yml)
- [`Resources/SharedMaps/_WG/Asf/gleaner.yml`](../../../Resources/SharedMaps/_WG/Asf/gleaner.yml)
- [`Resources/SharedMaps/_WG/Asf/guardian.yml`](../../../Resources/SharedMaps/_WG/Asf/guardian.yml)
- [`Resources/SharedMaps/_WG/Asf/lamplighter.yml`](../../../Resources/SharedMaps/_WG/Asf/lamplighter.yml)
- [`Resources/SharedMaps/_WG/Asf/lodestar.yml`](../../../Resources/SharedMaps/_WG/Asf/lodestar.yml)
- [`Resources/SharedMaps/_WG/Asf/porter.yml`](../../../Resources/SharedMaps/_WG/Asf/porter.yml)
- [`Resources/SharedMaps/_WG/Asf/revelation.yml`](../../../Resources/SharedMaps/_WG/Asf/revelation.yml)
- [`Resources/SharedMaps/_WG/Asf/surveyor.yml`](../../../Resources/SharedMaps/_WG/Asf/surveyor.yml)
- [`Resources/SharedMaps/_WG/Asf/vigil.yml`](../../../Resources/SharedMaps/_WG/Asf/vigil.yml)

### Guidebook

- [`Resources/ServerInfo/_WG/Asf/Guidebook/Factions/Asf.md`](../../../Resources/ServerInfo/_WG/Asf/Guidebook/Factions/Asf.md)
- [`Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Revelation.md`](../../../Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Revelation.md)
- [`Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Surveyor.md`](../../../Resources/ServerInfo/_WG/Asf/Guidebook/Shipyard/Surveyor.md)

### Tools

- [`Tools/_WG/Asf/gen_job_cards.py`](../../../Tools/_WG/Asf/gen_job_cards.py)

## Non-modular edits

- [`Content.Client/UserInterface/Systems/Storage/Controls/StorageWindow.cs`](../../../Content.Client/UserInterface/Systems/Storage/Controls/StorageWindow.cs): a grid container starts at 1x1, so a one-slot storage never built its slot and crashed the client
- [`Content.Server/_NF/BountyContracts/BountyContractSystem.Ui.cs`](../../_NF/BountyContracts/BountyContractSystem.Ui.cs)
  - whose crew can't be picked as a contract's target
  - ASF crew have a record at their station and on ships they buy, but aren't listed as targets
- [`Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs`](../../../Content.Shared/Disposal/Unit/SharedDisposalUnitSystem.cs): a dumped bag keeps what the unit doesn't take
- [`Content.Shared/Power/EntitySystems/SharedBatterySystem.cs`](../../../Content.Shared/Power/EntitySystems/SharedBatterySystem.cs): resistance has to lower the drain before the battery pays it, or a combat cell and a Comet lose everything
- [`Resources/Prototypes/_Mono/Entities/Objects/Misc/loot.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Misc/loot.yml): ASF crystal bounties
- [`Resources/Prototypes/_Mono/Guidebook/factions.yml`](../../../Resources/Prototypes/_Mono/Guidebook/factions.yml)
- [`Resources/Prototypes/_Mono/Guidebook/shipyard.yml`](../../../Resources/Prototypes/_Mono/Guidebook/shipyard.yml)

<!-- WOLFGATE-GENERATED END -->

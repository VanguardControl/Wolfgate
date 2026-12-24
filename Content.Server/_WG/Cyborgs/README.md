# Cyborgs

Quality-of-life changes for player cyborgs, so one can do a ship job without a second pair of hands or a charger
on board.

It also covers player AI cores; see **Station AI** below.

- **Construction stock** (`materials.yml`): the construction module's stacks start stocked and gain reinforced
  glass. The cheap ones (steel, glass, plastic, rods) carry `WGBorgStackRefill`, and
  `WGBorgStackRefillSystem` adds one unit every five seconds, up to the component's target, paid for out of the
  cyborg's cell (`chargePerUnit`, 20 J a sheet and 40 J a medical pack). It never spends the last quarter of the
  cell, so restocking can't run the cyborg flat. Plasteel and reinforced glass are issued once.
- **Gripper module** (`gripper_module.yml`): every cyborg type that has a tool module also starts with this one, which
  uses no spare slot. Its four droppable hands take loose items (two hands with the same list), anything that stacks, and
  an ID card. The loose list holds power cells, tanks and fuel, flatpacks, vouchers, vehicle keys and heavy vehicle
  licences, cyborg modules, reactor parts, PDA cartridges, ship harpoons, mech equipment, tether installers, vehicle
  ammo boxes, wheels, repair kits and beacons, and anything that opens in hand (presents, drone data recorders). Coils of rope and power cord are stacks. To let a
  cyborg do one more job, add the item's component to both loose lists. What is stuck fast, such as a harpoon in a hull,
  has to be pried loose before a gripper takes it. Two-handed gear goes in one hand, so
  `WGBorgMechGearSystem` stops a cyborg swinging or firing mech equipment it carries; gear fitted to a mech still works
  for a cyborg pilot. `wgLabel` on a hand sets what it says it takes while empty.
- **Construction module**: 11 hands. Six building stacks, the RPED, and grippers for a construction bag, a circuit board,
  any floor tile and a beaker. The advanced tool module has no RPED.
- **Flight**: the fire extinguisher and jetpack modules carry the GPS module's items and open on the extinguisher or
  jetpack (`wgOpenFirst`). Types that start with a jetpack don't also start with the GPS module.
- **Fitting itself**: `WGBorgSelfInstallSystem` lets a cyborg put a module or power cell into its own chassis, by using a
  held one on itself or from the item's verb. The panel has to be open, and it takes five seconds that moving or damage
  breaks, so it is no swap to make in a fight. A cell is swapped in one go, because without a cell the cyborg loses its
  modules and with them the hand holding the new one.
- **Module selection**: a module opens on its first built-in tool (`BorgSystem.FirstHand`) instead of a gripper hand.
- **Modules from saved ships** can be older than their prototype. On select, `DroppableBorgModuleSystem.Refresh` gives a
  module its current hands, whitelists and labels, and puts down what was in a hand it lost.
  `WGBorgOldModuleSystem` does that on install for a module that lost all of them, such as a tool module from before the
  gripper module. A cyborg without a gripper module is first given one, with an extra slot if none is free, and that takes
  over the old module's ID card with its deed, access and messages. If the chassis refuses the module, the card is kept in
  the chassis for the next one. In a cyborg that has a gripper module, a used card (a deed, access or messages) replaces
  the cyborg's own if that is unused. `BorgSystem.OldItems` swaps built-in items the same way, and first empties an old
  RPED and puts down tiles a player added to an old stack.
- **Part exchanger**: a cyborg has no free hand to take parts out with, so `WGBorgRpedSystem` gives it a verb that empties
  the RPED onto the floor.
- **Scanners**: the RCD module also carries a gas analyzer, geiger counter and t-ray scanner.
- **Headlight**: back as a toggle action, lighting the chassis sprite where it has a light layer. A marked edit on
  `BaseBorgChassis`.
- The recharging ship repair device in the RCD module starts full.
- **Power**: every chassis has `BatteryDrinker`, so alt-clicking an APC or a loose cell drains it into the cyborg's
  own cell; `WGBorgPowerSystem` points the drinker at the cell slot and names the installed cell on examine. Job
  cyborgs start on a high-capacity cell.
- **Bank**: every chassis has `BankAccount`, which resolves to the player's selected character, so ATMs, pay and
  purchases work. Cash goes in the gripper module's stack hand.
- **Medical** (`medical.yml`): the treatment module's stacks refill from the cell and it carries the defibrillator,
  so the defibrillator module is no longer a default. The advanced treatment module has four beaker hands and a
  hand labeler.
- TSF and PDV engineer and medical cyborgs have four spare module slots instead of two.
- Every chassis has `Buckle` and `Climbing`, so a cyborg can take a seat and get onto a table.
- Every chassis has `Targeting`, so a cyborg picks the limb it attacks or treats; it still takes hits whole (`BorgLimbAimTest`).
- **Ships** (`id.yml`): the gripper module has a hand holding a cyborg ID card, which goes in a shipyard console
  to buy a ship and unlocks that ship's consoles, through the stock ID card paths. The card stands in for the worn
  ID a cyborg can't have: `WGBorgIdCardServerSystem` files the cyborg on the sector records service when a player
  takes the chassis, so the card carries a crew record key, and `WGBorgIdCardSystem` has access readers count the
  card while its module is put away. Ship access and crews read it as the cyborg's own card, so a crew ship's
  doors open for a cyborg in the crew. A cyborg that spawns into a job has no gripper module until it picks a type, so
  it is issued the card in its chassis at spawn; the gripper module then carries that card in place of its own.

- **PDA** (`pda.yml`): every chassis is its own PDA, with a vagrant's apps (those of `BasePDA` plus the ones every
  PDA gets in code) and its ID, pen and other slots locked, opened from the Open PDA action in stock mode or the
  HUD modular interface button in SS13 mode. The cartridge slot is open to
  the cyborg itself only (`WGBorgCartridgeSlotSystem`). Apps that read an ID card (NanoChat) read
  the cyborg's issued card; `WGBorgPdaSystem` names the PDA after the cyborg and sends app notifications to the
  cyborg's chat, since the stock path only tells whoever carries a PDA. A marked edit on `BaseBorgChassis`.

- **Encryption keys**: every chassis has eight key slots. Unlock the chassis, open its panel with a screwdriver and
  use a key on it; wirecutters take them all out. The stock key path (`IntrinsicRadioKeySystem`) would replace the
  cyborg's radio channels with its keys', so `WGBorgRadioKeysServerSystem` puts the built-in channels back on top,
  and takes the type's channels as the new built-in set when a type is picked. While an AI drives the cyborg it
  keeps the AI's channels and updates the ones it restores. The Corvax back-to-AI action restores no channels (only
  removing the controller does), so the system gives the cyborg its own back when that action or a reopened core
  (`WGAiCoreGhostRoleSystem`) lets the AI go. The key holder isn't networked, so
  `WGBorgRadioKeysSystem` opens the slots from the networked lock right before each use or examine. A marked edit on
  `BaseBorgChassis`.
- **NCI AK-220 weapon module** (`nci_ak220.yml`): Viper Assault starts with a one-handed AK-220 with integrated,
  self-refilling caseless ammunition and a machete; it has no detachable magazine or manual bolt.
- **Opt-in SS13 cyborg mode** (`WolfgateCVars.BorgSs13Mode`, `WGBorgModeServerSystem`): a persistent client
  option under **Wolfgate › Interface › Cyborg**, off by default. When a player takes a cyborg chassis, the server
  reads their setting once and stores it on the chassis (`WGBorgSs13ModeComponent`); changing the option in game
  does not affect the current chassis, and the new value applies to the next spawn. Off keeps the stock cyborg
  modules, per-module hands, action-bar buttons, PDA action and physical-only machine use; on replaces them with the
  SS13 module tray, HUD, upgrades and wireless machinery below. `BorgModuleTrayTest` covers the default, spawn-time
  snapshot and respawn behavior.
- **Wireless machinery** (`WGBorgRemoteInteractionSystem`): in SS13 mode, like an SS13 cyborg, a cyborg can work
  electrical machinery (APCs, substations, SMES, air pumps and other atmospherics, computers and consoles, and any
  other AI-controllable machine) from up to seven tiles away with an unobstructed line of sight, without standing
  next to it. On a locked ship the target must belong to a ship the cyborg has access to (deed, allow list, crew,
  company, faction or guest access); an unlocked or public ship lifts that check. The existing AI whitelist,
  power, UI and machine-specific checks still decide whether the machine responds. A held tool cannot reach farther
  through the link; using a tool on remote machinery activates the machine instead. `BorgRemoteInteractionTest`
  covers range, sight, locked, unlocked, public, guest and other-ship cases.
- **Module tray and HUD** (`BorgModuleTrayComponent`, `BorgSystem.ModuleTray`, `WGBorgHud`, SS13 mode only): installed modules fill
  an item tray, and a cyborg has three physical module-slot hands. Selecting an entry in the tray moves that item out
  of its module and into a free slot hand; storing it puts it back in the module. Like SS13, the tray and module
  controls are part of the game HUD, not a separate window: a bottom row shows the modular interface (PDA) button,
  the three numbered module slots, the store button and the model/tray icon, and clicking the model icon opens the
  equipment tray grid above it. The stock hand hotbar is hidden while this HUD is active, and the old PDA and tray
  action-bar buttons are gone; module swap actions no longer populate the action bar either. The swap-hands keys cycle
  the three module slots and keep the HUD's active slot in
  step. Tray cells, corners and the close arrow use the SS13 HUD theme's `storage_cell`, `storage_corner_*` and
  `storage_close` sprites, ported from NovaSector's `icons/hud/screen_*.dmi` into
  `Resources/Textures/_WG/Cyborgs/Hud/storage_theme.rsi`, so the Syndicate/Operative and other themes match SS13;
  the close tab sits beside the bottom-right cell.
  The tray lists each fixed tool once even when several modules provide it (the stock
  engineering cyborg's duplicate wirecutters, for example). Stack counts appear on tray and slot icons; refillable
  stacks say they restock from the cell, while one-off stacks keep their visible finite stock. Pressing Q on a fixed
  module item returns it to its module instead of dropping it; gripper items still drop onto the floor, and their
  tray and slot icons grey out to show the item is no longer there. The interface is
  server-authoritative: every selection, slot activation, store request and use checks that the item's module is
  still installed in the chassis. Removing a module stows its slotted items back in it, clears their slots and drops
  its tray entries; reinstalling it restores them. The cyborg maintenance window (`BorgMenu`, opened from its
  self-activation verb) keeps the sprite, name, brain, battery, module list and installed upgrades. The HUD
  icons are ported from SS13's `icons/hud/screen_cyborg.dmi` (tgstation, via NovaSector commit
  `987e22df42e43c9793622708ed1ccb9967cff1fa`; CC-BY-SA-3.0) and converted to
  `Resources/Textures/_WG/Cyborgs/Hud/screen_cyborg.rsi`; the modular interface button overlays the tablet sprite
  from NovaSector's `icons/obj/devices/modular_pda.dmi` (same commit and license), converted to
  `Resources/Textures/_WG/Cyborgs/Hud/modular_pda.rsi`; see their `meta.json` files for attribution.
  `BorgModuleTrayTest` covers tray filling, three-slot hand limits, storing, stale selections, UI updates, the
  HUD controls on the client and upgrades.
- **Module upgrades** (`BorgUpgradeComponent`, `BorgSystem.Upgrades`, SS13 mode only): upgrade chips fit into a cyborg's chassis
  (using one on an open chassis, from its own self-install or the public API). An upgrade can add, remove or replace
  equipment in matching installed modules, restricted by borg model and module filters. The original module
  definitions are kept on the module so removing the upgrade restores them; overlapping upgrades are recomputed in
  install order and old items or placeholders are removed rather than orphaned. Installed upgrades drop with the
  chassis and are shown in the cyborg window. `upgrades.yml` declares the common mining, janitor, medical and
  engineering upgrades; the janitor bluespace trash bag upgrade gives the bag a doubled storage grid rather than
  only a blue sprite.

`BorgPdaTest` covers the apps, the HUD button and a cyborg's NanoChat, `BorgStackRefillTest` the issued kit and the
cell-paid refill, `BorgPowerTest` the drinker lookup, `BorgShipPurchaseTest` a cyborg buying a ship with its card,
`BorgShipAccessTest` a crew door admitting it, and `BorgRadioKeysTest` the lock-gated key slots and channels, and an AI's return. `BorgCardRecordTest` covers the
record and owner of a built cyborg's card. `BorgSelfServiceTest` covers fitting
itself, the gripper, carried mech gear, harpoon guns, rope and anchor eyes, module selection, old modules, the RPED verb, the cartridge slot and the starting modules.

- **Hat** (`hats.yml`): the cyborg jobs have a Loadout button with one optional group, `WGBorgHat`, holding the free
  looks-only hats of the shared `ContractorHead` list. `StationSpawningSystem.EquipBorgHat` puts the pick in the
  chassis's head slot at spawn; picking a cyborg type later keeps it. `BorgHatTest` covers it.
- **Cyborg description**: a character has a second description, set from the button under its headshot in the
  character editor, that shows on examine while it plays a cyborg. A job cyborg spawns as its chassis, so the stock
  spawn path never gives it the character's description; `WGBorgDescriptionSystem` puts the cyborg description on
  the chassis after spawn (`PlayerSpawnCompleteEvent`). It follows the flavor-text cvar, and is stored in the
  profile's `cyborg_description` column (`WolfgateCyborgDescription` migration). `BorgDescriptionTest` covers the
  profile round trip and the spawn.
- **Adult cyborg description**: written from the Anatomy tab and stored with the anatomy (`BorgNsfwText`).
  `WGBorgAdultDescriptionSystem` puts it on the chassis at spawn, server only, and offers it as an examine button to
  players who may read adult descriptions, while the cyborg's own player has adult content on and is present.

## Station AI

- **Reopening abandoned cores** (`WGAiCoreGhostRoleSystem`): AI brains inherit the posibrain's toggleable ghost role,
  which strips the ghost-role components on take and on ghost, so a core whose player ghosted stayed empty for the
  round. Every five seconds the system puts the ghost role back, from the brain's prototype, on any brain that sits
  in a core with no mind and isn't out controlling a borg. Brains spawned without a ghost role (job AIs) are left
  alone. Any borg the old AI ghosted out of is released, so it can't hand that player back into the reopened core.
  A core kept for a crew's AI opening (`WGAiCoreReserved`, module ShipAi) stays closed while it is kept.
  A core on an NPC encounter hull (`WGNoGhostRolesComponent` on the grid) is never reopened; one rebuilt there by a
  ship repair loses its ghost role as it spawns (`WGNoGhostRolesSystem`), and the check takes off any left over.
- **Leaving a core** (`WGAiCoreExitSystem`): every ship and faction AI has a Leave Core action, which asks first and then
  ghosts the player. They can't return to that mind, but once the core is open to ghosts again they can take its ghost
  role like anyone else, as a new character.
- **Closing a core** (`WGAiCoreExitSystem`): a ship's owner can right-click an AI core aboard and close it to ghosts
  (`WGAiCoreClosedComponent`) or open it again. An AI already in a closed core stays until it leaves.
- **Names**: a player who takes an AI ghost role is named after the Cyborg name in their selected character's
  loadout (character editor, Jobs tab, Cyborg's loadout button), if they set one; otherwise the core keeps its
  themed random name. The Station AI job and its loadout are hidden from the editor, so the cyborg name stands in.
  The brain, its mind and the core are all renamed.
- **Off-grid borgs** (`WGAiRemoteLinkSystem`): an AI can still only take control of networked borgs on its core's
  grid, but every borg it controls is linked to it (`WGAiRemoteLinkComponent`). It can list and reconnect to a
  linked borg anywhere on the same map, on any layer of the same planet, and between space and a planet whose comms are
  up (`WGPlanetCommsSystem.CanReach`); a private map, such as an FTL jump, is out of reach. That is checked as the AI
  takes the borg, and one it is already driving stays driven. An AI that comes back from
  a borg off its core's grid gets its eye back where it left it. Another AI taking the borg moves the link; pulling the network device
  breaks it. Hooked into the Corvax-Next `AiRemoteControlSystem` by marked edits. A marked guard in its
  `ReturnMindIntoAi` leaves the AI in its borg when the core has been destroyed, where it used to throw on the
  deleted brain.
- **Faction company**: the TSFMC and PDV AI brains carry `Company`, so they pass their faction's requisition station
  and overwatch console readers. So do the TSF and PDV borg chassis, so built and ghost-role borgs (and an AI
  controlling one) pass them too, not only job-spawned borgs.
- **Overwatch view** (`WGAiOverwatchSystem`): an AI can view a marine's camera through an overwatch console. An AI
  moves its remote eye rather than its brain, so the eye is marked (`WGAiOverwatchEyeComponent`) and moving it ends
  the feed; marked edits in the Rat `OverwatchSystem` hand the view back to the eye instead of the brain. On the
  client, a `StationAiOverlay` partial skips the camera static while a feed is up, and while the AI flies from the
  external ship camera.
- **The AI's eye** (`WGAiEyeSystem`): every eye or hologram a core makes is marked (`WGAiEyeComponent`). One deleted
  with the ship or drone it was over is replaced at the core. A client drops an eye it hasn't been sent for five minutes
  (`net.pvs_evict_seconds`), such as during a long feed, and gets it back as a new entity; the system sends the movement
  relay again as the AI returns to it, or the client stops predicting the eye and it snaps about.
- **Consoles**: the drydock consoles and terminal, and the TSFMC and PDV station administration consoles, take an AI
  under the company, access and payment rules a person meets there. On a commanded ship the terminal takes only those with standing there. The mobile
  drydock console has an AI wire, and cutting one closes the window an AI has open. An AI works machines on its core's
  grid only, holopads and doors aside, and those marked `wgNeedsCamera` only while its cameras cover them
  (`SharedStationAiSystem.WGInReach`, checked on every message). The chop shop takes no AI. An AI with no company breaks hulls for its
  ship's company (`WGDrydockSystem.BreakerCompany`), so a faction can't use it on the faction's own ships.
- **Doors** (`WGAiDoorSystem`): an AI works the doors of its own grid, and of the other grids of the same station, at
  once. A docked ship is a station of its own, so its doors aren't the station AI's. On any other ship an AI gets
  emergency access alone, on an airlock within three tiles of the crewmate it watches by body camera, after ten seconds
  in which the door beeps. The crewmate has to be alive and someone the AI's overwatch console offers. That, the
  distance, the AI wire, the power and the AI still having a player are checked every second and at the end.
  The rule sits where every door menu message arrives (`SharedStationAiSystem.OnRadialMessage`), and the client's menu
  only follows it. Each change goes to the admin log.
- **Ship systems** (`WGAiSystemsMenuSystem`): one action lists the consoles on the core's grid the AI could click now,
  with power, a whole AI wire and a camera on them, and picking one clicks it for the AI.
- **Alarms** (`WGAiAlarmSystem`): the same menu lists the ship's latest alarms. Every three seconds, for ships with an
  AI awake, it compares the rooms atmos has venting, burning tiles, APCs without supply and the people aboard with the
  last look; what was so at the first look is no news. Each kind speaks at most once in 30 seconds, adding up. View Alarm
  moves the AI's eye to the latest one, and mute stops the chat lines and the sound. A boarding is a living person or
  cyborg who isn't the ship's owner, on its access list, in its linked crew or company, trusted by its command, of its
  faction or the AI's, or its NPC crew. Animals don't count, nor the AI's own cyborg, cyborgs that were aboard before
  the AI or before their player, or a crew member who comes back in a new body under the same name. A station takes
  visitors, so there only someone of a company at war with it counts. Someone inside something, cloaked or disguised
  raises nothing until they show themselves. Boarders are never named, and get a place only once a camera shows them.
- **Bank**: the AI's brain carries `BankAccount`, so it pays from and is paid into the selected character of whoever is
  playing it. That reaches vending machines, cargo order consoles, drydock berths and bookings, and what hails to the helm
  demand. Shipyards refuse an AI, in its core or driving a borg (`ShipyardSystem.WgRefuses`), but for one selling its own
  ship from the helm. A drydock keeps the
  character who paid, as a core can change hands before the job ends: a booking lapses then, and a refund goes to that
  character. A booking is the AI's, whether it made it from its core or a borg, and is charged to whichever of them its
  player is in when the ship arrives. The shift-end panel is closed to an AI (`WGShiftEndSystem.CanBank`), but
  for the sale of a ship it bought.
- **Spotlight** (`WGAiSpotlightSystem`): with the camera lights on, the AI's client lights the spot under its cursor.
  Nobody else sees that light, and photos leave it out.
- **Hologram** (`WGAiHologramSystem`): an AI picks the figure holopads show for it from its Change Hologram action. The
  figures are the `WGAiHologram` entities in `ai_holograms.yml`, from art already in the game.
- **AI ship cyborgs** (`ai_ship.yml`): each ship with an AI core that players can buy or redeem carries a cyborg its AI
  can take over from Remote Devices: `WGBorgAiShip`, a generic cyborg, on the Scarab, Vrakritatat, Arkansaw and
  Skelraak, and `WGBorgAiShipTSF`, a TSF engineer, on the Flyssa and Luda. Its brain slot holds the network device, so
  no player brain fits until someone takes that out, and it has no ghost role. Its cell doesn't drain until an AI takes
  it. Ship locks treat it like any cyborg: the owner adds its card, or the AI opens the door from its core. The cyborg of an
  AI that [owns its ship](../ShipAi/README.md) opens that ship's doors by itself. Mobs aren't
  saved in map files, so the maps hold a spawner (`WGSpawnBorgAiShip`, `WGSpawnBorgAiShipTSF`). A new AI ship needs the
  spawner near its core and the price raised by 2,100 (generic) or 6,900 (TSF): what the cyborg appraises at with every
  module's tools out, plus about 25%. Add the ship to `WGAiShipCyborgTest`, which checks its core and its cyborg, and
  that each kind of cyborg appraises at no more than its amount. It doesn't look at the ship's price, so check by hand
  that the amount was added.

`WGAiCoreTest` covers reopening, leaving and closing a core, the borg exception, the profile name, the borg link, a core
destroyed under a borg-bound AI, the overwatch view and the chassis company. `WGAiEyeTest` covers the replaced eye, the relay
sent again, a borg on another planet layer and the holograms, `WGAiConsoleTest` the consoles, whose hulls an AI may break
and the cockpit, `WGAiDoorTest` the doors, `WGAiSystemsTest` the menu and alarms, and `WGAiBankTest` the account.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Cyborgs/AtmosphereSystem.WGAiAlarm.cs`](AtmosphereSystem.WGAiAlarm.cs)
- [`Content.Server/_WG/Cyborgs/BorgSystem.ChargeUi.cs`](BorgSystem.ChargeUi.cs)
- [`Content.Server/_WG/Cyborgs/BorgSystem.FirstHand.cs`](BorgSystem.FirstHand.cs)
- [`Content.Server/_WG/Cyborgs/BorgSystem.Mode.cs`](BorgSystem.Mode.cs)
- [`Content.Server/_WG/Cyborgs/BorgSystem.ModuleTray.cs`](BorgSystem.ModuleTray.cs)
- [`Content.Server/_WG/Cyborgs/BorgSystem.OldItems.cs`](BorgSystem.OldItems.cs)
- [`Content.Server/_WG/Cyborgs/BorgSystem.Upgrades.cs`](BorgSystem.Upgrades.cs)
- [`Content.Server/_WG/Cyborgs/StationAiSystem.WGDoors.cs`](StationAiSystem.WGDoors.cs)
- [`Content.Server/_WG/Cyborgs/StationSpawningSystem.BorgHat.cs`](StationSpawningSystem.BorgHat.cs)
- [`Content.Server/_WG/Cyborgs/WGAiAlarmsComponent.cs`](WGAiAlarmsComponent.cs)
- [`Content.Server/_WG/Cyborgs/WGAiAlarmSystem.cs`](WGAiAlarmSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiCoreClosedComponent.cs`](WGAiCoreClosedComponent.cs)
- [`Content.Server/_WG/Cyborgs/WGAiCoreExitSystem.cs`](WGAiCoreExitSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiCoreGhostRoleSystem.cs`](WGAiCoreGhostRoleSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiDoorOverrideComponent.cs`](WGAiDoorOverrideComponent.cs)
- [`Content.Server/_WG/Cyborgs/WGAiDoorSystem.cs`](WGAiDoorSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiEyeSystem.cs`](WGAiEyeSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiHologramSystem.cs`](WGAiHologramSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiOverwatchEyeComponent.cs`](WGAiOverwatchEyeComponent.cs)
- [`Content.Server/_WG/Cyborgs/WGAiOverwatchSystem.cs`](WGAiOverwatchSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiRemoteLinkComponent.cs`](WGAiRemoteLinkComponent.cs)
- [`Content.Server/_WG/Cyborgs/WGAiRemoteLinkSystem.cs`](WGAiRemoteLinkSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGAiSystemsMenuSystem.cs`](WGAiSystemsMenuSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgAdultDescriptionSystem.cs`](WGBorgAdultDescriptionSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgDescriptionSystem.cs`](WGBorgDescriptionSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgIdCardServerSystem.cs`](WGBorgIdCardServerSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgModeServerSystem.cs`](WGBorgModeServerSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgModuleBaselineComponent.cs`](WGBorgModuleBaselineComponent.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgOldModuleSystem.cs`](WGBorgOldModuleSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgPdaSystem.cs`](WGBorgPdaSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgPowerSystem.cs`](WGBorgPowerSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgRadioKeysServerSystem.cs`](WGBorgRadioKeysServerSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgRemoteInteractionServerSystem.cs`](WGBorgRemoteInteractionServerSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgRpedSystem.cs`](WGBorgRpedSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgSelfInstallSystem.cs`](WGBorgSelfInstallSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGBorgStackRefillSystem.cs`](WGBorgStackRefillSystem.cs)
- [`Content.Server/_WG/Cyborgs/WGOverwatchZoomLimitComponent.cs`](WGOverwatchZoomLimitComponent.cs)

### Shared

- [`Content.Shared/_WG/Cyborgs/BorgModuleTrayComponent.cs`](../../../Content.Shared/_WG/Cyborgs/BorgModuleTrayComponent.cs)
- [`Content.Shared/_WG/Cyborgs/DroppableBorgModuleSystem.Access.cs`](../../../Content.Shared/_WG/Cyborgs/DroppableBorgModuleSystem.Access.cs)
- [`Content.Shared/_WG/Cyborgs/DroppableBorgModuleSystem.Refresh.cs`](../../../Content.Shared/_WG/Cyborgs/DroppableBorgModuleSystem.Refresh.cs)
- [`Content.Shared/_WG/Cyborgs/HandPlaceholderSystem.Definition.cs`](../../../Content.Shared/_WG/Cyborgs/HandPlaceholderSystem.Definition.cs)
- [`Content.Shared/_WG/Cyborgs/HandPlaceholderSystem.Update.cs`](../../../Content.Shared/_WG/Cyborgs/HandPlaceholderSystem.Update.cs)
- [`Content.Shared/_WG/Cyborgs/HandPlaceholderSystem.WgAccess.cs`](../../../Content.Shared/_WG/Cyborgs/HandPlaceholderSystem.WgAccess.cs)
- [`Content.Shared/_WG/Cyborgs/HumanoidCharacterProfile.CyborgDescription.cs`](../../../Content.Shared/_WG/Cyborgs/HumanoidCharacterProfile.CyborgDescription.cs)
- [`Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGBody.cs`](../../../Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGBody.cs)
- [`Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGDoors.cs`](../../../Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGDoors.cs)
- [`Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGEye.cs`](../../../Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGEye.cs)
- [`Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGReach.cs`](../../../Content.Shared/_WG/Cyborgs/SharedStationAiSystem.WGReach.cs)
- [`Content.Shared/_WG/Cyborgs/WGAiEyeComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGAiEyeComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WGAiHologramActionEvent.cs`](../../../Content.Shared/_WG/Cyborgs/WGAiHologramActionEvent.cs)
- [`Content.Shared/_WG/Cyborgs/WGAiSystemsUi.cs`](../../../Content.Shared/_WG/Cyborgs/WGAiSystemsUi.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgCartridgeSlotSystem.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgCartridgeSlotSystem.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgHudEvents.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgHudEvents.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgIdCardComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgIdCardComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgIdCardSystem.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgIdCardSystem.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgMechGearSystem.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgMechGearSystem.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgPdaComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgPdaComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgRadioKeysComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgRadioKeysComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgRadioKeysSystem.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgRadioKeysSystem.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgRemoteInteractionComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgRemoteInteractionComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgRemoteInteractionSystem.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgRemoteInteractionSystem.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgRescueSystem.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgRescueSystem.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgSelfInstallDoAfterEvent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgSelfInstallDoAfterEvent.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgSs13ModeComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgSs13ModeComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgStackRefillComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgStackRefillComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WGBorgUpgradeComponent.cs`](../../../Content.Shared/_WG/Cyborgs/WGBorgUpgradeComponent.cs)
- [`Content.Shared/_WG/Cyborgs/WgHandPlaceholderSwappedEvent.cs`](../../../Content.Shared/_WG/Cyborgs/WgHandPlaceholderSwappedEvent.cs)
- [`Content.Shared/_WG/Cyborgs/WGLeaveAiCoreActionEvent.cs`](../../../Content.Shared/_WG/Cyborgs/WGLeaveAiCoreActionEvent.cs)

### Client

- [`Content.Client/_WG/Cyborgs/HumanoidProfileEditor.CyborgDescription.cs`](../../../Content.Client/_WG/Cyborgs/HumanoidProfileEditor.CyborgDescription.cs)
- [`Content.Client/_WG/Cyborgs/StationAiOverlay.Overwatch.cs`](../../../Content.Client/_WG/Cyborgs/StationAiOverlay.Overwatch.cs)
- [`Content.Client/_WG/Cyborgs/StationAiSystem.WGDoors.cs`](../../../Content.Client/_WG/Cyborgs/StationAiSystem.WGDoors.cs)
- [`Content.Client/_WG/Cyborgs/WGAiSpotlightSystem.cs`](../../../Content.Client/_WG/Cyborgs/WGAiSpotlightSystem.cs)
- [`Content.Client/_WG/Cyborgs/WGAiSystemsBoundUserInterface.cs`](../../../Content.Client/_WG/Cyborgs/WGAiSystemsBoundUserInterface.cs)
- [`Content.Client/_WG/Cyborgs/WGAiSystemsWindow.cs`](../../../Content.Client/_WG/Cyborgs/WGAiSystemsWindow.cs)
- [`Content.Client/_WG/Cyborgs/WGBorgHud.cs`](../../../Content.Client/_WG/Cyborgs/WGBorgHud.cs)
- [`Content.Client/_WG/Cyborgs/WGBorgHudClientSystem.cs`](../../../Content.Client/_WG/Cyborgs/WGBorgHudClientSystem.cs)
- [`Content.Client/_WG/Cyborgs/WGBorgRescueClientSystem.cs`](../../../Content.Client/_WG/Cyborgs/WGBorgRescueClientSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgCardRecordTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgCardRecordTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgDescriptionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgDescriptionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgHatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgHatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgLimbAimTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgLimbAimTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgModuleTrayTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgModuleTrayTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgPdaTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgPdaTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgPlaceholderDeletionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgPlaceholderDeletionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgPowerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgPowerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgRadioKeysTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgRadioKeysTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgRemoteInteractionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgRemoteInteractionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgRepairVoucherTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgRepairVoucherTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgSelfServiceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgSelfServiceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgSelfServiceTest.Rigging.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgSelfServiceTest.Rigging.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgShipAccessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgShipAccessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgShipPurchaseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgShipPurchaseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/BorgStackRefillTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/BorgStackRefillTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/FactionBorgCardTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/FactionBorgCardTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiBankTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiBankTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiChatRecipientsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiChatRecipientsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiConsoleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiConsoleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiConsoleTestSystem.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiConsoleTestSystem.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiCoreTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiCoreTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiDoorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiDoorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiEyeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiEyeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiShipCyborgTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiShipCyborgTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiSystemsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiSystemsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiTestHelpers.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGAiTestHelpers.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGBorgRescueTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGBorgRescueTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cyborgs/WGViperAssaultModuleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cyborgs/WGViperAssaultModuleTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Cyborgs/ai_actions.yml`](../../../Resources/Prototypes/_WG/Cyborgs/ai_actions.yml)
- [`Resources/Prototypes/_WG/Cyborgs/ai_holograms.yml`](../../../Resources/Prototypes/_WG/Cyborgs/ai_holograms.yml)
- [`Resources/Prototypes/_WG/Cyborgs/ai_ship.yml`](../../../Resources/Prototypes/_WG/Cyborgs/ai_ship.yml)
- [`Resources/Prototypes/_WG/Cyborgs/ai_systems.yml`](../../../Resources/Prototypes/_WG/Cyborgs/ai_systems.yml)
- [`Resources/Prototypes/_WG/Cyborgs/gripper_module.yml`](../../../Resources/Prototypes/_WG/Cyborgs/gripper_module.yml)
- [`Resources/Prototypes/_WG/Cyborgs/hats.yml`](../../../Resources/Prototypes/_WG/Cyborgs/hats.yml)
- [`Resources/Prototypes/_WG/Cyborgs/id.yml`](../../../Resources/Prototypes/_WG/Cyborgs/id.yml)
- [`Resources/Prototypes/_WG/Cyborgs/materials.yml`](../../../Resources/Prototypes/_WG/Cyborgs/materials.yml)
- [`Resources/Prototypes/_WG/Cyborgs/medical.yml`](../../../Resources/Prototypes/_WG/Cyborgs/medical.yml)
- [`Resources/Prototypes/_WG/Cyborgs/nci_ak220.yml`](../../../Resources/Prototypes/_WG/Cyborgs/nci_ak220.yml)
- [`Resources/Prototypes/_WG/Cyborgs/pda.yml`](../../../Resources/Prototypes/_WG/Cyborgs/pda.yml)
- [`Resources/Prototypes/_WG/Cyborgs/upgrades.yml`](../../../Resources/Prototypes/_WG/Cyborgs/upgrades.yml)
- [`Resources/Prototypes/_WG/Cyborgs/viper_borg_job.yml`](../../../Resources/Prototypes/_WG/Cyborgs/viper_borg_job.yml)
- [`Resources/Prototypes/_WG/Cyborgs/viper_borg_subtypes.yml`](../../../Resources/Prototypes/_WG/Cyborgs/viper_borg_subtypes.yml)
- [`Resources/Prototypes/_WG/Cyborgs/viper_borg_types.yml`](../../../Resources/Prototypes/_WG/Cyborgs/viper_borg_types.yml)
- [`Resources/Prototypes/_WG/Cyborgs/viper_group.yml`](../../../Resources/Prototypes/_WG/Cyborgs/viper_group.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Cyborgs/ai_bank.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/ai_bank.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/ai_core.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/ai_core.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/ai_doors.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/ai_doors.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/ai_hologram.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/ai_hologram.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/ai_systems.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/ai_systems.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/description.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/description.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/emotes.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/emotes.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/gripper.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/gripper.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/hats.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/hats.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/power.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/power.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/self_install.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/self_install.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/tray.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/tray.ftl)
- [`Resources/Locale/en-US/_WG/Cyborgs/viper_group.ftl`](../../../Resources/Locale/en-US/_WG/Cyborgs/viper_group.ftl)

### Textures

- [`Resources/Textures/_WG/Cyborgs/Hud/modular_pda.rsi/`](../../../Resources/Textures/_WG/Cyborgs/Hud/modular_pda.rsi/)
- [`Resources/Textures/_WG/Cyborgs/Hud/screen_cyborg.rsi/`](../../../Resources/Textures/_WG/Cyborgs/Hud/screen_cyborg.rsi/)
- [`Resources/Textures/_WG/Cyborgs/Hud/storage_theme.rsi/`](../../../Resources/Textures/_WG/Cyborgs/Hud/storage_theme.rsi/)

## Non-modular edits

- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml): opens the description shown while the character plays a cyborg
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs): the cyborg description follows the same setting
- [`Content.Client/Silicons/Borgs/BorgBoundUserInterface.cs`](../../../Content.Client/Silicons/Borgs/BorgBoundUserInterface.cs): upgrade removal
- [`Content.Client/Silicons/Borgs/BorgMenu.xaml`](../../../Content.Client/Silicons/Borgs/BorgMenu.xaml): installed upgrades
- [`Content.Client/Silicons/Borgs/BorgMenu.xaml.cs`](../../../Content.Client/Silicons/Borgs/BorgMenu.xaml.cs)
  - upgrade removal
  - installed upgrades
- [`Content.Client/Silicons/StationAi/StationAiMenu.xaml.cs`](../../../Content.Client/Silicons/StationAi/StationAiMenu.xaml.cs): another ship's door gives an AI emergency access alone
- [`Content.Client/UserInterface/Systems/Hotbar/Widgets/HotbarGui.xaml.cs`](../../../Content.Client/UserInterface/Systems/Hotbar/Widgets/HotbarGui.xaml.cs): the cyborg's SS13-style module HUD replaces the stock hand hotbar
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs): what examining the character shows while they play a cyborg; empty for none.
- [`Content.Server/_CorvaxNext/Silicons/Borgs/AiRemoteControlSystem.cs`](../../_CorvaxNext/Silicons/Borgs/AiRemoteControlSystem.cs)
  - a borg the AI already controlled stays reachable off the core's grid
  - named first, so what hears the player arrive in the cyborg can tell that an AI drives it
  - lets this AI reconnect once the borg leaves the grid
  - list linked borgs off the core's grid too
- [`Content.Server/_Rat/Overwatch/OverwatchSystem.cs`](../../_Rat/Overwatch/OverwatchSystem.cs)
  - an AI watches only whom the console offers, as it can help them through doors
  - a reused component must send its new target to the client
  - a feed is seen at the default zoom limit, not an AI's
  - an AI's view returns to its remote eye
  - the client sees the feed end, so an AI's static returns
  - whom a console lists, for an AI that watches them
- [`Content.Server/Chat/Systems/ChatSystem.Emote.cs`](../../Chat/Systems/ChatSystem.Emote.cs)
  - resolve shared typed emotes against entity restrictions
  - grants on shared trigger words bypass availability, not entity restrictions
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
- [`Content.Server/Ghost/Roles/GhostRoleSystem.cs`](../../Ghost/Roles/GhostRoleSystem.cs): the winner taking the role already removed it, and removing it again logs a warning
- [`Content.Server/Silicons/Borgs/BorgSystem.cs`](../../Silicons/Borgs/BorgSystem.cs)
  - the charge changes every tick with the headlight on
  - an empty cell raises this on every failed draw
  - a merge leftover switched on every module even without a charged cell
- [`Content.Server/Silicons/Borgs/BorgSystem.Modules.cs`](../../Silicons/Borgs/BorgSystem.Modules.cs)
  - SS13-style module tray and upgrades
  - the SS13 HUD module slots replace the stock action-bar swap buttons
  - a module moved back to a stock cyborg gets its action bar button
  - start on a tool, not on an empty gripper hand
  - refresh the module tray and UI
  - clear the tray selection
  - module equipment stays in the module's storage until selected in the tray
  - stock per-module hands for cyborgs spawned without the SS13 mode
  - a module from an older ship save can hold items it no longer lists
  - capture base equipment before upgrades
  - apply upgrades and fill the tray
  - restore original equipment and refresh the tray
- [`Content.Server/Silicons/Borgs/BorgSystem.Ui.cs`](../../Silicons/Borgs/BorgSystem.Ui.cs)
  - tray, slots and upgrades
  - publish the module HUD state
- [`Content.Server/Silicons/StationAi/StationAiSystem.cs`](../../Silicons/StationAi/StationAiSystem.cs): a core whose hologram or eye was deleted no longer breaks every IC message
- [`Content.Server/Station/Systems/StationSpawningSystem.cs`](../../Station/Systems/StationSpawningSystem.cs): the hat picked in the cyborg's loadout
- [`Content.Server/Station/Systems/StationSystem.cs`](../../Station/Systems/StationSystem.cs): a client is told which grids share a station
- [`Content.Shared/_Common/Consent/ConsentComponent.cs`](../../../Content.Shared/_Common/Consent/ConsentComponent.cs): never saved with a ship; it is set again when a player takes the body, and the save failed on it
- [`Content.Shared/_CorvaxNext/Silicons/Borgs/SharedAiRemoteControlSystem.cs`](../../../Content.Shared/_CorvaxNext/Silicons/Borgs/SharedAiRemoteControlSystem.cs)
  - a destroyed core leaves the AI in the borg instead of throwing on the deleted brain
  - a hologram deleted along with the drone is gone already, and the AI still has to come back
  - free the eye before the mind returns, so a failed transfer can't strand the core on a dead hologram
  - the mode switch now runs before the mind transfer
  - a drone being deleted has no place left to drop the eye, and off the core's grid the eye sees nothing
- [`Content.Shared/_Goobstation/CCVars/CCVars.Goob.cs`](../../../Content.Shared/_Goobstation/CCVars/CCVars.Goob.cs): off, as it always played, since only a change to it is ever read
- [`Content.Shared/_NF/Interaction/Systems/HandPlaceholderSystem.cs`](../../../Content.Shared/_NF/Interaction/Systems/HandPlaceholderSystem.cs)
  - for the state check below
  - the tray refreshes after the swap, not mid-transaction
  - the tray refreshes once the placeholder swap is complete
  - the server's state says what the hand holds, so a client applying one swaps nothing
  - a cyborg's empty gripper activates a remote machine instead of trying to grab it
  - as for any hand, what is stuck fast stays put, such as a harpoon in a hull before it is pried out
  - two hands can take the same item, and taking it from the other hand crossed their placeholders
- [`Content.Shared/_NF/Silicons/Borgs/DroppableBorgModuleComponent.cs`](../../../Content.Shared/_NF/Silicons/Borgs/DroppableBorgModuleComponent.cs)
  - for a module that also has built-in tools
  - for a hand that takes more than its first item suggests
- [`Content.Shared/_NF/Silicons/Borgs/DroppableBorgModuleSystem.cs`](../../../Content.Shared/_NF/Silicons/Borgs/DroppableBorgModuleSystem.cs)
  - also run for a module saved before it had these items
  - was the body of OnMapInit
  - stock per-module hands unless the cyborg spawned in the SS13 mode
  - a module from an older ship save can lack items or hands, and the loop below threw on it
- [`Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.cs`](../../../Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.cs): a surgeon who moved or was interrupted isn't trying an invalid surgery
- [`Content.Shared/Hands/EntitySystems/SharedHandsSystem.cs`](../../../Content.Shared/Hands/EntitySystems/SharedHandsSystem.cs): let systems sync to the new active hand
- [`Content.Shared/Hands/HandEvents.cs`](../../../Content.Shared/Hands/HandEvents.cs): systems that track the active hand, such as the module tray HUD, listen for this
- [`Content.Shared/Mech/EntitySystems/SharedMechSystem.cs`](../../../Content.Shared/Mech/EntitySystems/SharedMechSystem.cs)
  - count empty module slots first, so a third slot's tool is not dropped needlessly
  - a cyborg's empty gripper hand counts as freed, but can't be dropped and logged an error
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs)
- [`Content.Shared/Silicons/Borgs/BorgUI.cs`](../../../Content.Shared/Silicons/Borgs/BorgUI.cs)
  - SS13-style item tray, module slots and installed upgrades
  - tray and upgrade UI
- [`Content.Shared/Silicons/StationAi/SharedStationAiSystem.cs`](../../../Content.Shared/Silicons/StationAi/SharedStationAiSystem.cs)
  - a hologram deleted with its grid or drone sends the new eye to the core instead of throwing
  - the core hears when its eye is deleted
  - a cut AI wire also takes away the window an AI has open
- [`Content.Shared/Silicons/StationAi/SharedStationAiSystem.Held.cs`](../../../Content.Shared/Silicons/StationAi/SharedStationAiSystem.Held.cs)
  - door menu commands are the AI's
  - another ship's door gives an AI emergency access alone, and slowly; every change is logged
  - every change is logged
  - an AI works only what its own ship or station carries
  - another ship's door only opens its menu beside the crewmate the AI is watching
- [`Content.Shared/Silicons/StationAi/StationAiWhitelistComponent.cs`](../../../Content.Shared/Silicons/StationAi/StationAiWhitelistComponent.cs): a console that works on other ships or moves money
- [`Content.Shared/Station/Components/StationMemberComponent.cs`](../../../Content.Shared/Station/Components/StationMemberComponent.cs): a client is told which grids share a station
- [`Content.Shared/Storage/EntitySystems/DumpableSystem.cs`](../../../Content.Shared/Storage/EntitySystems/DumpableSystem.cs): only a carried container needs a hand, so borgs can dump structures and crates
- [`Resources/Maps/_Mono/POI/camelot.yml`](../../../Resources/Maps/_Mono/POI/camelot.yml): Mapped Viper Group cyborg spawns beside the other Viper spawns.
- [`Resources/Maps/_Mono/Test/dev_map.yml`](../../../Resources/Maps/_Mono/Test/dev_map.yml): Added a VG cyborg spawn point to the MonoDev test map.
- [`Resources/Prototypes/_DV/Voice/speech_emotes.yml`](../../../Resources/Prototypes/_DV/Voice/speech_emotes.yml)
  - share honk triggers while restricting the emote by entity
  - give borgs a separate Harpy-voiced honk emote
  - share beep triggers while restricting the emote by entity
  - give borgs a separate Harpy-voiced beep emote
- [`Resources/Prototypes/_Mono/borg_types.yml`](../../../Resources/Prototypes/_Mono/borg_types.yml)
  - the jetpack module carries its items
  - was 2, too few to fit a printed kit
  - the treatment module carries the defibrillator
- [`Resources/Prototypes/_Mono/Entities/Mobs/Cyborgs/base_borg_chassis.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Cyborgs/base_borg_chassis.yml)
  - built and ghost-role borgs pass TSF company readers, not only job-spawned ones
  - Harpy noise emotes for TSF cyborgs
  - built and ghost-role borgs pass PDV company readers, not only job-spawned ones
  - Harpy noise emotes for PDV cyborgs
  - Harpy noise emotes for xenoborgs
- [`Resources/Prototypes/_Mono/Entities/Mobs/Player/silicon.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Player/silicon.yml)
  - the AI picks its hologram
  - the ship's consoles and alarms in one menu
  - moves the AI's view to the latest alarm
  - an AI can leave the round
  - the hologram menu
  - the ship systems menu
  - the jetpack module carries its items
  - passes TSF company readers (requisition station, overwatch console)
  - passes PDV company readers (requisition station, overwatch console)
- [`Resources/Prototypes/_Mono/Entities/Objects/Specific/Robotics/borg_modules.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Specific/Robotics/borg_modules.yml): the same scanners as the standard RCD module
- [`Resources/Prototypes/_Mono/Entities/Objects/Tools/repair.yml`](../../../Resources/Prototypes/_Mono/Entities/Objects/Tools/repair.yml): was 50, a 20 minute wait before a cyborg's first real repair
- [`Resources/Prototypes/_Mono/Loadouts/role_loadouts.yml`](../../../Resources/Prototypes/_Mono/Loadouts/role_loadouts.yml): a hat on the chassis
- [`Resources/Prototypes/_Mono/PointsOfInterest/ussp.yml`](../../../Resources/Prototypes/_Mono/PointsOfInterest/ussp.yml): raises Camelot's Viper borg cap to three
- [`Resources/Prototypes/_Mono/Roles/Jobs/departments.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/departments.yml): registers the Viper Group borg job
- [`Resources/Prototypes/_Mono/Roles/Jobs/PDV/borg.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/PDV/borg.yml): stamped on the issued card so the PDV shipyard sells to it
- [`Resources/Prototypes/_Mono/Roles/Jobs/TSFMC/borg.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/TSFMC/borg.yml): stamped on the issued card so the TSFMC shipyard sells to it
- [`Resources/Prototypes/_Mono/Shipyard/TSF/luda.yml`](../../../Resources/Prototypes/_Mono/Shipyard/TSF/luda.yml): 6900 more for the AI cyborg aboard
- [`Resources/Prototypes/_NF/Entities/Objects/Specific/Robotics/borg_modules.yml`](../../../Resources/Prototypes/_NF/Entities/Objects/Specific/Robotics/borg_modules.yml)
  - the GPS module's items, so flying takes one module
  - opens on the jetpack
- [`Resources/Prototypes/_NF/Entities/Structures/atm.yml`](../../../Resources/Prototypes/_NF/Entities/Structures/atm.yml)
  - the TSFMC AI carries the company and access this asks for
  - the PDV AI carries the company and access this asks for
- [`Resources/Prototypes/_NF/Maps/debug.yml`](../../../Resources/Prototypes/_NF/Maps/debug.yml): make VG cyborg selectable on MonoDev
- [`Resources/Prototypes/borg_types.yml`](../../../Resources/Prototypes/borg_types.yml): the treatment module carries the defibrillator
- [`Resources/Prototypes/Entities/Mobs/Cyborgs/base_borg_chassis.yml`](../../../Resources/Prototypes/Entities/Mobs/Cyborgs/base_borg_chassis.yml)
  - cyborgs aim at limbs to attack and to treat; hits on them are still taken whole
  - the built-in PDA's window and ringtone picker
  - encryption key slots behind the chassis lock and panel, adding to the built-in channels
  - the built-in PDA's installed apps
  - recharge from APCs and loose cells, and a bank account for ATMs and pay
  - buckle into seats, carry patients, and climb onto tables
  - a built-in PDA with a vagrant's apps, opened from an action
  - the headlight Monolith commented out, back as a toggle
  - Harpy noise emotes for cyborgs
  - installed keys drop when the chassis is destroyed
  - so does a PDA cartridge
  - the action that opens the built-in PDA
  - Harpy noise emotes for syndicate, faction, and xenoborgs
- [`Resources/Prototypes/Entities/Mobs/Cyborgs/borg_chassis.yml`](../../../Resources/Prototypes/Entities/Mobs/Cyborgs/borg_chassis.yml): was 5, one more for the gripper module
- [`Resources/Prototypes/Entities/Mobs/Player/silicon.yml`](../../../Resources/Prototypes/Entities/Mobs/Player/silicon.yml)
  - the AI picks its hologram
  - the ship's consoles and alarms in one menu
  - moves the AI's view to the latest alarm
  - the hologram menu
  - the ship systems menu
  - the account of the player's selected character, as for cyborgs
  - was PowerCellMedium, half an hour of work per charge
  - the jetpack module carries its items
- [`Resources/Prototypes/Entities/Objects/Specific/Janitorial/trashbag.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/Janitorial/trashbag.yml): the bluespace trash bag doubles the trash bag's storage grid like SS13's
- [`Resources/Prototypes/Entities/Objects/Specific/Robotics/borg_modules.yml`](../../../Resources/Prototypes/Entities/Objects/Specific/Robotics/borg_modules.yml)
  - the GPS module's items, so flying takes one module
  - opens on the extinguisher
  - its gripper hands are in WGBorgModuleGripper
  - the RCD module, which every engineering cyborg has, carries one
  - in the construction module
  - stocked stacks that refill from the cell, plus reinforced glass
  - the RPED holds machine parts, and one hand takes any floor tile
  - the scanners a ship job needs, without a printed advanced tool module
  - stacks that refill from the cell, and the defibrillator without a module of its own
  - the refilling WGSutureBorg above replaces it
  - droppable below, as it runs out
  - the two that don't refill from the cell can be put down and swapped for a full one
  - to tell the beakers apart
  - four beakers, two were not enough to mix anything
  - to read the patient without swapping modules
- [`Resources/Prototypes/Loadouts/role_loadouts.yml`](../../../Resources/Prototypes/Loadouts/role_loadouts.yml): a hat on the chassis
- [`Resources/Prototypes/Recipes/Lathes/Packs/robotics.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/robotics.yml)
- [`Resources/Prototypes/Voice/speech_emote_sounds.yml`](../../../Resources/Prototypes/Voice/speech_emote_sounds.yml)
  - Harpy noise emotes for cyborgs
  - Harpy noise emotes for syndicate, faction, and xenoborgs

<!-- WOLFGATE-GENERATED END -->

# Blueprints

The Blueprint Artifact System (BAS), by Gandalf2k15. Tier-1 technology is free, research points buy most of the rest, and a
crew hunts the special pieces on worlds and in derelicts and brings them home to unlock them. Everything runs from the R&D
console (`ComputerResearchAndDevelopment`), so every ship that has one takes part.

## How it plays

1. **Pick.** The console opens the Codex window. Its Codex tab is the server's technology tree, its Relics tab lists lost
   items outside the tree, and one search box looks through both. A request holds up to four patterns of one tier. A
   technology can be picked once its prerequisites are known, or together with those of its own tier. The crew also chooses
   between a world and space. With no free place of that kind the request is refused before anything is paid.
2. **Pay.** The fee is per request. Research points pay first and the requester's bank pays what is missing. The bank ledger
   shows it as "Pattern hunt". From 15,000 up, Locate asks twice.
3. **Find.** The console claims a site, shows its coordinates and marks it on the hunters' ship with a waypoint. One shard
   for each pattern is hidden there. The crew has 30 minutes to arrive, 45 to search, and 30 to decode what it took.
4. **Decode.** A shard used on any powered R&D console becomes a Blueprint Construct.
5. **Unlock.** A Construct used on an R&D console adds the pattern to that console's server until the round ends. Anyone can
   take a shard or a Construct. A Construct works on any server with the technology's discipline, prerequisites or not.
   Any other server refuses it and leaves it whole.

| | Recovered (1) | Lost (2) | Forgotten (3) |
|---|---|---|---|
| Worlds | Verda (Asclepiu), Merak | Fervidus, Thrascias | Aerumna, Carcinoma |
| Derelicts, from the sector's centre | 10 to 28 km | 36 to 60 km | 68 to 76 km, the Deep |
| Fee | 5,000 | 15,000 | 40,000 |
| Decoding | 10 s | 25 s | 45 s |
| Guards added at an expedition site | none | half an expedition's | three quarters |
| Shard and Construct sell for | 187 and 500 | 562 and 1,500 | 1,500 and 4,000 |
| Patterns | 9 relics | 19 technologies, 16 relics | 16 and 6 |

Players only read the names. The numbers are for code and prototypes.

## Buying

- Points buy the 78 technologies above tier 1 that have no pattern, from the Codex window (`WGBlueprintSystem.TryBuy`). What
  counts for a console that pays a hunt with points counts here too (`PointsUsable`).
- `WGBlueprintSystem.PriceState` is the one place a price is worked out. A server's prices are kept until a purchase, a
  setting, the mode or the count of crews once a minute changes them. The console sends back the price it showed: if it has
  gone up since, nothing is bought. From 15,000 up, Buy asks twice, as Locate does.
- Price = list price x round x crew, to the nearest 100 and never under 25%.
  - **Round:** the full price for an hour, then falling evenly to 40% at 2:30. Each other ship or station that has bought the
    technology takes off 20%, down to 40%. Only the larger of these two cuts counts.
  - **Crew**, at a faction's server only: half the price with 4 members online or fewer, rising evenly to all of it at 12.
    Members are counted once a minute by the company of the character they play (`WGCompanyFamily`), and the highest count of
    the last 30 minutes is used. `DisciplineFactions` says which faction a discipline belongs to, so the server USSP and Viper
    share counts both.
- The same share cuts a faction's hunt fees, its guards on worlds and the squatters in its derelicts.
- `DataFarmingTechnology` is neither sold nor hunted while hunts are on (`SharedResearchSystem.WGIsShelved`).

## Points

| Source | While hunts are on | While they are off |
|---|---|---|
| Data farm of a faction station (`DatafarmResearchFaction`) | 35 a second | the same, 600 on the Hyperwar maps |
| Any other data farm, or one aboard a ship | nothing | as before |
| Anomaly in a vessel | up to 50,000, twice that in an experimental vessel | no limit |
| Artifact | twice its nodes' research value | the research value |
| Disks, xeno hearts, xenobiology bounties | as before | as before |

An artifact sells for the same in both modes, as its nodes keep their value and only the payment is doubled
(`WGArtifactPoints`). An anomaly's own count of points goes on past the limit, so its core sells for as much as before.

## The round's tally

`WGBlueprintTallySystem` writes a few lines to the server log and to the admin log (`LogType.WGBlueprints`) when a round ends:
points by source, technology bought and unlocked by Constructs, how many hunts went where and how they ended, and how fast
ships bought their first technology. Points printed onto disks count again as Disk when somebody feeds them to a server.

## Settings

All in `WGBlueprintCVars`, and all take effect at once, also on a wait after a hunt that has begun. A running hunt keeps the
fee, the time to arrive and the time of its announcement that it started with. The time to search is read when its crew
arrives and stays as it was then:

| CVar | Default | What it does |
|---|---|---|
| `wg.blueprints.enabled` | true | Off: running hunts end and are paid back, the console opens the old window, points buy technology, data farms earn |
| `wg.blueprints.space_only` | false | Hunt in a round without worlds too, on derelicts alone. Off, such a round runs on points research |
| `wg.blueprints.fee_recovered`, `fee_lost`, `fee_forgotten` | 5000, 15000, 40000 | The fees. Sale prices follow them |
| `wg.blueprints.points_share` | 1 | The share of a Lost or Forgotten fee points may pay |
| `wg.blueprints.wait_minutes` | 5 | Wait after a hunt |
| `wg.blueprints.arrive_minutes`, `search_minutes` | 30, 45 | Time to arrive, and to search once there |
| `wg.blueprints.return_minutes` | 30 | Time a hunt runs on once no shard is left at its site |
| `wg.blueprints.space_sites` | 8 | Most derelicts at once |
| `wg.blueprints.guards` | true | Guards at Lost and Forgotten sites |
| `wg.blueprints.public_signal`, `signal_minutes` | true, 10 | The sector announcement of a Forgotten hunt |
| `wg.blueprints.artifact_shards` | 3 | Shards from opened artifacts for a ship or station in a round |
| `wg.blueprints.anomaly_limit` | 50000 | Most points one anomaly gives a normal vessel |
| `wg.blueprints.price_drop_start_minutes`, `price_drop_end_minutes`, `price_round_lowest` | 60, 150, 0.4 | When prices start and stop falling, and the share left then |
| `wg.blueprints.price_buyer_cut`, `price_buyers_lowest` | 0.2, 0.4 | What each other buyer takes off, and the share left at most |
| `wg.blueprints.price_lowest` | 0.25 | The lowest share of a list price, all cuts together |
| `wg.blueprints.crew_small`, `crew_full`, `crew_lowest`, `crew_minutes` | 4, 12, 0.5, 30 | A faction's crew limits, the share the smallest one pays, and how long a count matters |

Whether hunts are in force is `SharedResearchSystem.WGHunting`. The server works it out from these settings and the round's
worlds (`WGBlueprintSystem.UpdateMode`), and tells clients when it changes and when they join (`WGHuntingModeEvent`).

With hunts off, points buy everything at its list price in the old window, and technology that servers already know stays
known. The guidebook pages still describe hunts then, and shards and Constructs that are lying about do nothing. A shard being read at that moment stays a shard.

## Hunts

- A hunt and the wait after it are kept on the research server (`WGBlueprintServerComponent`), so every console on it shows
  the same. A grid runs one hunt at a time, and the wait is kept on the grid too, so a second or rebuilt server gains
  nothing. Taking the server apart ends its hunt.
- Whoever paid, the people on the access list or crew of the ship it was paid for aboard (`WGDockLockSystem.IsOwnCrew`,
  not its whole faction) and anyone trusted at the console may abandon it: it has access set, they pass it, and they hold the
  faction's access if the server belongs to one (`IsTrusted`).
- A console with access set shows where a hunt goes, whose it is and the search map only to those trusted at it. One without
  shows it aboard the hunters' ship alone. A window's state reaches every client nearby, so the place is never in it: it goes
  to each viewer who may know in a message of their own (`WGBlueprintViewMessage`). Everybody else can still use the window.
  Any other on the same server shows that one runs, for which patterns and until when. Whoever pays at one of those is told
  the place in chat, and a ship they own gets the waypoint.
- `SpendRefusal` decides who may spend a server's points, for buying, hunting and the research disk terminal alike. With
  hunts off the terminal prints for anybody, as before. On a faction's server the user has to hold the faction's access
  (`FactionAccess`) whatever the console asks for, or anybody could build a console on the station and set its access.
- A console spends the points of a server aboard the same bought ship. Anywhere else it needs access set, because a shared
  server's points belong to more than one crew.
- Once the last shard has left the site, the hunt ends after 30 minutes, decoded or not, so nobody blocks a server by
  keeping one back. Shards already taken stay good on any server.
- When a hunt ends, shards at the site go, and carried ones or ones taken off the site stay. The fee isn't paid back.
- If the game takes the world or derelict away with shards still there, their part of the fee goes back: points to the
  server, thalers to the character that paid. A shard that had left the site never counts, whether it was decoded, sold or
  destroyed, and a derelict somebody destroys pays nothing. A refund waits while its player is away or the bank is busy or
  refuses it. It follows the character through a rename (`WGCharacterRenamedEvent`) and is dropped if the character is
  deleted.
- Ten minutes into a Forgotten hunt the sector is told the site and world, or the position to the nearest kilometre. Until
  then only the hunters know: no signal is revealed, and the waypoint is on their ship alone. Their hunt bar says when the
  sector will be told or was, as the announcement itself may not reach a world.
- Purchases, requests, ends, shards picked up, decoding and unlocks are logged under `LogType.WGBlueprints`.

## Sites

- On worlds a hunt takes any site expeditions use, a camp or a wreck (`WGPlanetPoiSite.Hideout`) that nothing else holds.
  Every world has at least three camps, so each tier has sites in any round with worlds. Cities, depots, operations and
  pocket worlds are left alone. `BlueprintClaim` keeps expeditions and contracts off the site.
- Once a crew has been at a site it counts as cleared for 45 minutes, for expeditions and hunts alike.
- Shards go in the site's own crates and lockers, then on decks and covered floor. The crates are marked when the world has
  formed (`WGBlueprintHidingPlaceComponent`), so none that a player brings is used. Locked and welded ones are left out, and so
  is everything that holds things but isn't a crate or locker: machines, morgues, graves, folded bags and wall cabinets.
- Where each shard was hidden is in the log, with its container and tile. `entities with WGBlueprintShard visualize` in the
  console lists every shard in the round with a button to go to it.
- A hunt holds the ground chunks under its site (`BiomeSystem.WgHoldArea`), so no rock is laid over a shard. Contracts and
  expeditions leave those chunks held when they let go of their own, and hunts do the same for them.
- Derelicts are encounters (`derelicts.yml`) that only hunts start. The hull is built when somebody comes near and holds
  squatters. After the hunt it goes once it has been left alone for five minutes: nobody aboard it or a piece of it, dead or
  alive, nothing docked and no player within 1.5 km. One kept there like this takes no running hunt's place.
- Aboard also means in the cabin of a vehicle parked there, asleep in cryo storage with the pod there, or turned into a
  creature that is there. A player whose view is there counts as near, such as an AI through its eye. Ghosts don't count
  (`WGBlueprintSystem.InUse`).
- A derelict's hull lists for more than its hunt costs, so nobody can turn it into money. Drydocks and chop shops refuse it
  and its pieces (`WGBluespaceEventGridComponent`), and it appraises at 1% of its parts (`WGSalvagedShipComponent`).

## Decoding arrays

The search map in the hunt bar cuts the site into 16 squares. Each powered array linked to the server rules out three
squares that no shard was hidden in, up to twelve, and cuts a quarter off the decoding time that is left, down to 40%.
Research data farms count as arrays. The decoding array itself (`WGDecodingArray`) draws 5 kW, and every server knows its
board while hunts are on.

## Technologies and relics

- Every tier-1 technology of a server's disciplines is free (`ResearchSystem.WGGrantBasicTechnologies`), also on servers of
  saved ships, and can't be stolen.
- `techweb.yml` gives 35 technologies of tier 3 a pattern: Lost below a cost of 40,000 and Forgotten from there up. No
  technology is an easier hunt than its prerequisites; the generator raises it. Points buy tier 2 and the tier-3 ones listed
  as `BOUGHT` in the generator, and nothing for sale stands behind something hunted. What a vendor sells without limit can't
  be hunt-only. Rerun `python Tools/_WG/Blueprints/gen_techweb_patterns.py` after a change to the techweb.
- The 31 relics are items nothing else hands out. The rules are at the top of `patterns.yml` and in the design doc.
- What a relic pattern prints is marked with everything in it (`WGRelicPrintComponent`), says so on examine, and is refused
  by safety deposit boxes and by the items a character keeps between rounds. A round that comes out of a printed ammo box is
  marked when it is made; one that somebody loaded into the box stays as it was.
- An artifact opened to its last node gives up a shard of a Lost technology its grid's server lacks
  (`WGBlueprintArtifactSystem`): one whose prerequisites are known if there is any, and never the same twice.

## Limits

- Rollback: nothing new is saved. A fee and its refund go through the bank ledger.
- The supercapitals are not bought ships, so a farm mapped on one earns 35 a second for its faction's server while hunts are on.
- A shard spawned by an admin holds no pattern. Set `Pattern` on its `WGBlueprintShard` component, or take one from a hunt.
- Later steps are listed at the top of `Docs/_WG/Blueprints/DESIGN.md`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Blueprints/AnomalySystem.Blueprints.cs`](AnomalySystem.Blueprints.cs)
- [`Content.Server/_WG/Blueprints/CryoSleepSystem.Blueprints.cs`](CryoSleepSystem.Blueprints.cs)
- [`Content.Server/_WG/Blueprints/PersistentProfileSystem.Blueprints.cs`](PersistentProfileSystem.Blueprints.cs)
- [`Content.Server/_WG/Blueprints/ResearchSystem.Blueprints.cs`](ResearchSystem.Blueprints.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintArtifactSystem.cs`](WGBlueprintArtifactSystem.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintServerComponent.cs`](WGBlueprintServerComponent.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.cs`](WGBlueprintSystem.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Hunts.cs`](WGBlueprintSystem.Hunts.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Mode.cs`](WGBlueprintSystem.Mode.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Money.cs`](WGBlueprintSystem.Money.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Prices.cs`](WGBlueprintSystem.Prices.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Search.cs`](WGBlueprintSystem.Search.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Sites.cs`](WGBlueprintSystem.Sites.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Space.cs`](WGBlueprintSystem.Space.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintTallySystem.cs`](WGBlueprintTallySystem.cs)
- [`Content.Server/_WG/Blueprints/WGRelicPrintMarkSystem.cs`](WGRelicPrintMarkSystem.cs)

### Shared

- [`Content.Shared/_WG/Blueprints/SharedResearchSystem.Blueprints.cs`](../../../Content.Shared/_WG/Blueprints/SharedResearchSystem.Blueprints.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintComponents.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintComponents.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintConsoleSystem.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintConsoleSystem.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintCVars.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintCVars.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintLocatorUi.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintLocatorUi.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintPatternPrototype.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintPatternPrototype.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintRules.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintRules.cs)
- [`Content.Shared/_WG/Blueprints/WGHuntingModeEvents.cs`](../../../Content.Shared/_WG/Blueprints/WGHuntingModeEvents.cs)
- [`Content.Shared/_WG/Blueprints/WGRelicPrintSystem.cs`](../../../Content.Shared/_WG/Blueprints/WGRelicPrintSystem.cs)

### Client

- [`Content.Client/_WG/Blueprints/FancyResearchConsoleItem.Blueprints.cs`](../../../Content.Client/_WG/Blueprints/FancyResearchConsoleItem.Blueprints.cs)
- [`Content.Client/_WG/Blueprints/WGBlueprintColumns.cs`](../../../Content.Client/_WG/Blueprints/WGBlueprintColumns.cs)
- [`Content.Client/_WG/Blueprints/WGBlueprintLocatorBoundUserInterface.cs`](../../../Content.Client/_WG/Blueprints/WGBlueprintLocatorBoundUserInterface.cs)
- [`Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml`](../../../Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml)
- [`Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml.cs`](../../../Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml.cs)
- [`Content.Client/_WG/Blueprints/WGBlueprintSearchMap.cs`](../../../Content.Client/_WG/Blueprints/WGBlueprintSearchMap.cs)
- [`Content.Client/_WG/Blueprints/WGHuntingModeSystem.cs`](../../../Content.Client/_WG/Blueprints/WGHuntingModeSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintAccessTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintAccessTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintHuntTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintHuntTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintNumbersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintNumbersTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintPriceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintPriceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintScene.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintScene.cs)
- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintWindowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintWindowTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Blueprints/arrays.yml`](../../../Resources/Prototypes/_WG/Blueprints/arrays.yml)
- [`Resources/Prototypes/_WG/Blueprints/derelicts.yml`](../../../Resources/Prototypes/_WG/Blueprints/derelicts.yml)
- [`Resources/Prototypes/_WG/Blueprints/entities.yml`](../../../Resources/Prototypes/_WG/Blueprints/entities.yml)
- [`Resources/Prototypes/_WG/Blueprints/guidebook.yml`](../../../Resources/Prototypes/_WG/Blueprints/guidebook.yml)
- [`Resources/Prototypes/_WG/Blueprints/patterns.yml`](../../../Resources/Prototypes/_WG/Blueprints/patterns.yml)
- [`Resources/Prototypes/_WG/Blueprints/techweb.yml`](../../../Resources/Prototypes/_WG/Blueprints/techweb.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Blueprints/blueprints.ftl`](../../../Resources/Locale/en-US/_WG/Blueprints/blueprints.ftl)

### Guidebook

- [`Resources/ServerInfo/_WG/Blueprints/PatternHunting.md`](../../../Resources/ServerInfo/_WG/Blueprints/PatternHunting.md)
- [`Resources/ServerInfo/_WG/Blueprints/Science.md`](../../../Resources/ServerInfo/_WG/Blueprints/Science.md)
- [`Resources/ServerInfo/_WG/Blueprints/Technologies.md`](../../../Resources/ServerInfo/_WG/Blueprints/Technologies.md)

### Tools

- [`Tools/_WG/Blueprints/gen_techweb_patterns.py`](../../../Tools/_WG/Blueprints/gen_techweb_patterns.py)

### Docs

- [`Docs/_WG/Blueprints/DESIGN.md`](../../../Docs/_WG/Blueprints/DESIGN.md)

## Non-modular edits

- [`Content.Client/Xenoarchaeology/Ui/AnalysisConsoleMenu.xaml.cs`](../../../Content.Client/Xenoarchaeology/Ui/AnalysisConsoleMenu.xaml.cs): what the server pays
- [`Content.IntegrationTests/Tests/ResearchTest.cs`](../../../Content.IntegrationTests/Tests/ResearchTest.cs): a recovered blueprint pattern unlocks its recipes too, and every server knows the decoding array
- [`Content.Server/_Mono/Persistence/PersistentProfileSystem.Items.cs`](../../_Mono/Persistence/PersistentProfileSystem.Items.cs): what a relic pattern prints lasts one round
- [`Content.Server/_Mono/Research/PointDiskPrinter/Systems/PointDiskConsoleSystem.cs`](../../_Mono/Research/PointDiskPrinter/Systems/PointDiskConsoleSystem.cs): disks carry a server's points off
- [`Content.Server/Anomaly/AnomalySystem.Vessel.cs`](../../Anomaly/AnomalySystem.Vessel.cs)
  - says why the points have stopped
  - up to a limit while hunts are on
- [`Content.Server/Preferences/Managers/ServerPreferencesManager.cs`](../../Preferences/Managers/ServerPreferencesManager.cs): what a deleted character was owed goes with it, once the deletion is saved
- [`Content.Server/Research/Components/ResearchPointSourceComponent.cs`](../../Research/Components/ResearchPointSourceComponent.cs): a faction station's own farm earns while pattern hunts are on, no other does
- [`Content.Server/Research/Disk/ResearchDiskSystem.cs`](../../Research/Disk/ResearchDiskSystem.cs): for the round's tally
- [`Content.Server/Research/Systems/ResearchStealerSystem.cs`](../../Research/Systems/ResearchStealerSystem.cs): what every server starts with can't be had again, so it can't be stolen
- [`Content.Server/Research/Systems/ResearchSystem.Client.cs`](../../Research/Systems/ResearchSystem.Client.cs): a forged message linked to any server in the sector
- [`Content.Server/Research/Systems/ResearchSystem.Console.cs`](../../Research/Systems/ResearchSystem.Console.cs)
  - the Codex window has its own message, which checks whose points it spends
  - the points window can't open while hunts are on
- [`Content.Server/Research/Systems/ResearchSystem.PointSource.cs`](../../Research/Systems/ResearchSystem.PointSource.cs): only a faction station's farm earns while hunts are on
- [`Content.Server/Research/Systems/ResearchSystem.Server.cs`](../../Research/Systems/ResearchSystem.Server.cs): tier-1 technology is free on every server while hunts are on
- [`Content.Server/Research/Systems/ResearchSystem.Technology.cs`](../../Research/Systems/ResearchSystem.Technology.cs)
  - the list price only while hunts are off
  - was -prototype.Cost
  - makes it cheaper for others
  - the price depends on the server
  - was technology.Cost
- [`Content.Server/Weapons/Ranged/Systems/GunSystem.Ballistic.cs`](../../Weapons/Ranged/Systems/GunSystem.Ballistic.cs): a round out of a relic's box lasts one round too
- [`Content.Server/Xenoarchaeology/Equipment/ArtifactAnalyzerSystem.cs`](../../Xenoarchaeology/Equipment/ArtifactAnalyzerSystem.cs)
  - artifacts pay more while hunts are on
  - for the round's tally
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): pattern hunts, from the request to the unlock
- [`Content.Shared/Research/Systems/SharedResearchSystem.cs`](../../../Content.Shared/Research/Systems/SharedResearchSystem.cs)
  - special technology is recovered by hunting, not points
  - the line below names the kind of hunt, which is not this number
  - how it is recovered while hunts are on, else its cost
- [`Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs`](../../../Content.Shared/Storage/EntitySystems/SharedStorageSystem.cs): a deposit box says why it refuses a relic
- [`Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Ballistic.cs`](../../../Content.Shared/Weapons/Ranged/Systems/SharedGunSystem.Ballistic.cs): a round out of a relic's box lasts one round too
- [`Resources/Maps/_Mono/POI/camelot.yml`](../../../Resources/Maps/_Mono/POI/camelot.yml): The R&D consoles have USSP and Viper access, so they may spend the station's research points.
- [`Resources/Maps/_Mono/POI/hokkaido.yml`](../../../Resources/Maps/_Mono/POI/hokkaido.yml): The R&D console has Mieyo access, so it may spend the station's research points.
- [`Resources/Maps/_Mono/POI/pdvhelios.yml`](../../../Resources/Maps/_Mono/POI/pdvhelios.yml): The R&D consoles and the research disk terminal have PDV access, so they may spend the station's research points.
- [`Resources/Maps/_Mono/POI/pdvhelios_hw.yml`](../../../Resources/Maps/_Mono/POI/pdvhelios_hw.yml): The R&D consoles have their faction's access, and the data farm earns what other faction stations' do while pattern hunts are on.
- [`Resources/Maps/_Mono/POI/tsfmchalcyon.yml`](../../../Resources/Maps/_Mono/POI/tsfmchalcyon.yml): The R&D consoles have TSFMC access, so they may spend the station's research points.
- [`Resources/Maps/_Mono/POI/tsfmchalcyon_hw.yml`](../../../Resources/Maps/_Mono/POI/tsfmchalcyon_hw.yml): The R&D consoles have their faction's access, and the data farm earns what other faction stations' do while pattern hunts are on.
- [`Resources/Prototypes/_Mono/Entities/Structures/Machines/datafarms.yml`](../../../Resources/Prototypes/_Mono/Entities/Structures/Machines/datafarms.yml): a faction station's farm earns while pattern hunts are on
- [`Resources/Prototypes/_Mono/Roles/Jobs/Crocus/infantry_pdv.yml`](../../../Resources/Prototypes/_Mono/Roles/Jobs/Crocus/infantry_pdv.yml): what every other PDV job has, for the Helios R&D consoles among others
- [`Resources/Prototypes/Entities/Structures/Machines/Computers/computers.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/Computers/computers.yml)
  - the console opens the Codex window; WGBlueprintConsoleSystem puts the old key back with hunts off
  - the Codex window
  - what the console does now
  - hunts lost patterns and decodes their shards
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): recovered pattern recipes
- [`Resources/Prototypes/Guidebook/science.yml`](../../../Resources/Prototypes/Guidebook/science.yml)
  - science buys technology and hunts patterns
  - how a hunt works, step by step
  - technology is bought with points or hunted
- [`Resources/Prototypes/Recipes/Lathes/Packs/science.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/science.yml): known to every server while hunts are on
- [`Resources/Prototypes/Research/civilianservices.yml`](../../../Resources/Prototypes/Research/civilianservices.yml): the technology tree draws entities only
- [`Resources/Prototypes/Research/industrial.yml`](../../../Resources/Prototypes/Research/industrial.yml): the technology tree draws entities only

<!-- WOLFGATE-GENERATED END -->

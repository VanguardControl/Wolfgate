# Blueprints

The Blueprint Artifact System (BAS), by Gandalf2k15. It replaces research with points: a crew hunts lost patterns at
planet sites and brings them home to unlock them. Everything runs from the R&D console
(`ComputerResearchAndDevelopment`), so every ship that has one takes part and no map had to change.

## How it plays

1. **Pick.** The console opens the Codex window. Its Codex tab is the server's technology tree, its Relics tab lists lost
   items outside the tree. A request holds up to four patterns of one tier. A technology can only be picked once its
   prerequisites are known.
2. **Pay.** The fee is per request. It comes out of the server's research points first and the requester's bank for the
   rest. The bank ledger shows it as "Pattern hunt". Access set on the console applies to starting and dropping a hunt.
3. **Find.** The console claims a free site of the tier and names its signal. One shard for each pattern is hidden in the
   site's crates and lockers. What doesn't fit there lies on free floor, under a roof first.
4. **Decode.** A shard used on any powered R&D console becomes a Blueprint Construct.
5. **Unlock.** A Construct used on an R&D console adds the pattern to that console's server until the round ends. Anyone can
   take a shard or a Construct, and a Construct works on any server.

| Tier | Site rating | Worlds | Fee | Decoding | Patterns |
|---|---|---|---|---|---|
| I, Recovered | Moderate or easier | Merak | 5,000 | 10 s | 70 technologies, 14 relics |
| II, Lost | Hazardous | Fervidus, Thrascias | 15,000 | 25 s | 19 technologies, 22 relics |
| III, Forgotten | Extreme | Aerumna, Carcinoma | 40,000 | 45 s | 25 technologies, 10 relics |

In the tree, green nodes are known, amber ones can be hunted, dull amber ones are being hunted and red ones need their
prerequisites.

## Hunts and sites

- One hunt a console. It ends when every shard is decoded or destroyed, when it is abandoned, or when the console is taken
  apart. The console then recalibrates for five minutes. The fee is never paid back.
- Abandoning removes the shards that lie at the site. Carried ones and ones taken off the site stay.
- A site with no shard left in it is given back at once, while the hunt runs on.
- Hunts use the sites expeditions use: no city, depot, camp, wreck, operation or freshly cleared site. They never go to a
  pocket world (Rests module). A site belongs to one hunt, expedition or contract at a time
  (`WGPlanetPoiSite.BlueprintClaim`).
- There are few sites. By `Resources/Prototypes/_WG/PlanetPois/tables.yml` a round has 2 to 4 on Merak, up to 2 each on
  Fervidus and Thrascias, and at most 1 each on Aerumna and Carcinoma. One round in four has none for Tier III. Asclepiu is
  rated for Tier I, but its guaranteed settlements fill its table, so it never gets one.
- A hunt holds the ground chunks under its site (`BiomeSystem.WgHoldArea`), so no rock is laid over a shard while nobody is
  near. Contracts and expeditions leave those chunks held when they let go of their own, and hunts do the same for them.

## Technologies and relics

- Every tier-1 technology of a server's disciplines is free when the server map-initialises
  (`ResearchSystem.WGGrantBasicTechnologies`).
- Every other technology is hunt-only (`SharedResearchSystem.WGIsHuntOnly`). `techweb.yml` gives each one a pattern: tier 2
  is Recovered, tier 3 is Lost below a cost of 40,000 and Forgotten from there up. Rerun
  `python Tools/_WG/Blueprints/gen_techweb_patterns.py` after a change to the techweb. `WGBlueprintTest` fails while a
  technology has no pattern.
- A technology's pattern is only listed on servers that have one of its disciplines, so a faction's nodes are hunted from
  that faction's servers.
- The 46 relics are existing items picked because little else in the game hands them out. They print at the protolathe under
  Patterns. Antagonist kit, admin items, hull-breaching bombs and infinite ship ammo were left out on purpose. A few can
  be had another way too, such as thermal glasses from an EngiVend.
- Technology disks and printed blueprints found as loot still teach their recipes.

## Research points and decoding arrays

Points only pay locate fees. Data farms and other `ResearchPointSource` machines earn none
(`ResearchSystem.WGPassivePoints` is off). Artifacts, anomaly vessels, xenobiology bounties, xeno hearts and samples, and
research disks still pay.

Research data farms are decoding arrays now. Each powered one linked to the server cuts a quarter off the decoding time
that is left, down to 40% (`WGBlueprintDecode.Scale`).

## Limits

- Nothing carries over to the next round. Safety deposit boxes refuse shards and Constructs. They take many of the
  printed relics, by the box's usual rules.
- Rollback: nothing new is saved. A fee paid from the bank goes through the bank ledger, and a relic kept in a deposit box
  goes back with the box.
- A shard spawned by an admin holds no pattern. Set `Pattern` on its `WGBlueprintShard` component, or take one from a hunt.
- Not built yet: sites in Lattice space, shards on guards or in beasts, sanctioned hunts and unlawful shards, the decoding
  minigame, the Archaeolathe and its market, unknown patterns, the Tier III signal and the new-feature catalogue. The build
  steps are at the top of `Docs/_WG/Blueprints/DESIGN.md`.

## Testing it

The module has no commands and no cvars of its own. Worlds have to exist (`wg.planet_networks`, on in development builds).

- `WGBlueprintTest` plays a hunt from request to unlock. `WGBlueprintHuntTest` covers held ground, shard placement, site
  choice, access and the fee.
- In a dev client: spawn `ResearchAndDevelopmentServer` and `ComputerResearchAndDevelopment` on one powered grid. Give the
  server points with a `ResearchDisk65000`. Locate a Tier I relic, read the world and site off the hunt bar and go there
  with `wgplanet tp`.
- `NextHunt`, `Fees` and `DecodeTimes` on the console's `WGBlueprintLocator` component can be changed to skip the waiting.

Entry points: `WGBlueprintSystem` (window state, decoding, unlocking) and `WGBlueprintSystem.Hunts` (site choice, shard
placement, a hunt's end). Patterns are `wgBlueprintPattern` prototypes in `Resources/Prototypes/_WG/Blueprints`. The
guidebook's Science, Pattern Hunting and Technologies pages are in `Resources/ServerInfo/_WG/Blueprints`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Blueprints/ResearchSystem.Blueprints.cs`](ResearchSystem.Blueprints.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.cs`](WGBlueprintSystem.cs)
- [`Content.Server/_WG/Blueprints/WGBlueprintSystem.Hunts.cs`](WGBlueprintSystem.Hunts.cs)

### Shared

- [`Content.Shared/_WG/Blueprints/SharedResearchSystem.Blueprints.cs`](../../../Content.Shared/_WG/Blueprints/SharedResearchSystem.Blueprints.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintComponents.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintComponents.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintLocatorUi.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintLocatorUi.cs)
- [`Content.Shared/_WG/Blueprints/WGBlueprintPatternPrototype.cs`](../../../Content.Shared/_WG/Blueprints/WGBlueprintPatternPrototype.cs)

### Client

- [`Content.Client/_WG/Blueprints/WGBlueprintLocatorBoundUserInterface.cs`](../../../Content.Client/_WG/Blueprints/WGBlueprintLocatorBoundUserInterface.cs)
- [`Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml`](../../../Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml)
- [`Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml.cs`](../../../Content.Client/_WG/Blueprints/WGBlueprintLocatorWindow.xaml.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintHuntTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintHuntTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Blueprints/WGBlueprintTest.cs)

### Prototypes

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

- [`Content.IntegrationTests/Tests/ResearchTest.cs`](../../../Content.IntegrationTests/Tests/ResearchTest.cs): a recovered blueprint pattern unlocks its recipes too
- [`Content.Server/Research/Systems/ResearchSystem.PointSource.cs`](../../Research/Systems/ResearchSystem.PointSource.cs): no passive points; science earns them actively to fund hunts
- [`Content.Server/Research/Systems/ResearchSystem.Server.cs`](../../Research/Systems/ResearchSystem.Server.cs): tier-1 technology is free on every server
- [`Content.Shared/Research/Systems/SharedResearchSystem.cs`](../../../Content.Shared/Research/Systems/SharedResearchSystem.cs)
  - technology past tier 1 is recovered by hunting, not points
  - technology is recovered by hunts, not bought
- [`Resources/Prototypes/Entities/Structures/Machines/Computers/computers.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/Computers/computers.yml)
  - the console opens the Codex window; points research is gone
  - the Codex window replaces the points research window
  - the Codex window
  - hunts lost patterns and decodes their shards
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): recovered pattern recipes
- [`Resources/Prototypes/Guidebook/science.yml`](../../../Resources/Prototypes/Guidebook/science.yml)
  - science is pattern hunting now
  - how a hunt works, step by step
  - technology is hunted, not bought

<!-- WOLFGATE-GENERATED END -->

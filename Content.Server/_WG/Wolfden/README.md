# Wolfden

The colony server's game mode. So far it is the hub, the place everybody wakes up in.

- **The hub** is a zone of a module `Shards` that is never saved (`WGShardDenHub`). `WGHubPlanner` (module `PlanetCities`) plans it from two numbers: the season's gives the middle, the
  hub's own everything beyond. After a restart it is another place. `WGDenHubSource` builds the plan over many ticks: ground first, then the planet's own growth, then the stone and what stands about.
- **Another hub** while the server runs: `wgden renew`. The one there is stays until the new one is done. Then players find themselves on its road, with what they wear, carry and sit in. Anything
  left lying about is gone.
- **The stone** (`WGDenScion`) stands in the exact middle. It can be hurt and never breaks, it heals slowly (`wg.den.stone_heals`), and what was done to it stays for the season, across restarts
  (`data/wolfden/stone.json`). Each blow is in the admin log. Nobody can start a structure within seven tiles of it.
- **Its mood** is the sum of its causes, each with a name, a strength and an end: asleep, restless from 1, awake from 2. `wgden stir` and `wgden calm` set them; other systems call
  `WGDenSystem.Stir` and `Calm`.

Both `wg.shards.enabled` and `wg.den.enabled` have to be on. `wg.den.hub_form`, `wg.den.hub_folk` and `wg.den.hub_number` fix what the next hub is; left alone, all three are random.

## Adding to it

- A kind of place is a `wgHubForm` (module `PlanetCities`). It can be built once there is a `wgDenSite` for each kind of thing it asks for. Only the tent camp has them so far; the forms with streets
  and lots wait for their buildings.
- A `wgDenSite` is one way to furnish such a thing: what stands where, and who lives there.
- What stands in the middle is a `wgDenAnchor`. The Scion is a stand-in for whatever holds the place together.
- A new reason for the stone to stir is one call to `WGDenSystem.Stir`.

## Limits

- Building near the stone is refused when a structure is started. Carrying something there and bolting it down is not.
- `stone.json` has no worth to anybody, so the panel's rollback doesn't cover it.

<!-- WOLFGATE-GENERATED START -->
<!-- WOLFGATE-GENERATED END -->
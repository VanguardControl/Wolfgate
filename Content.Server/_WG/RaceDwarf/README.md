# RaceDwarf

What a dwarf does with stone, metal and drink. Each part is a component on `BaseMobDwarf`, so any body can be given one.

- **More ore by hand** (`WGHandMiner`, `WGHandMinerSystem`): a vein broken by a blow of the tool in the dwarf's own hand
  gives 25% more ore.
- **Sound the rock** (`WGStoneEar`, `WGStoneEarSystem`): a verb on natural rock. After a 3 second knock, one line about the
  nearest vein past the dwarf's sight and within 14 tiles. The wait is 20 seconds, and the knock is heard 10 tiles away.
- **Stone ale** (`WGStoneAle`, `stone_ale.yml`): three keg recipes, one ore and one glass bottle each, 15 minutes. A dwarf's
  stomach gets a buff in the cup slot at a tea's strength for 3 minutes after the last sip, half a tea's time, and is drunk for
  exactly as long. Everyone else gets ethanol and a popup.

`WGDwarfOreSystem` says what natural rock is (it breaks to a pickaxe, a scanner reads it and it isn't on a ship with a deed)
and which ore a vein holds. The `wgOreRing` prototypes in `ore_rings.yml` list the ores that count. `WGDwarfReadySystem` is
the check every ability makes: awake, up, uncuffed and not stunned.

## The extra ore

The extra is worked out from the vein's own yield, in single lumps. What is left over is the chance of one more, so a vein of
two pays the same share on average as one of twenty. It hangs on the melee blow and the held tool, so shots, ship drills,
mining lasers, mechs, explosives, machines and NPCs give none. Neither do boulders a ship's laser broke off, rock on a ship,
or a vein within 15 tiles of an anomaly, since rock anomalies grow new veins.

## What a knock gives away

The server looks for the vein when the knock is done, so a client has nothing to read before then. Only veins in natural rock
are looked at. An ore scanner the dwarf carries counts as sight, so the vein is always one the player can't see yet. The
direction is one of eight on the player's own screen and the distance one of three words.

<!-- WOLFGATE-GENERATED START -->
<!-- WOLFGATE-GENERATED END -->

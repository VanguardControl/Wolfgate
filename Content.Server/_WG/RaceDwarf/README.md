# RaceDwarf

What a dwarf does with stone, metal and drink. Each part is a component on `BaseMobDwarf`, so any body can be given one.

- **More ore by hand** (`WGHandMiner`, `WGHandMinerSystem`): a vein broken by a blow of the tool in the dwarf's own hand
  gives 25% more ore.

`WGDwarfOreSystem` says what natural rock is (it breaks to a pickaxe, a scanner reads it and it isn't on a ship with a deed)
and which ore a vein holds. The `wgOreRing` prototypes in `ore_rings.yml` list the ores that count. `WGDwarfReadySystem` is
the check every ability makes: awake, up, uncuffed and not stunned.

## The extra ore

The extra is worked out from the vein's own yield, in single lumps. What is left over is the chance of one more, so a vein of
two pays the same share on average as one of twenty. It hangs on the melee blow and the held tool, so shots, ship drills,
mining lasers, mechs, explosives, machines and NPCs give none. Neither do boulders a ship's laser broke off, rock on a ship,
or a vein within 15 tiles of an anomaly, since rock anomalies grow new veins.

<!-- WOLFGATE-GENERATED START -->
<!-- WOLFGATE-GENERATED END -->

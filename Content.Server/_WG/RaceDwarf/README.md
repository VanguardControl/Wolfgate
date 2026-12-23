# RaceDwarf

What a dwarf does with stone, metal and drink. Each part is a component on `BaseMobDwarf`, so any body can be given one.

- **More ore by hand** (`WGHandMiner`, `WGHandMinerSystem`): a vein broken by a blow of the tool in the dwarf's own hand
  gives 25% more ore.
- **Sound the rock** (`WGStoneEar`, `WGStoneEarSystem`): a verb on natural rock. After a 3 second knock, one line about the
  nearest vein past the dwarf's sight and within 14 tiles. The wait is 20 seconds, and the knock is heard 10 tiles away.
- **Stone ale** (`WGStoneAle`, `stone_ale.yml`): three keg recipes, one ore and one glass bottle each, 15 minutes. A dwarf's
  stomach gets a buff in the cup slot at a tea's strength for 3 minutes after the last sip, half a tea's time, and is drunk for
  exactly as long. Everyone else gets ethanol and a popup.
- **Maker's mark** (`WGMaker`, `WGMakersMark`, `WGMakersMarkSystem`): a verb with a lit welder on the dwarf's own metalwork, for 5
  minutes after it was made. It writes the maker's name and the date into the thing.
- **Forge work** (`WGSmith`, `WGForge`, `WGForgeWorkSystem`): a verb menu on the forge lists the `wgForgeGood` prototypes in
  `forge.yml`. Ten blows of a hammer in time with the glow, about 45 seconds.
- **Heels In** (`WGHeelsIn`, `WGHeelsInSystem`, `WGHeelsInJobsSystem`): an action. The next job stops breaking on damage and the
  dwarf is rooted (`WGRooted`) until it ends. 2 minutes between uses, 20 seconds without a job after giving up.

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

## Who made what

The maker's body remembers what it made, at most 60 things and for 30 minutes, so nothing else is tagged. It learns from three
events: `ConstructedEvent` when a build or a craft begins, `WGBuildAdvancedEvent` when a step turns one stage into the next,
and `WGLatheProducedEvent` when a lathe prints, for whoever queued it. A stage counts only if the one before it was this
maker's. Metal means steel, rods, plasteel, plastitanium or a precious metal in the recipe.

The mark is the character's real name and is refused while those around would read another one, so striking it never unmasks
anyone. `WGMakersMark` keeps the name and the time in Unix seconds as data fields, which ship saves and deposit boxes store.

## The timing at the forge

The server picks each glow, 3.4 to 5.4 seconds after the last, and judges a blow by its own clock when the hammer is used on
the forge: on time within 0.35 seconds, and only the first blow for each glow. `WGForgePiece` sends the client the moment of
the next glow and nothing about the score, and `WGForgeGlowSystem` draws it. A client's clock already runs ahead by its delay,
so a blow struck at the brightest moment on screen arrives on time.

Each piece takes an even number of sheets, sells for less than they do and holds less metal, which `DwarfForgeWorkTest` checks
for every `wgForgeGood`. The tools are children of the printed ones with a lower price.

## Which jobs count

`WGHeelsInJobsSystem.IsJob` is a list of do-after kinds, so a new kind counts only once it is added there: construction steps that
bring a build closer to done, repairs, the ship repair tool, digging and sounding rock. It looks at the target, and at what a
construction, a machine board or a ship repair will turn into, and leaves out doors, guns and explosives. The first step of a
new structure isn't covered, because its do-after doesn't say what is being built. RCDs aren't either.

Only bodies waiting for a job, doing one or just out of one carry `WGHeelsInActive`, and only those are looked at each tick. A shove
that lands on a dwarf at work costs stamina and can floor a tired one, but doesn't take the tool. Nothing here makes a job faster.

<!-- WOLFGATE-GENERATED START -->
<!-- WOLFGATE-GENERATED END -->

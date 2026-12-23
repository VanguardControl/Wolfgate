# RaceSynth

What the parts in a Synth's own chest can do. Everything hangs on `WGSynthFrame`, a marker on the prototype of the Synth's
torso, and on the organs in its slots. Nothing asks for the species or for the synthetic biotype, so an IPC, a converted body
or anyone who has a Synth organ sewn in gets none of it. The three parts show on the FITTINGS tab of the chassis panel
(`WGChassisPanelWindow.Fittings.cs`), which only a body with that torso has.

- **Spare bay** (`SpareBay`, `spare_bay.yml`): `WGSynthSpareCradle` takes the red brick's place in the spare slot and holds one
  cyborg module, seated and pulled by hand through the open bay (4 seconds each on yourself, 2 for someone else). The module's tools
  fold out onto extra hands (*Fold Tools*, the panel, or the drop key to fold in) and draw 1 charge a second.
  - `WGSpareCradle.modules` is an allow list. `WGSpareModuleSystem.Refusal` also looks at a listed module's items and refuses it
    if one is a gun, a stun baton, an energy sword, an emag or a tether gun. To let a module in, add it to the list.
  - Stacks and bags stay in the module, and so do a cyborg's gripper hands: a stack could be split and carried off, and a bag would be a
    hidden pocket. The RCD and construction modules are left out because they make hull material out of nothing.
  - `WGSpareToolsOut` is on the body only while tools are out. Every way out removes it, and its shutdown puts each tool back in its
    module and takes the hands off: death, gibbing, the bay opening, the module or cradle leaving, polymorph, cryosleep, going into
    any container, cuffs, a stun or a fall, a shove, an EMP, a flat cell, losing the last hand, the player leaving. A tool that is lost
    takes its hand with it. Tools are `Unremoveable` while out.
  - The tools a module holds are the ones a cyborg would find in it (`BorgSystem.WgStowedItems`). They add nothing to its price.
- **Energy coil** (`EnergyCoil`, `energy_coil.yml`): a tank for 20,000 charge. It is no `Battery`, so chargers, drinkers, prices and
  magazines don't see it, and it is empty whenever it is out of a body.
  - In: 5,000 a pull from an APC, taken from that APC.
  - Out, to a battery: in an item, a cyborg, a machine person or their suit, 1 for 1. A weapon gets half of what the coil spends, one a
    minute. Nothing on a power grid can be filled. What a cell got from a coil is taken off its price (`WGCoilCharged`).
  - Out, to a machine: a hand on an unpowered machine sets `ApcPowerReceiver.WgHandPowered`, which only makes it count as
    powered. No power is supplied to the grid behind it. The coil pays the machine's own draw a second ahead, and
    `PowerNetSystem.WgSetHandPowered` stops the machine in the same tick the hand leaves. The flag isn't saved. Machines over
    1,000 a second, chargers, machines that fill a battery, thrusters, turrets and ship weapons are refused. A console has a small
    buffer that asks the grid for next to nothing once it is full, so it is billed at its prototype's `powerLoad`, and the buffer
    isn't filled by hand, or the console would stay on after.
  - Above half full the body has `WGCoilHot`: a light and a hum on an attached entity, twice the shock damage, and a dump on an EMP or a
    pulled coil (4 seconds stunned, two limbs shorted).
- **Converter** (`Workshop`, `workshop.yml`): the Synth's stomach. It keeps 70% of the steel, glass and plastic in what it is fed, up to
  30 sheets, learns up to 12 patterns by holding a thing for 10 seconds, and prints them for the recipe's materials, twice the
  recipe's time and 40 charge.
  - What can be learned is `WGConverter.recipes`, an allow list of lathe recipes. `IsSimple` also refuses a listed recipe that takes
    anything but the three materials. To add one, list it, and check that taking the result apart gives no more than it cost.
  - Items with any other material in them are refused rather than ruined, and so are full containers, ID cards, PDAs, organs and
    objectives.
  - A printed item carries `WGSynthPrinted`: no price, no cargo sale, and no material, food or reagents to get back out of it.
    Printed stacks never merge with others (`SharedStackSystem.WgKeptApart`), and what is split off one is marked too.
  - The store tips out as sheets when the Synth is gibbed, when the converter is pulled, and on a torso hit with the bay open.
    Patterns stay in the converter for the round and aren't saved.
- `WGSynthReadySystem` holds what keeps a Synth from using any of this.

**Adding a part**: give `WGSynthPanelState` a field in a partial file, fill it from `WGChassisPanelBuildEvent` on your own body
component, and give the window a `Build` and `Update` partial like the others.

Idle, none of this runs: each system's update only walks the components that are there while tools are out, a machine is held or something
prints.

Tests: `SpareBayTest`, `EnergyCoilTest`, `WorkshopTest`.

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
- `WGSynthReadySystem` holds what keeps a Synth from using any of this.

**Adding a part**: give `WGSynthPanelState` a field in a partial file, fill it from `WGChassisPanelBuildEvent` on your own body
component, and give the window a `Build` and `Update` partial like the others.

Idle, none of this runs: each system's update only walks the components that are there while tools are out, a machine is held or something
prints.

Tests: `SpareBayTest`, `EnergyCoilTest`, `WorkshopTest`.

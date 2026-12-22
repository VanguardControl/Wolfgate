# MachineMagnet

A switchable magnet for a powered machine (`WGMachineMagnet`), working like the material silo's: right-click or alt-click
the machine to switch it, examine the machine to see whether it is on. Once a second it offers the machine up to 15 items
lying within range; held items, items in containers and items in flight are never offered. It starts off and does nothing
without power.

A machine takes items by handling `WGMachineMagnetPullEvent`. The parts silo (module `Lathe`) takes fabrication parts and
the ammo loader (`WGAmmoLoaderMagnetSystem`) takes ship ammunition, by the tags in its prototype's whitelist. Add a new
ship ammunition tag there. Taking something back out of either machine by its window switches the magnet off, so it isn't
pulled straight back in.

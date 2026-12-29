# AmmoLoader

Changes to the ship ammo loader (`AmmoLoader`, `AmmoLoaderSmall`) and its window, which come from Monolith and LuaCorp.

- Part-used magazines have a tile of their own, right after the full ones of the same type. Dragging a tile onto a
  turret, or pressing its Unload button, takes from that tile only.
- Loading by a linked signal, or by a gun that feeds itself after each shot, takes part-used magazines first. A gun that
  holds one magazine takes one for each signal.
- The stored ammunition can be sorted by name, most rounds or fewest rounds. A type is placed by its full and part-used
  rounds together, and empty containers stay last. The choice lasts until the game is closed.
- `WGAmmoLoaderLiveSystem` refreshes an open window once a second, so its counts follow the turrets as they fire. The
  window holds a refresh back while the mouse is pressed on it, so a drag or a click isn't lost.

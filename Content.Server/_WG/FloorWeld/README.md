# FloorWeld

Anchored machines, belts, thrusters and other structures can be welded to the floor, so nobody rotates or removes them by
mistake. Right-click one with a lit welder in hand and pick Weld to Floor; Cut Floor Weld undoes it. Each takes 3 seconds
and 3 units of fuel (`WeldTime` and `WeldFuel` in `WGFloorWeldSystem`), and examining the thing shows the weld.

While `WGFloorWeldComponent` is on it, it can't be rotated by key or verb, unwrenched, or taken through any construction
step such as prying a machine apart. Its panel still opens, it can still be repaired, and damage still destroys it. Doors,
lockers, crates and vents are left out, since a welder already seals those (`WeldableComponent`). Anything that comes off
the floor another way loses its weld.

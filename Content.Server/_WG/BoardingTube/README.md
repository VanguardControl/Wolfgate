# BoardingTube

A docking umbilical that ends in a cutting head. It latches on to the bare hull of another ship and cuts a hole a tile wide in
it. The passage itself is a `WGDockingTube` like any other (module `DockingTube`): `WGBoardingTubeComponent` on the housing gives
its end a grip on a hull where the other models have a docking port.

## Using it

Bolt it into the hull facing space, power it, extend it from the hatch menu and bring the end within 1.2 tiles of a wall or
window of the other ship, square to it. "Latch onto Hull and Cut" draws the gap closed for 3 seconds and cuts for 25, or up to 45
through tougher walls. The wall then goes, a collar takes its place and holds the air in, and the door in the head opens. "Let Go of Ship" ends it at any time. The hole stays and is open to space once the collar is gone. The passage comes in only after it
has let go.

It refuses:

- stations, protected and fixed hulls, planets, and any ship docked to one of those, and works from none of them;
- a ship with its shield up, one docked to the boarder, and ships that move at over 1 m/s or 3 degrees a second to each other;
- doors, walls that can't be destroyed, and walls with another wall, a machine or no floor behind them;
- a boarder that hides itself from radar;
- a safe zone. The attempt is an offence there (`WGSafeZoneSystem.RefusesBoarding`): a warning, then the beam;
- a ship that another tube holds, or that one let go of in the last 10 minutes;
- somebody's own ship (`ShipOwnershipComponent` or a deed on the grid) with no player awake aboard, the boarder's own crew left
  out. If the last one goes while it cuts, it waits and lets go after 60 seconds. NPC ships and wrecks need nobody.

## What the other ship can do

It hears a klaxon and an announcement over its speakers with the side of the hull, and its helms show it every 10 seconds. The
latch counts as a ship weapon's hit for NPC crews, stations and the fights of a safe zone. The crew can:

- shoot a section or the head;
- fly off: past 1.5 m/s² times the reduced mass of the two ships the passage tears;
- jump: the grip is a joint and no dock, so the ships never jump as one, and it doesn't stop a drive from spooling;
- pry the clamp off from inside with a crowbar in 10 seconds, at the cut or later at the collar;
- wait behind the hole.

A beaten tube tears like the other models and has to be welded.

## Admins

- `wg.boarding_tube.enabled` turns it off; tubes that hold a ship let go.
- The admin log has every latch, cut, opening, prying and release, attempts in a safe zone and on ships with nobody awake
  aboard, and every player who comes through a hole.

## Where it comes from

Viper Group researches it and prints the flatpack, and the market at the Filthy Grail sells it (`WGHollowOnlyCondition` keeps it
out of other uplinks). No vendor and no cargo catalogue has it.

## Look

The style `WGDockingTubeStyleBoarding` in `styles.yml`. It has two pieces more than an umbilical's: `cut`, on the inside of the
wall while it cuts, and `collar`, in the hole. See "Adding a look" in the `DockingTube` README.

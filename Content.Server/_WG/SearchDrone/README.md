# SearchDrone

Solar drones that hunt for one ship or one person on behalf of the Viper Group. They find ships that run with their IFF
off and people whose suit sensors are off.

## Getting a drone

The Vipers research **Viper Group Search Drones** in their own part of the research tree, print the search drone console
board at a circuit imprinter and build the console from it. Anyone can own the board, but only a Viper can use the
console.

At the console, press **Ship** or **Person**, pick a name from the list and buy one of three drones. It is paid from the bank
and lands on a clear tile beside the console, already set to its target. The target can't be changed afterwards. The list
leaves out new players and their ships, and says when a ship's IFF is on, since the sector map shows that one already.

| Drone | Price | Speed | Health | Sensors, against a ship's helm |
|---|---|---|---|---|
| Garter | 20,000 | 100 m/s | 1,000 | Half as far |
| Krait | 40,000 | 150 m/s | 1,250 | Three quarters as far |
| Taipan | 80,000 | 200 m/s | 1,500 | As far |

It is too big to carry. Pull it out through an airlock into open space, clear of any deck, and activate it there. It launches,
and it can't be taken back. The Group may own four drones at once, launched or not. More consoles don't raise that number,
since every console shows the same drones, toggles and sightings.

## The search

A launched drone flies from one random spot to the next, inside Dissonance, until it is destroyed. It senses ships by heat
and size as a radar does, and any ship within 1 km however cold. It turns aside for a ship it hasn't looked at, comes within
500 m and scans for 10 seconds. In a search for a ship it passes by other ships that show their IFF. In a search for a person
it scans those too, and finds the person by whose body is aboard. It scans a wrong ship only once, and goes back to one only
if the person has boarded it since.

A find goes into the console's list of the latest 20 sightings, with the time and the radar's coordinates. The drone then
leaves that ship alone for 10 minutes and searches on. It does the same with a ship that docks or cloaks while the drone is
after it.

A drone is set to that one ship or body. If the ship is sold, the body is gone or the person has gone into cryosleep, the console
says so within 10 seconds. Someone who wakes up again is looked for as before. The drone keeps its place until someone destroys it,
and another ship given the same name is not its target. A ship that is only renamed is still found, and the console and the radio
call then give both its names.

It never looks into a station, a ship docked at one or lying in its berth, a cloaked ship or a new player's ship, and it finds
nothing on another map, such as a planet or in FTL.

## Toggles

Each drone has its own, and any Viper can set them at a console before launch or in flight.

- **Pause** stops the drone and its scanning, and ends any shadowing. It keeps its place.
- **Stay Central** keeps it within 25 km of the sector's centre.
- **Quiet Flight** halves its speed and how far off its mark shows on radar. It is on hold while the drone shadows or flees.
- **Shadow** keeps it with its target for 5 minutes after a find and brings the sighting up to date every minute.
- **Retire on Find** destroys it after a find, or after shadowing.
- **Radio Call** reads each sighting out on the Viper channel, and says so when the drone is lost. Without it, the console is the
  only place that shows them.

**Destroy** ends a drone wherever it is and frees its place. Nothing is refunded.

## Camera

**Camera** takes the place of what is for sale and shows what is round a drone in flight, with its coordinates. Scroll over the
view to zoom. Close up it is a live picture of 22 m to each side, and walls block it. Further out, to 1,000 m, it shows the
shapes of ships, stations, wrecks and rocks as a radar does, without names and without cloaked ships. Over a ship it shows
shapes only, so it can't look into the rooms.

The toggles work meanwhile, and the camera goes along to another drone when that one is picked. It goes off when the console is
closed, out of reach, or the drone is lost.

## Meeting one

A drone shows on radar as a small grey mark within 1 km, or 500 m in quiet flight. That is the only warning. A ship that
flies into one shoves it aside without harm to either.

A drone keeps out of the way of ships, wrecks and rocks, also while it scans. Only a paused one holds still. If a ship closes
round one all the same, the drone looks for a way out through open doors and holes. It opens nothing itself. With every way
shut it waits by a door until one opens, and the crew can break it there. The Vipers can still destroy it from the console.

Any shot or beam in open space that passes within 100 m drives it off, whoever fired, and so does a hit. It breaks off its scan
or its shadowing, flies 5 km away at full speed and takes up the search again. A ship it hadn't finished scanning isn't dealt
with, so it may come back for that one. A gunfight inside a ship doesn't bother it, and a paused drone stays where it is.

It takes three hits or more from most ship guns to break one, though a railgun still ends it with one, and it mends 1 damage a
second. NPCs never aim at it, but a stray shot of theirs hurts it like any other. One shot down frees
its place, and the console lists where it was lost.

## Code

`WGSearchDroneSystem` holds the Group's drones and sightings for the round, and tells each drone which ship to go after. The flying is
the module `DroneFlight`, which other robots can use too. The packed drone (`WGSearchDronePackedComponent`) is replaced by a flying one
(`WGSearchDroneComponent`) at launch. Prices, speeds and sensors are in `search_drone.yml`. Ranges and waits have their defaults in
`WGSearchDrone.cs` and `WGDroneFlight.cs` and can be set in the prototype too.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/SearchDrone/WGSearchDroneSystem.cs`](WGSearchDroneSystem.cs)

### Shared

- [`Content.Shared/_WG/SearchDrone/WGSearchDrone.cs`](../../../Content.Shared/_WG/SearchDrone/WGSearchDrone.cs)

### Client

- [`Content.Client/_WG/SearchDrone/WGSearchDroneUi.cs`](../../../Content.Client/_WG/SearchDrone/WGSearchDroneUi.cs)

### Prototypes

- [`Resources/Prototypes/_WG/SearchDrone/search_drone.yml`](../../../Resources/Prototypes/_WG/SearchDrone/search_drone.yml)

### Localization

- [`Resources/Locale/en-US/_WG/SearchDrone/search-drone.ftl`](../../../Resources/Locale/en-US/_WG/SearchDrone/search-drone.ftl)

### Textures

- [`Resources/Textures/_WG/SearchDrone/search_drone.rsi/`](../../../Resources/Textures/_WG/SearchDrone/search_drone.rsi/)

## Non-modular edits

- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): the Viper Group's search drone console board

<!-- WOLFGATE-GENERATED END -->

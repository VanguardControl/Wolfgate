# SafeZones

A station with a `WGSafeZone` component acts on ships that fire in its safe zone. It has no guns. It warns the ship, and
if the ship goes on firing it takes it in a tractor beam and carries it out past the edge.

Caelestinus Central has the component, set in its game map (`gridComponents` in `_Mono/Outpost/caelestinus.yml`). Medical
Dispatch or any other station gets it the same way, or from `addComponents` on its point of interest.

## What happens

- **An offence** is a ship gun fired inside the zone, or a hit from outside it on the station or on a ship in the zone. The
  zone is a circle of `radius` (256 m, the safe zone rule's distance) round the middle of the station. Hits under 5 damage
  don't count.
- **Warning.** The first offence gets the ship a hail over its PA, and a popup at each powered helm and gunnery console. It
  says what the ship did and what comes next. Every radar shows the ship as `WARNED` until 120 s after its last offence.
- **Beam.** An offence 10 s or more after the warning has the ship taken, from up to 1000 m out. Its guns fall silent, its
  free docking ports lock, the helm shows the capture warning and radars show it as `UNDER TOW`. The beam stops the ship
  and its spin, then carries it out at 6 m/s until its whole hull is 8 m past the edge. A ship taken from outside the zone
  goes 100 m further off. It is left at rest with its guns and ports as they were.
- **Rest.** The ship isn't taken again for 60 s. After that, the next offence has it taken with no new warning while it is
  still marked.
- **No engine beats the beam.** Each physics step it cancels the engines' force on the ship and on everything docked to it,
  then sets their speed.
- **The way out** is straight away from the station. Once a second the beam looks 20 m ahead along it, with a tile to spare
  to each side, and turns up to 135 degrees off to pass other hulls. If every way is blocked it holds the ship still and
  looks again. After 150 s it lets go wherever the ship is.

A ship the beam can't take is hailed again every 30 s while it fires: one docked to the station or to anything else fixed,
anchored in place, jumping or out of reach.

## Who is left alone

- Ships staff protect: a `WGShipCommand` vessel such as the Lupercal, and any ship with grid godmode, blast protection or
  unrestricted FTL.
- NPC ships: hostile drones, encounter ships that boarders haven't seized, and ships an NPC crew flies with no player aboard
  and no owner.
- The judges' and station command's own ships: a hull sold only on `Caelestinus` or `CaelestinusCommand` access that still
  flies the station's flag. The station's own guns never count.
- Mining lasers and flares. Towing harpoons aren't fire-controlled guns, so they never reach this module.
- Point defence. A ship's fire doesn't count while another ship's missile is in flight within 300 m of it. A hit on the
  station or on a ship still does.

The station stands aside for everyone, and lets go of any ship it has, once the Lattice is unstrung, after the round ends,
and for 60 s after an enemy of the judges (`WGJudges` in the standings: the Reavers, the ADS, the corsairs) or a hostile
drone attacks in the zone.

Apart from that raid rule it doesn't tell defence from attack. Someone who fires back is warned like anyone else.

## So nobody can use it as a weapon

- **Having another ship carried off by firing its guns.** A second's burst only gets the ship a warning, which its whole crew
  hears. To have it taken, someone has to hold its gunnery for ten seconds more. The admin log names whoever has a
  gunnery console open at each warning and capture.
- **Shooting at someone from outside so they get towed for answering.** Hits on a ship in the zone count too, so the one
  outside is warned first, and is in reach up to 1000 m.
- **Getting away from a chase.** The beam is slower than any ship and leads away from the station, not from the enemy. The
  ship can't fire meanwhile and can still be shot. Its hunter is only taken if it fires in the zone itself.
- **Holding a ship to board it.** Its free ports are locked while the beam has it, and only its own crew can unlock them.
  Ships already docked can cast off at any time, and are let go when they do. The hold ends after 150 s at the most.
- **Sheltering behind a dock.** A ship docked to the shooter goes with it. Docking to the station keeps a ship from being
  taken but not from being warned and logged.

## Admins

`wg.safe_zone.enabled` switches it off, which frees any ship held at once. Each warning, capture and release is in the admin
log under `Action`. The numbers above are fields of `WGSafeZone` and can be changed in VV.

## Cost

`ShipShieldsSystem` calls `WGSafeZoneSystem.GunFired` for each ship gun shot, which compares the gun's distance to each
zone and stops there for a ship outside. Hits come from events that exist already. A ship in a zone is judged at most once
a second for firing and once for hits. While no ship is warned or held nothing runs.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/SafeZones/WGSafeZoneComponent.cs`](WGSafeZoneComponent.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneMath.cs`](WGSafeZoneMath.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneSystem.Beam.cs`](WGSafeZoneSystem.Beam.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneSystem.cs`](WGSafeZoneSystem.cs)
- [`Content.Server/_WG/SafeZones/WGSafeZoneSystem.Rules.cs`](WGSafeZoneSystem.Rules.cs)

### Shared

- [`Content.Shared/_WG/SafeZones/SafeZoneCVars.cs`](../../../Content.Shared/_WG/SafeZones/SafeZoneCVars.cs)
- [`Content.Shared/_WG/SafeZones/WGSafeZoneWarnedComponent.cs`](../../../Content.Shared/_WG/SafeZones/WGSafeZoneWarnedComponent.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/SafeZones/WGSafeZoneTest.cs`](../../../Content.IntegrationTests/Tests/_WG/SafeZones/WGSafeZoneTest.cs)

### Unit tests

- [`Content.Tests/_WG/SafeZones/WGSafeZoneMathTest.cs`](../../../Content.Tests/_WG/SafeZones/WGSafeZoneMathTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/SafeZones/safe-zones.ftl`](../../../Resources/Locale/en-US/_WG/SafeZones/safe-zones.ftl)

## Non-modular edits

- [`Content.Shared/Shuttles/Systems/SharedShuttleSystem.IFF.cs`](../../../Content.Shared/Shuttles/Systems/SharedShuttleSystem.IFF.cs): a ship a station has warned or is carrying out of its safe zone says so on the scanner
- [`Resources/Prototypes/_Mono/Outpost/caelestinus.yml`](../../../Resources/Prototypes/_Mono/Outpost/caelestinus.yml): warns ships that fire in the safe zone and carries out those that go on
- [`Resources/ServerInfo/_Mono/Guidebook/Rules/Roleplay/Seven_SafeZones.md`](../../../Resources/ServerInfo/_Mono/Guidebook/Rules/Roleplay/Seven_SafeZones.md): what the station does about gunfire

<!-- WOLFGATE-GENERATED END -->

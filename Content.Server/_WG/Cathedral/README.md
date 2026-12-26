# Cathedral

The Monolithian Shard: a world behind a rift deep in the Coda that breathes, and the Choir's base. It is a piece of the
Monolith, and its church is built onto it. Now and then it rises into the sector for half an hour, and takes whoever is
still on it along as it sinks. The design is in `Docs/_WG/Cathedral/DESIGN.md`, a document to a subject.
`Docs/_WG/Cathedral/Plan.md` says what is built, what isn't yet and what differs from the documents.

**For players.** Everything on it keeps one clock, a breath of 72 seconds. On the stroke everybody who belongs there
stands still, and so should you. Running, light, noise and blood open people's eyes; walking doesn't. Shut your own eyes
and you see the world as it is sung. Only a ship with one of the Choir at the helm gets in by the rift. Any ship gets
out by it.

**For admins.** `wgcathedral status`, `gate`, `build`, `rise`, `sink [minutes]`, `feast [id|none]`, `alarm [off]` (rings
it for where you stand), `memory [clear]`, `box clear <name>` (wipes what somebody said off every recorder) and
`goto [place|x y]`: see `Content.Server/_WG/Cathedral/WGCathedralCommand.cs`.

| Folder | What is in it |
|---|---|
| `World` | The gate and its rift, rising and sinking, the warnings, the look from orbit |
| `Land` | The planner that lays roads, fields, villages, chapels and crypts, and the church and steeple from `floors.yml` |
| `Laws` | The breath, the stroke, the hand, eyes, the place that is kept for each visitor, the world without an edge |
| `People` | The pilgrims' timetable: where each is follows from the clock, and only those near somebody have a body |
| `News` | Suspicion, telling, the beadles and their orders, the challenge, the alarm, the word |
| `Sight` | The world as it is sung, and shut eyes |
| `Chapels` | The six chapels, their powers, their keepers, breaking them and turning them |
| `Nave` | The pews, which are the score, the seats that are kept, and the Precentor |
| `Returned` | The dead who come back as pilgrims or as Choir |
| `Choir` | The pulpit, the prayer at the high altar, the table in the Chapter House |
| `Feasts` | What each rising keeps |
| `Procession` | The Sultan's hymn, and leading people off the world |
| `Rooms` | The Font, the Penitent's Way, the Vestry, lost property, the lost ships, the way out by the torn chapel |
| `Crypts` | The recorders that can be taken, waking the pilgrim who is on one, and the one that is still recording. What the shelves say is the client's, by the clock |
| `Strange` | Who walks beside you, the wells, the Long Road, the Field of Candles, the Mirror Dock |
| `Relics` | Eight things worth taking, what each does and what it costs whoever holds it |
| `Faces` | Who has hurt it, and the portraits that hang in its chapels the next time it rises |
| `Memory` | What it remembers of the last round (database table `WolfgateCathedralMark`) |

The old rites are `WGCathedralSystem`'s and work on any grid with `WGCathedralGridComponent`:

- **Doors and the Toll:** the great doors open only from inside (`WGOneWayDoor`, both leaves together). The Toll's open
  from outside while the toll is paid: a body left on the bier, or a living volunteer standing on it. They open for a
  penitent too.
- **The hymn and the bell:** while the Precentor leads it, or anything still sings where there is none, the congregation
  sits. The great bell tolls for everyone in the Coda.
- **The dead:** every player death goes on the Wall of Names (database table `WolfgateCathedralName`), which has a live,
  searchable window. A Choir member's fall doesn't, since the song gets them up again. The same record feeds the
  Ossuary's skulls, the lectern and the confessional, which answers in a dead player's words. Gear from Coda deaths ends
  up in the Reliquary.
- **The Keystone:** it slows its carrier, draws hunters and the leviathan, and rings the bells when taken. Used on a dead
  anchor's station it raises the anchor and restrings an unstrung Lattice (`WGLatticeSystem.Restring.cs`). The altar
  grows a new one an hour after the last left. After Tacet it is set down as a Lantern.
- **The Vigil:** watchers wake as anchors fall or a Keystone is lifted, and sealed sarcophagi open for anyone near.

As it begins to toll, work on it goes up on the contract boards: see `WGContractSystem.Cathedral.cs` and
`Docs/_WG/Cathedral/Contracts.md`.

The tests are `Content.IntegrationTests/Tests/_WG/Cathedral` and `Content.Tests/_WG/Cathedral`. Most use
`WGSurfaceCathedralTest`, the same ground at a radius of 128 with two roads and two chapels.

## Credits

Each RSI's `meta.json` and each `attributions.yml` says what it was made from.

- **Paragon-Moon** (<https://github.com/Endless-Seas/Paragon-Moon>, art under CC BY-SA 3.0): the church's floors, organ,
  hangings, statues and furniture, most of the ground, graves, trees, the well, robes, crops and flowers, the globe.
- **Meridian-Rift** (<https://github.com/Aphelion-Moon/Meridian-Rift>, art under CC BY-SA 3.0): ash, the beadles' stave,
  sky lanterns, the ships' models, paper masks. Art only, no code.
- **DS13-2.0** (<https://github.com/DS-13-Dev-Team/DS13-2.0>): the great doors.
- Everything else is made from art and sound that was in the game already. The world's own voice is
  `Resources/Audio/_WG/Fragments/seeing.ogg`, plain, slowed, or sung through the shapes of vowels.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Cathedral/Chapels/WGCathedralChapelSystem.cs`](Chapels/WGCathedralChapelSystem.cs)
- [`Content.Server/_WG/Cathedral/Chapels/WGCathedralChapelSystem.Parts.cs`](Chapels/WGCathedralChapelSystem.Parts.cs)
- [`Content.Server/_WG/Cathedral/Chapels/WGCathedralChapelSystem.Powers.cs`](Chapels/WGCathedralChapelSystem.Powers.cs)
- [`Content.Server/_WG/Cathedral/Chapels/WGCathedralChapelSystem.Turning.cs`](Chapels/WGCathedralChapelSystem.Turning.cs)
- [`Content.Server/_WG/Cathedral/Chapels/WGCathedralKeeperSystem.cs`](Chapels/WGCathedralKeeperSystem.cs)
- [`Content.Server/_WG/Cathedral/Chapels/WGChapelComponents.cs`](Chapels/WGChapelComponents.cs)
- [`Content.Server/_WG/Cathedral/Choir/WGCathedralAltarPrayerSystem.cs`](Choir/WGCathedralAltarPrayerSystem.cs)
- [`Content.Server/_WG/Cathedral/Choir/WGCathedralPulpitSystem.cs`](Choir/WGCathedralPulpitSystem.cs)
- [`Content.Server/_WG/Cathedral/Choir/WGChapterTableSystem.cs`](Choir/WGChapterTableSystem.cs)
- [`Content.Server/_WG/Cathedral/Crypts/WGCryptBoxSystem.cs`](Crypts/WGCryptBoxSystem.cs)
- [`Content.Server/_WG/Cathedral/Crypts/WGCryptBoxSystem.Wake.cs`](Crypts/WGCryptBoxSystem.Wake.cs)
- [`Content.Server/_WG/Cathedral/Crypts/WGCryptComponents.cs`](Crypts/WGCryptComponents.cs)
- [`Content.Server/_WG/Cathedral/Crypts/WGLastRecorderSystem.cs`](Crypts/WGLastRecorderSystem.cs)
- [`Content.Server/_WG/Cathedral/Faces/WGCathedralFacesSystem.cs`](Faces/WGCathedralFacesSystem.cs)
- [`Content.Server/_WG/Cathedral/Faces/WGFaceComponents.cs`](Faces/WGFaceComponents.cs)
- [`Content.Server/_WG/Cathedral/Faces/WGFaceTally.cs`](Faces/WGFaceTally.cs)
- [`Content.Server/_WG/Cathedral/Feasts/WGCathedralFeastSystem.cs`](Feasts/WGCathedralFeastSystem.cs)
- [`Content.Server/_WG/Cathedral/Land/WGCathedralLandComponent.cs`](Land/WGCathedralLandComponent.cs)
- [`Content.Server/_WG/Cathedral/Land/WGCathedralLandSystem.Buildings.cs`](Land/WGCathedralLandSystem.Buildings.cs)
- [`Content.Server/_WG/Cathedral/Land/WGCathedralLandSystem.cs`](Land/WGCathedralLandSystem.cs)
- [`Content.Server/_WG/Cathedral/Land/WGCathedralPlan.cs`](Land/WGCathedralPlan.cs)
- [`Content.Server/_WG/Cathedral/Land/WGCathedralPlanner.Crypts.cs`](Land/WGCathedralPlanner.Crypts.cs)
- [`Content.Server/_WG/Cathedral/Land/WGCathedralPlanner.cs`](Land/WGCathedralPlanner.cs)
- [`Content.Server/_WG/Cathedral/Land/WGCathedralPlanner.Sites.cs`](Land/WGCathedralPlanner.Sites.cs)
- [`Content.Server/_WG/Cathedral/Land/WGStandingSystem.cs`](Land/WGStandingSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/ClockSystem.Cathedral.cs`](Laws/ClockSystem.Cathedral.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGCathedralAgreementSystem.cs`](Laws/WGCathedralAgreementSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGCathedralAshSystem.cs`](Laws/WGCathedralAshSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGCathedralCanonSystem.cs`](Laws/WGCathedralCanonSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGCathedralEyesSystem.cs`](Laws/WGCathedralEyesSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGCathedralLightSystem.cs`](Laws/WGCathedralLightSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGCathedralPlaceSystem.cs`](Laws/WGCathedralPlaceSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGCathedralStrokeSystem.cs`](Laws/WGCathedralStrokeSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGNoEdgeSystem.cs`](Laws/WGNoEdgeSystem.cs)
- [`Content.Server/_WG/Cathedral/Laws/WGStrokeWatcherSystem.cs`](Laws/WGStrokeWatcherSystem.cs)
- [`Content.Server/_WG/Cathedral/Memory/WGCathedralMemory.cs`](Memory/WGCathedralMemory.cs)
- [`Content.Server/_WG/Cathedral/Memory/WGCathedralMemorySystem.cs`](Memory/WGCathedralMemorySystem.cs)
- [`Content.Server/_WG/Cathedral/Nave/WGCathedralNaveComponents.cs`](Nave/WGCathedralNaveComponents.cs)
- [`Content.Server/_WG/Cathedral/Nave/WGCathedralPewSystem.cs`](Nave/WGCathedralPewSystem.cs)
- [`Content.Server/_WG/Cathedral/Nave/WGCathedralPewSystem.Kept.cs`](Nave/WGCathedralPewSystem.Kept.cs)
- [`Content.Server/_WG/Cathedral/Nave/WGCathedralPrecentorSystem.Crowd.cs`](Nave/WGCathedralPrecentorSystem.Crowd.cs)
- [`Content.Server/_WG/Cathedral/Nave/WGCathedralPrecentorSystem.cs`](Nave/WGCathedralPrecentorSystem.cs)
- [`Content.Server/_WG/Cathedral/News/PointingSystem.Mobs.cs`](News/PointingSystem.Mobs.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralAlarmSystem.cs`](News/WGCathedralAlarmSystem.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralGarrisonComponent.cs`](News/WGCathedralGarrisonComponent.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralGarrisonSystem.Challenge.cs`](News/WGCathedralGarrisonSystem.Challenge.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralGarrisonSystem.cs`](News/WGCathedralGarrisonSystem.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralGarrisonSystem.Errands.cs`](News/WGCathedralGarrisonSystem.Errands.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralGarrisonSystem.Orders.cs`](News/WGCathedralGarrisonSystem.Orders.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralNewsSystem.Conduct.cs`](News/WGCathedralNewsSystem.Conduct.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralNewsSystem.cs`](News/WGCathedralNewsSystem.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralNewsSystem.Hum.cs`](News/WGCathedralNewsSystem.Hum.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralNewsSystem.Talk.cs`](News/WGCathedralNewsSystem.Talk.cs)
- [`Content.Server/_WG/Cathedral/News/WGCathedralNewsSystem.Tell.cs`](News/WGCathedralNewsSystem.Tell.cs)
- [`Content.Server/_WG/Cathedral/News/WGSuspicion.cs`](News/WGSuspicion.cs)
- [`Content.Server/_WG/Cathedral/News/WGVolleySystem.cs`](News/WGVolleySystem.cs)
- [`Content.Server/_WG/Cathedral/News/WGWatcherComponent.cs`](News/WGWatcherComponent.cs)
- [`Content.Server/_WG/Cathedral/People/WGCathedralTimetable.cs`](People/WGCathedralTimetable.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableBuilder.cs`](People/WGTimetableBuilder.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableBuilder.Patrols.cs`](People/WGTimetableBuilder.Patrols.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableBuilder.Ways.cs`](People/WGTimetableBuilder.Ways.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableComponents.cs`](People/WGTimetableComponents.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableSystem.Clock.cs`](People/WGTimetableSystem.Clock.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableSystem.cs`](People/WGTimetableSystem.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableSystem.Talk.cs`](People/WGTimetableSystem.Talk.cs)
- [`Content.Server/_WG/Cathedral/People/WGTimetableSystem.Walk.cs`](People/WGTimetableSystem.Walk.cs)
- [`Content.Server/_WG/Cathedral/Procession/WGCathedralProcessionSystem.cs`](Procession/WGCathedralProcessionSystem.cs)
- [`Content.Server/_WG/Cathedral/Procession/WGCathedralProcessionSystem.Follow.cs`](Procession/WGCathedralProcessionSystem.Follow.cs)
- [`Content.Server/_WG/Cathedral/Procession/WGCathedralProcessionSystem.Lead.cs`](Procession/WGCathedralProcessionSystem.Lead.cs)
- [`Content.Server/_WG/Cathedral/Procession/WGProcessionComponents.cs`](Procession/WGProcessionComponents.cs)
- [`Content.Server/_WG/Cathedral/Procession/WGSultanIconSystem.cs`](Procession/WGSultanIconSystem.cs)
- [`Content.Server/_WG/Cathedral/Relics/WGRelicComponents.cs`](Relics/WGRelicComponents.cs)
- [`Content.Server/_WG/Cathedral/Relics/WGRelicSystem.cs`](Relics/WGRelicSystem.cs)
- [`Content.Server/_WG/Cathedral/Relics/WGRelicSystem.Nail.cs`](Relics/WGRelicSystem.Nail.cs)
- [`Content.Server/_WG/Cathedral/Relics/WGRelicSystem.Powers.cs`](Relics/WGRelicSystem.Powers.cs)
- [`Content.Server/_WG/Cathedral/Relics/WGRelicSystem.Shroud.cs`](Relics/WGRelicSystem.Shroud.cs)
- [`Content.Server/_WG/Cathedral/Relics/WGRelicSystem.Words.cs`](Relics/WGRelicSystem.Words.cs)
- [`Content.Server/_WG/Cathedral/Returned/WGCathedralReturnedSystem.cs`](Returned/WGCathedralReturnedSystem.cs)
- [`Content.Server/_WG/Cathedral/Rooms/WGCathedralFontSystem.cs`](Rooms/WGCathedralFontSystem.cs)
- [`Content.Server/_WG/Cathedral/Rooms/WGCathedralShipLogSystem.cs`](Rooms/WGCathedralShipLogSystem.cs)
- [`Content.Server/_WG/Cathedral/Rooms/WGCathedralVestrySystem.cs`](Rooms/WGCathedralVestrySystem.cs)
- [`Content.Server/_WG/Cathedral/Rooms/WGLostPropertySystem.cs`](Rooms/WGLostPropertySystem.cs)
- [`Content.Server/_WG/Cathedral/Rooms/WGPenitentSystem.cs`](Rooms/WGPenitentSystem.cs)
- [`Content.Server/_WG/Cathedral/Rooms/WGTornDoorwaySystem.cs`](Rooms/WGTornDoorwaySystem.cs)
- [`Content.Server/_WG/Cathedral/ServerDbManager.Cathedral.cs`](ServerDbManager.Cathedral.cs)
- [`Content.Server/_WG/Cathedral/Sight/WGCathedralSightSystem.cs`](Sight/WGCathedralSightSystem.cs)
- [`Content.Server/_WG/Cathedral/Sight/WGSungDoorSystem.cs`](Sight/WGSungDoorSystem.cs)
- [`Content.Server/_WG/Cathedral/Strange/WGCandleFieldSystem.cs`](Strange/WGCandleFieldSystem.cs)
- [`Content.Server/_WG/Cathedral/Strange/WGCathedralCompanySystem.cs`](Strange/WGCathedralCompanySystem.cs)
- [`Content.Server/_WG/Cathedral/Strange/WGLongRoadSystem.cs`](Strange/WGLongRoadSystem.cs)
- [`Content.Server/_WG/Cathedral/Strange/WGMirrorDockSystem.cs`](Strange/WGMirrorDockSystem.cs)
- [`Content.Server/_WG/Cathedral/Strange/WGWellSystem.cs`](Strange/WGWellSystem.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralCommand.cs`](WGCathedralCommand.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralComponents.cs`](WGCathedralComponents.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralSystem.cs`](WGCathedralSystem.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralSystem.Dead.cs`](WGCathedralSystem.Dead.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralSystem.Keystone.cs`](WGCathedralSystem.Keystone.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralSystem.Rites.cs`](WGCathedralSystem.Rites.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralSystem.Toll.cs`](WGCathedralSystem.Toll.cs)
- [`Content.Server/_WG/Cathedral/WGCathedralSystem.Vigil.cs`](WGCathedralSystem.Vigil.cs)
- [`Content.Server/_WG/Cathedral/World/StarSystemMapSystem.Cathedral.cs`](World/StarSystemMapSystem.Cathedral.cs)
- [`Content.Server/_WG/Cathedral/World/WGCathedralOrbitSystem.cs`](World/WGCathedralOrbitSystem.cs)
- [`Content.Server/_WG/Cathedral/World/WGCathedralWarningSystem.cs`](World/WGCathedralWarningSystem.cs)
- [`Content.Server/_WG/Cathedral/World/WGCathedralWorldComponent.cs`](World/WGCathedralWorldComponent.cs)
- [`Content.Server/_WG/Cathedral/World/WGCathedralWorldSystem.cs`](World/WGCathedralWorldSystem.cs)
- [`Content.Server/_WG/Cathedral/World/WGCathedralWorldSystem.Rift.cs`](World/WGCathedralWorldSystem.Rift.cs)
- [`Content.Server/_WG/Cathedral/World/WGCathedralWorldSystem.Rising.cs`](World/WGCathedralWorldSystem.Rising.cs)
- [`Content.Server/_WG/Cathedral/World/WGCathedralWorldSystem.Visitors.cs`](World/WGCathedralWorldSystem.Visitors.cs)

### Shared

- [`Content.Shared/_WG/Cathedral/Choir/WGCathedralPulpit.cs`](../../../Content.Shared/_WG/Cathedral/Choir/WGCathedralPulpit.cs)
- [`Content.Shared/_WG/Cathedral/Faces/WGPortrait.cs`](../../../Content.Shared/_WG/Cathedral/Faces/WGPortrait.cs)
- [`Content.Shared/_WG/Cathedral/Feasts/WGCathedralFeastPrototype.cs`](../../../Content.Shared/_WG/Cathedral/Feasts/WGCathedralFeastPrototype.cs)
- [`Content.Shared/_WG/Cathedral/Feasts/WGFeastComponents.cs`](../../../Content.Shared/_WG/Cathedral/Feasts/WGFeastComponents.cs)
- [`Content.Shared/_WG/Cathedral/Land/WGBreathLightComponent.cs`](../../../Content.Shared/_WG/Cathedral/Land/WGBreathLightComponent.cs)
- [`Content.Shared/_WG/Cathedral/Land/WGCathedralChapelKind.cs`](../../../Content.Shared/_WG/Cathedral/Land/WGCathedralChapelKind.cs)
- [`Content.Shared/_WG/Cathedral/Land/WGCathedralFloorPrototype.cs`](../../../Content.Shared/_WG/Cathedral/Land/WGCathedralFloorPrototype.cs)
- [`Content.Shared/_WG/Cathedral/Land/WGCathedralLayerComponent.cs`](../../../Content.Shared/_WG/Cathedral/Land/WGCathedralLayerComponent.cs)
- [`Content.Shared/_WG/Cathedral/Land/WGChapelPart.cs`](../../../Content.Shared/_WG/Cathedral/Land/WGChapelPart.cs)
- [`Content.Shared/_WG/Cathedral/Land/WGCryptVoices.cs`](../../../Content.Shared/_WG/Cathedral/Land/WGCryptVoices.cs)
- [`Content.Shared/_WG/Cathedral/Land/WGStanding.cs`](../../../Content.Shared/_WG/Cathedral/Land/WGStanding.cs)
- [`Content.Shared/_WG/Cathedral/Laws/WGAgreedLightComponent.cs`](../../../Content.Shared/_WG/Cathedral/Laws/WGAgreedLightComponent.cs)
- [`Content.Shared/_WG/Cathedral/Laws/WGAshJumpEvent.cs`](../../../Content.Shared/_WG/Cathedral/Laws/WGAshJumpEvent.cs)
- [`Content.Shared/_WG/Cathedral/Laws/WGCathedralBreath.cs`](../../../Content.Shared/_WG/Cathedral/Laws/WGCathedralBreath.cs)
- [`Content.Shared/_WG/Cathedral/Laws/WGCathedralChanceSystem.cs`](../../../Content.Shared/_WG/Cathedral/Laws/WGCathedralChanceSystem.cs)
- [`Content.Shared/_WG/Cathedral/Laws/WGCathedralPlaceComponent.cs`](../../../Content.Shared/_WG/Cathedral/Laws/WGCathedralPlaceComponent.cs)
- [`Content.Shared/_WG/Cathedral/Laws/WGCathedralSong.cs`](../../../Content.Shared/_WG/Cathedral/Laws/WGCathedralSong.cs)
- [`Content.Shared/_WG/Cathedral/Laws/WGVolley.cs`](../../../Content.Shared/_WG/Cathedral/Laws/WGVolley.cs)
- [`Content.Shared/_WG/Cathedral/Nave/WGCathedralCongregantComponent.cs`](../../../Content.Shared/_WG/Cathedral/Nave/WGCathedralCongregantComponent.cs)
- [`Content.Shared/_WG/Cathedral/Nave/WGCathedralNave.cs`](../../../Content.Shared/_WG/Cathedral/Nave/WGCathedralNave.cs)
- [`Content.Shared/_WG/Cathedral/Nave/WGNaveVisitorComponent.cs`](../../../Content.Shared/_WG/Cathedral/Nave/WGNaveVisitorComponent.cs)
- [`Content.Shared/_WG/Cathedral/Nave/WGPewLiftDoAfterEvent.cs`](../../../Content.Shared/_WG/Cathedral/Nave/WGPewLiftDoAfterEvent.cs)
- [`Content.Shared/_WG/Cathedral/Nave/WGPrecentorComponent.cs`](../../../Content.Shared/_WG/Cathedral/Nave/WGPrecentorComponent.cs)
- [`Content.Shared/_WG/Cathedral/People/WGPilgrimComponent.cs`](../../../Content.Shared/_WG/Cathedral/People/WGPilgrimComponent.cs)
- [`Content.Shared/_WG/Cathedral/People/WGPilgrimSystem.cs`](../../../Content.Shared/_WG/Cathedral/People/WGPilgrimSystem.cs)
- [`Content.Shared/_WG/Cathedral/People/WGTimetableLine.cs`](../../../Content.Shared/_WG/Cathedral/People/WGTimetableLine.cs)
- [`Content.Shared/_WG/Cathedral/Procession/WGSultanIconComponent.cs`](../../../Content.Shared/_WG/Cathedral/Procession/WGSultanIconComponent.cs)
- [`Content.Shared/_WG/Cathedral/Relics/NpcFactionSystem.Relics.cs`](../../../Content.Shared/_WG/Cathedral/Relics/NpcFactionSystem.Relics.cs)
- [`Content.Shared/_WG/Cathedral/Relics/WGRelicDoAfterEvents.cs`](../../../Content.Shared/_WG/Cathedral/Relics/WGRelicDoAfterEvents.cs)
- [`Content.Shared/_WG/Cathedral/Returned/WGCathedralReturn.cs`](../../../Content.Shared/_WG/Cathedral/Returned/WGCathedralReturn.cs)
- [`Content.Shared/_WG/Cathedral/Returned/WGKeepsTimeSystem.cs`](../../../Content.Shared/_WG/Cathedral/Returned/WGKeepsTimeSystem.cs)
- [`Content.Shared/_WG/Cathedral/Rooms/WGNamelessComponent.cs`](../../../Content.Shared/_WG/Cathedral/Rooms/WGNamelessComponent.cs)
- [`Content.Shared/_WG/Cathedral/Sight/WGCathedralSight.cs`](../../../Content.Shared/_WG/Cathedral/Sight/WGCathedralSight.cs)
- [`Content.Shared/_WG/Cathedral/Sight/WGShutEyesComponent.cs`](../../../Content.Shared/_WG/Cathedral/Sight/WGShutEyesComponent.cs)
- [`Content.Shared/_WG/Cathedral/Sight/WGSungDoor.cs`](../../../Content.Shared/_WG/Cathedral/Sight/WGSungDoor.cs)
- [`Content.Shared/_WG/Cathedral/Sight/WGTwofoldComponent.cs`](../../../Content.Shared/_WG/Cathedral/Sight/WGTwofoldComponent.cs)
- [`Content.Shared/_WG/Cathedral/Strange/WGCathedralCompanyComponent.cs`](../../../Content.Shared/_WG/Cathedral/Strange/WGCathedralCompanyComponent.cs)
- [`Content.Shared/_WG/Cathedral/Strange/WGLivingCandleComponent.cs`](../../../Content.Shared/_WG/Cathedral/Strange/WGLivingCandleComponent.cs)
- [`Content.Shared/_WG/Cathedral/Strange/WGLongRoad.cs`](../../../Content.Shared/_WG/Cathedral/Strange/WGLongRoad.cs)
- [`Content.Shared/_WG/Cathedral/Strange/WGWellEvents.cs`](../../../Content.Shared/_WG/Cathedral/Strange/WGWellEvents.cs)
- [`Content.Shared/_WG/Cathedral/WGCathedralPrototype.cs`](../../../Content.Shared/_WG/Cathedral/WGCathedralPrototype.cs)
- [`Content.Shared/_WG/Cathedral/WGWallOfNames.cs`](../../../Content.Shared/_WG/Cathedral/WGWallOfNames.cs)
- [`Content.Shared/_WG/Cathedral/World/SharedStarSystemMapSystem.Cathedral.cs`](../../../Content.Shared/_WG/Cathedral/World/SharedStarSystemMapSystem.Cathedral.cs)
- [`Content.Shared/_WG/Cathedral/World/WGCathedralClock.cs`](../../../Content.Shared/_WG/Cathedral/World/WGCathedralClock.cs)
- [`Content.Shared/_WG/Cathedral/World/WGCathedralOrbit.cs`](../../../Content.Shared/_WG/Cathedral/World/WGCathedralOrbit.cs)
- [`Content.Shared/_WG/Cathedral/World/WGCathedralOrbitComponent.cs`](../../../Content.Shared/_WG/Cathedral/World/WGCathedralOrbitComponent.cs)
- [`Content.Shared/_WG/Cathedral/World/WGCathedralPlacement.cs`](../../../Content.Shared/_WG/Cathedral/World/WGCathedralPlacement.cs)
- [`Content.Shared/_WG/Cathedral/World/WGCathedralTollEvent.cs`](../../../Content.Shared/_WG/Cathedral/World/WGCathedralTollEvent.cs)
- [`Content.Shared/_WG/Cathedral/World/WGExtraPlanet.cs`](../../../Content.Shared/_WG/Cathedral/World/WGExtraPlanet.cs)

### Client

- [`Content.Client/_WG/Cathedral/Choir/WGCathedralPulpitWindow.cs`](../../../Content.Client/_WG/Cathedral/Choir/WGCathedralPulpitWindow.cs)
- [`Content.Client/_WG/Cathedral/Choir/WGChapterTableWindow.cs`](../../../Content.Client/_WG/Cathedral/Choir/WGChapterTableWindow.cs)
- [`Content.Client/_WG/Cathedral/Choir/WGChoirWindows.cs`](../../../Content.Client/_WG/Cathedral/Choir/WGChoirWindows.cs)
- [`Content.Client/_WG/Cathedral/Faces/WGPortraitBoundUserInterface.cs`](../../../Content.Client/_WG/Cathedral/Faces/WGPortraitBoundUserInterface.cs)
- [`Content.Client/_WG/Cathedral/Feasts/WGCathedralFeastSystem.cs`](../../../Content.Client/_WG/Cathedral/Feasts/WGCathedralFeastSystem.cs)
- [`Content.Client/_WG/Cathedral/Land/WGCryptShelfSystem.cs`](../../../Content.Client/_WG/Cathedral/Land/WGCryptShelfSystem.cs)
- [`Content.Client/_WG/Cathedral/Land/WGCryptVoicesOverlay.cs`](../../../Content.Client/_WG/Cathedral/Land/WGCryptVoicesOverlay.cs)
- [`Content.Client/_WG/Cathedral/Land/WGCryptVoicesSystem.cs`](../../../Content.Client/_WG/Cathedral/Land/WGCryptVoicesSystem.cs)
- [`Content.Client/_WG/Cathedral/Laws/WGAgreedLightSystem.cs`](../../../Content.Client/_WG/Cathedral/Laws/WGAgreedLightSystem.cs)
- [`Content.Client/_WG/Cathedral/Laws/WGCathedralAshSystem.cs`](../../../Content.Client/_WG/Cathedral/Laws/WGCathedralAshSystem.cs)
- [`Content.Client/_WG/Cathedral/Laws/WGCathedralBreathSystem.cs`](../../../Content.Client/_WG/Cathedral/Laws/WGCathedralBreathSystem.cs)
- [`Content.Client/_WG/Cathedral/Laws/WGCathedralOverlays.cs`](../../../Content.Client/_WG/Cathedral/Laws/WGCathedralOverlays.cs)
- [`Content.Client/_WG/Cathedral/Laws/WGCathedralSongSystem.cs`](../../../Content.Client/_WG/Cathedral/Laws/WGCathedralSongSystem.cs)
- [`Content.Client/_WG/Cathedral/Laws/WGCathedralStoneSoundSystem.cs`](../../../Content.Client/_WG/Cathedral/Laws/WGCathedralStoneSoundSystem.cs)
- [`Content.Client/_WG/Cathedral/Nave/WGCathedralNaveSystem.cs`](../../../Content.Client/_WG/Cathedral/Nave/WGCathedralNaveSystem.cs)
- [`Content.Client/_WG/Cathedral/People/WGPilgrimStepsSystem.cs`](../../../Content.Client/_WG/Cathedral/People/WGPilgrimStepsSystem.cs)
- [`Content.Client/_WG/Cathedral/People/WGPilgrimVisualsSystem.cs`](../../../Content.Client/_WG/Cathedral/People/WGPilgrimVisualsSystem.cs)
- [`Content.Client/_WG/Cathedral/Procession/WGCathedralHymnSystem.cs`](../../../Content.Client/_WG/Cathedral/Procession/WGCathedralHymnSystem.cs)
- [`Content.Client/_WG/Cathedral/Returned/WGCathedralReturnSystem.cs`](../../../Content.Client/_WG/Cathedral/Returned/WGCathedralReturnSystem.cs)
- [`Content.Client/_WG/Cathedral/Returned/WGCathedralReturnWindow.xaml`](../../../Content.Client/_WG/Cathedral/Returned/WGCathedralReturnWindow.xaml)
- [`Content.Client/_WG/Cathedral/Returned/WGCathedralReturnWindow.xaml.cs`](../../../Content.Client/_WG/Cathedral/Returned/WGCathedralReturnWindow.xaml.cs)
- [`Content.Client/_WG/Cathedral/Rooms/WGNamelessIconsSystem.cs`](../../../Content.Client/_WG/Cathedral/Rooms/WGNamelessIconsSystem.cs)
- [`Content.Client/_WG/Cathedral/Sight/WGCathedralCloseOverlay.cs`](../../../Content.Client/_WG/Cathedral/Sight/WGCathedralCloseOverlay.cs)
- [`Content.Client/_WG/Cathedral/Sight/WGCathedralSightSystem.cs`](../../../Content.Client/_WG/Cathedral/Sight/WGCathedralSightSystem.cs)
- [`Content.Client/_WG/Cathedral/Sight/WGCathedralSungOverlay.cs`](../../../Content.Client/_WG/Cathedral/Sight/WGCathedralSungOverlay.cs)
- [`Content.Client/_WG/Cathedral/Sight/WGTwofoldSystem.cs`](../../../Content.Client/_WG/Cathedral/Sight/WGTwofoldSystem.cs)
- [`Content.Client/_WG/Cathedral/Strange/WGCathedralCompanySystem.cs`](../../../Content.Client/_WG/Cathedral/Strange/WGCathedralCompanySystem.cs)
- [`Content.Client/_WG/Cathedral/Strange/WGLivingCandleSystem.cs`](../../../Content.Client/_WG/Cathedral/Strange/WGLivingCandleSystem.cs)
- [`Content.Client/_WG/Cathedral/WGWallOfNamesBoundUserInterface.cs`](../../../Content.Client/_WG/Cathedral/WGWallOfNamesBoundUserInterface.cs)
- [`Content.Client/_WG/Cathedral/WGWallOfNamesWindow.cs`](../../../Content.Client/_WG/Cathedral/WGWallOfNamesWindow.cs)
- [`Content.Client/_WG/Cathedral/World/WGCathedralFarOverlay.cs`](../../../Content.Client/_WG/Cathedral/World/WGCathedralFarOverlay.cs)
- [`Content.Client/_WG/Cathedral/World/WGCathedralOrbitSystem.cs`](../../../Content.Client/_WG/Cathedral/World/WGCathedralOrbitSystem.cs)
- [`Content.Client/_WG/Cathedral/World/WGCathedralTollSystem.cs`](../../../Content.Client/_WG/Cathedral/World/WGCathedralTollSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralChapelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralChapelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralChoirTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralChoirTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralContractTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralContractTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralCryptsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralCryptsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralFeastTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralFeastTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralKeystoneTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralKeystoneTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralLawsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralLawsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralMemoryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralMemoryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralNewsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralNewsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralPewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralPewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralPrecentorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralPrecentorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralProcessionTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralProcessionTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRelicTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRelicTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralReturnedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralReturnedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRiftTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRiftTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRisingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRisingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRoomsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralRoomsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralSightTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralSightTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralStrangeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralStrangeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralSystemsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralSystemsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralTestGround.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralTestGround.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralTimetableTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralTimetableTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralVigilTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralVigilTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Cathedral/CathedralWorldTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Cathedral/CathedralWorldTest.cs)

### Unit tests

- [`Content.Tests/_WG/Cathedral/WGCathedralAgreementTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralAgreementTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralBreathTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralBreathTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralFeastTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralFeastTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralMemoryTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralMemoryTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralNaveTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralNaveTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralOrbitTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralOrbitTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralPlannerTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralPlannerTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralRisingTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralRisingTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralSightTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralSightTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralStrangeTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralStrangeTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCathedralTimetableTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCathedralTimetableTest.cs)
- [`Content.Tests/_WG/Cathedral/WGCryptVoicesTest.cs`](../../../Content.Tests/_WG/Cathedral/WGCryptVoicesTest.cs)
- [`Content.Tests/_WG/Cathedral/WGSuspicionTest.cs`](../../../Content.Tests/_WG/Cathedral/WGSuspicionTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Cathedral/beadles.yml`](../../../Resources/Prototypes/_WG/Cathedral/beadles.yml)
- [`Resources/Prototypes/_WG/Cathedral/cathedral.yml`](../../../Resources/Prototypes/_WG/Cathedral/cathedral.yml)
- [`Resources/Prototypes/_WG/Cathedral/crypts.yml`](../../../Resources/Prototypes/_WG/Cathedral/crypts.yml)
- [`Resources/Prototypes/_WG/Cathedral/entities.yml`](../../../Resources/Prototypes/_WG/Cathedral/entities.yml)
- [`Resources/Prototypes/_WG/Cathedral/faces.yml`](../../../Resources/Prototypes/_WG/Cathedral/faces.yml)
- [`Resources/Prototypes/_WG/Cathedral/feasts.yml`](../../../Resources/Prototypes/_WG/Cathedral/feasts.yml)
- [`Resources/Prototypes/_WG/Cathedral/guidebook.yml`](../../../Resources/Prototypes/_WG/Cathedral/guidebook.yml)
- [`Resources/Prototypes/_WG/Cathedral/laws.yml`](../../../Resources/Prototypes/_WG/Cathedral/laws.yml)
- [`Resources/Prototypes/_WG/Cathedral/nave.yml`](../../../Resources/Prototypes/_WG/Cathedral/nave.yml)
- [`Resources/Prototypes/_WG/Cathedral/people.yml`](../../../Resources/Prototypes/_WG/Cathedral/people.yml)
- [`Resources/Prototypes/_WG/Cathedral/procession.yml`](../../../Resources/Prototypes/_WG/Cathedral/procession.yml)
- [`Resources/Prototypes/_WG/Cathedral/relics.yml`](../../../Resources/Prototypes/_WG/Cathedral/relics.yml)
- [`Resources/Prototypes/_WG/Cathedral/rites.yml`](../../../Resources/Prototypes/_WG/Cathedral/rites.yml)
- [`Resources/Prototypes/_WG/Cathedral/rooms.yml`](../../../Resources/Prototypes/_WG/Cathedral/rooms.yml)
- [`Resources/Prototypes/_WG/Cathedral/shaders.yml`](../../../Resources/Prototypes/_WG/Cathedral/shaders.yml)
- [`Resources/Prototypes/_WG/Cathedral/strange.yml`](../../../Resources/Prototypes/_WG/Cathedral/strange.yml)
- [`Resources/Prototypes/_WG/Cathedral/sung.yml`](../../../Resources/Prototypes/_WG/Cathedral/sung.yml)
- [`Resources/Prototypes/_WG/Cathedral/tiles.yml`](../../../Resources/Prototypes/_WG/Cathedral/tiles.yml)
- [`Resources/Prototypes/_WG/Cathedral/World/building.yml`](../../../Resources/Prototypes/_WG/Cathedral/World/building.yml)
- [`Resources/Prototypes/_WG/Cathedral/World/floors.yml`](../../../Resources/Prototypes/_WG/Cathedral/World/floors.yml)
- [`Resources/Prototypes/_WG/Cathedral/World/land.yml`](../../../Resources/Prototypes/_WG/Cathedral/World/land.yml)
- [`Resources/Prototypes/_WG/Cathedral/World/tiles.yml`](../../../Resources/Prototypes/_WG/Cathedral/World/tiles.yml)
- [`Resources/Prototypes/_WG/Cathedral/World/world.yml`](../../../Resources/Prototypes/_WG/Cathedral/World/world.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Cathedral/building.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/building.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/cathedral.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/cathedral.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/chapels.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/chapels.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/choir.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/choir.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/crypts.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/crypts.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/faces.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/faces.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/feasts.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/feasts.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/land.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/land.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/laws.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/laws.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/nave.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/nave.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/news.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/news.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/procession.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/procession.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/relics.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/relics.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/returned.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/returned.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/rooms.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/rooms.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/sight.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/sight.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/strange.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/strange.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/voices.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/voices.ftl)
- [`Resources/Locale/en-US/_WG/Cathedral/world.ftl`](../../../Resources/Locale/en-US/_WG/Cathedral/world.ftl)

### Textures

- [`Resources/Textures/_WG/Cathedral/Clothing/eyes_open.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/eyes_open.rsi/)
- [`Resources/Textures/_WG/Cathedral/Clothing/feast.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/feast.rsi/)
- [`Resources/Textures/_WG/Cathedral/Clothing/hood_ash.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/hood_ash.rsi/)
- [`Resources/Textures/_WG/Cathedral/Clothing/hood_clay.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/hood_clay.rsi/)
- [`Resources/Textures/_WG/Cathedral/Clothing/hood_peat.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/hood_peat.rsi/)
- [`Resources/Textures/_WG/Cathedral/Clothing/robe_ash.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/robe_ash.rsi/)
- [`Resources/Textures/_WG/Cathedral/Clothing/robe_clay.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/robe_clay.rsi/)
- [`Resources/Textures/_WG/Cathedral/Clothing/robe_peat.rsi/`](../../../Resources/Textures/_WG/Cathedral/Clothing/robe_peat.rsi/)
- [`Resources/Textures/_WG/Cathedral/Decor/hanging.rsi/`](../../../Resources/Textures/_WG/Cathedral/Decor/hanging.rsi/)
- [`Resources/Textures/_WG/Cathedral/Decor/hanging_ship.rsi/`](../../../Resources/Textures/_WG/Cathedral/Decor/hanging_ship.rsi/)
- [`Resources/Textures/_WG/Cathedral/Decor/name_plaque.rsi/`](../../../Resources/Textures/_WG/Cathedral/Decor/name_plaque.rsi/)
- [`Resources/Textures/_WG/Cathedral/Decor/organs.rsi/`](../../../Resources/Textures/_WG/Cathedral/Decor/organs.rsi/)
- [`Resources/Textures/_WG/Cathedral/Decor/wall_face.rsi/`](../../../Resources/Textures/_WG/Cathedral/Decor/wall_face.rsi/)
- [`Resources/Textures/_WG/Cathedral/Decor/wall_hangings.rsi/`](../../../Resources/Textures/_WG/Cathedral/Decor/wall_hangings.rsi/)
- [`Resources/Textures/_WG/Cathedral/Doors/bar_door.rsi/`](../../../Resources/Textures/_WG/Cathedral/Doors/bar_door.rsi/)
- [`Resources/Textures/_WG/Cathedral/Doors/great_door_north.rsi/`](../../../Resources/Textures/_WG/Cathedral/Doors/great_door_north.rsi/)
- [`Resources/Textures/_WG/Cathedral/Doors/great_door_south.rsi/`](../../../Resources/Textures/_WG/Cathedral/Doors/great_door_south.rsi/)
- [`Resources/Textures/_WG/Cathedral/Doors/heavy_door.rsi/`](../../../Resources/Textures/_WG/Cathedral/Doors/heavy_door.rsi/)
- [`Resources/Textures/_WG/Cathedral/Doors/portcullis.rsi/`](../../../Resources/Textures/_WG/Cathedral/Doors/portcullis.rsi/)
- [`Resources/Textures/_WG/Cathedral/Doors/stone_door.rsi/`](../../../Resources/Textures/_WG/Cathedral/Doors/stone_door.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/altar.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/altar.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/bench.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/bench.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/chart.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/chart.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/clock.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/clock.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/fittings.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/fittings.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/globe.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/globe.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/pew.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/pew.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/seat.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/seat.rsi/)
- [`Resources/Textures/_WG/Cathedral/Furniture/tomb.rsi/`](../../../Resources/Textures/_WG/Cathedral/Furniture/tomb.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/ash_tree.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/ash_tree.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/brush.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/brush.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/dead_tree.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/dead_tree.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/gate.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/gate.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/headstone.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/headstone.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/hedge.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/hedge.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/log.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/log.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/shelf.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/shelf.rsi/)
- [`Resources/Textures/_WG/Cathedral/Land/well.rsi/`](../../../Resources/Textures/_WG/Cathedral/Land/well.rsi/)
- [`Resources/Textures/_WG/Cathedral/Lighting/attributions.yml`](../../../Resources/Textures/_WG/Cathedral/Lighting/attributions.yml)
- [`Resources/Textures/_WG/Cathedral/Lighting/chandelier.rsi/`](../../../Resources/Textures/_WG/Cathedral/Lighting/chandelier.rsi/)
- [`Resources/Textures/_WG/Cathedral/Lighting/hand_mask.png`](../../../Resources/Textures/_WG/Cathedral/Lighting/hand_mask.png)
- [`Resources/Textures/_WG/Cathedral/Lighting/living_candle.rsi/`](../../../Resources/Textures/_WG/Cathedral/Lighting/living_candle.rsi/)
- [`Resources/Textures/_WG/Cathedral/Lighting/skull_torch.rsi/`](../../../Resources/Textures/_WG/Cathedral/Lighting/skull_torch.rsi/)
- [`Resources/Textures/_WG/Cathedral/Mobs/precentor.rsi/`](../../../Resources/Textures/_WG/Cathedral/Mobs/precentor.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/keystone.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/keystone.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/portrait.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/portrait.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/recorder.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/recorder.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/relics.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/relics.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/scaffold.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/scaffold.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/sultan_icon.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/sultan_icon.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/sultan_icon_held.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/sultan_icon_held.rsi/)
- [`Resources/Textures/_WG/Cathedral/Objects/way.rsi/`](../../../Resources/Textures/_WG/Cathedral/Objects/way.rsi/)
- [`Resources/Textures/_WG/Cathedral/Shaders/cathedral_world.swsl`](../../../Resources/Textures/_WG/Cathedral/Shaders/cathedral_world.swsl)
- [`Resources/Textures/_WG/Cathedral/Shaders/kneel.swsl`](../../../Resources/Textures/_WG/Cathedral/Shaders/kneel.swsl)
- [`Resources/Textures/_WG/Cathedral/Statues/gargoyle.rsi/`](../../../Resources/Textures/_WG/Cathedral/Statues/gargoyle.rsi/)
- [`Resources/Textures/_WG/Cathedral/Statues/knight.rsi/`](../../../Resources/Textures/_WG/Cathedral/Statues/knight.rsi/)
- [`Resources/Textures/_WG/Cathedral/Structures/bell.rsi/`](../../../Resources/Textures/_WG/Cathedral/Structures/bell.rsi/)
- [`Resources/Textures/_WG/Cathedral/Structures/singing_pipe.rsi/`](../../../Resources/Textures/_WG/Cathedral/Structures/singing_pipe.rsi/)
- [`Resources/Textures/_WG/Cathedral/Sung/crops.rsi/`](../../../Resources/Textures/_WG/Cathedral/Sung/crops.rsi/)
- [`Resources/Textures/_WG/Cathedral/Sung/flowers.rsi/`](../../../Resources/Textures/_WG/Cathedral/Sung/flowers.rsi/)
- [`Resources/Textures/_WG/Cathedral/Sung/pewfolk.rsi/`](../../../Resources/Textures/_WG/Cathedral/Sung/pewfolk.rsi/)
- [`Resources/Textures/_WG/Cathedral/Sung/sitters.rsi/`](../../../Resources/Textures/_WG/Cathedral/Sung/sitters.rsi/)
- [`Resources/Textures/_WG/Cathedral/Sung/sky_lantern.rsi/`](../../../Resources/Textures/_WG/Cathedral/Sung/sky_lantern.rsi/)
- [`Resources/Textures/_WG/Cathedral/Sung/standing.rsi/`](../../../Resources/Textures/_WG/Cathedral/Sung/standing.rsi/)
- [`Resources/Textures/_WG/Cathedral/Tiles/ash.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/ash.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/attributions.yml`](../../../Resources/Textures/_WG/Cathedral/Tiles/attributions.yml)
- [`Resources/Textures/_WG/Cathedral/Tiles/brick.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/brick.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/candles.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/candles.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/close.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/close.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/close_edge.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/close_edge.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/grass.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/grass.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/grass_edge.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/grass_edge.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/grave.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/grave.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/grave_open.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/grave_open.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/hex.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/hex.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/marble.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/marble.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/masonic.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/masonic.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/mirror.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/mirror.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/ornate.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/ornate.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/path.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/path.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/path_edge.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/path_edge.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/red_stone.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/red_stone.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/road.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/road.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/road_edge.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/road_edge.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/runner_centre.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/runner_centre.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/runner_north.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/runner_north.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/runner_south.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/runner_south.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/yard.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/yard.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/yard_edge.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/yard_edge.png)
- [`Resources/Textures/_WG/Cathedral/Tiles/yard_grave.png`](../../../Resources/Textures/_WG/Cathedral/Tiles/yard_grave.png)
- [`Resources/Textures/_WG/Cathedral/Weapons/stave.rsi/`](../../../Resources/Textures/_WG/Cathedral/Weapons/stave.rsi/)

### Audio

- [`Resources/Audio/_WG/Cathedral/attributions.yml`](../../../Resources/Audio/_WG/Cathedral/attributions.yml)
- [`Resources/Audio/_WG/Cathedral/hymn.ogg`](../../../Resources/Audio/_WG/Cathedral/hymn.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/close.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/close.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/alto.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/alto.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/bass.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/bass.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/organ.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/organ.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/profondo.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/profondo.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/road.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/road.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/soprano.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/soprano.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/tenor.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/tenor.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/first/wrath.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/first/wrath.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/alto.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/alto.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/bass.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/bass.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/organ.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/organ.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/profondo.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/profondo.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/road.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/road.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/soprano.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/soprano.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/tenor.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/tenor.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/second/wrath.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/second/wrath.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/alto.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/alto.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/bass.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/bass.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/organ.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/organ.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/profondo.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/profondo.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/road.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/road.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/soprano.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/soprano.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/tenor.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/tenor.ogg)
- [`Resources/Audio/_WG/Cathedral/Office/third/wrath.ogg`](../../../Resources/Audio/_WG/Cathedral/Office/third/wrath.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/alarm_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/alarm_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/alarm_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/alarm_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/alarm_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/alarm_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/close.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/close.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/creak_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/creak_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/creak_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/creak_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/creak_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/creak_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_4.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_4.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_5.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_5.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_6.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_6.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_7.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_7.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/file_8.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/file_8.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_4.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_4.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_5.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_5.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_6.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_6.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_7.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_7.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/foot_8.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/foot_8.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/knell.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/knell.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/lantern.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/lantern.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/larks.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/larks.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/murmur_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/murmur_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/murmur_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/murmur_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/murmur_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/murmur_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/part_bier.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/part_bier.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/part_bolt.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/part_bolt.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/part_chain.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/part_chain.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/part_cradle.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/part_cradle.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/part_gate.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/part_gate.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/part_pipe.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/part_pipe.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/relic.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/relic.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/relic_hand.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/relic_hand.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/relic_nail.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/relic_nail.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/relic_reed.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/relic_reed.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/relic_ring.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/relic_ring.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/relic_tongue.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/relic_tongue.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/relic_whistle.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/relic_whistle.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/sinks.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/sinks.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_down_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_down_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_down_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_down_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_down_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_down_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_down_4.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_down_4.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_down_5.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_down_5.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_down_6.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_down_6.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_up_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_up_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_up_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_up_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_up_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_up_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_up_4.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_up_4.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_up_5.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_up_5.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stone_up_6.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stone_up_6.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/stroke.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/stroke.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/tap_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/tap_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/tap_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/tap_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/tap_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/tap_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/toll.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/toll.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/walks_1.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/walks_1.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/walks_2.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/walks_2.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/walks_3.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/walks_3.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/walks_4.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/walks_4.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/well_down.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/well_down.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/well_up.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/well_up.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/wind_in.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/wind_in.ogg)
- [`Resources/Audio/_WG/Cathedral/Shard/wind_out.ogg`](../../../Resources/Audio/_WG/Cathedral/Shard/wind_out.ogg)

### Guidebook

- [`Resources/ServerInfo/_WG/Cathedral/Shard.md`](../../../Resources/ServerInfo/_WG/Cathedral/Shard.md)

### Docs

- [`Docs/_WG/Cathedral/Brought.md`](../../../Docs/_WG/Cathedral/Brought.md)
- [`Docs/_WG/Cathedral/Chapels.md`](../../../Docs/_WG/Cathedral/Chapels.md)
- [`Docs/_WG/Cathedral/Choir.md`](../../../Docs/_WG/Cathedral/Choir.md)
- [`Docs/_WG/Cathedral/Church.md`](../../../Docs/_WG/Cathedral/Church.md)
- [`Docs/_WG/Cathedral/Contracts.md`](../../../Docs/_WG/Cathedral/Contracts.md)
- [`Docs/_WG/Cathedral/Crypts.md`](../../../Docs/_WG/Cathedral/Crypts.md)
- [`Docs/_WG/Cathedral/DESIGN.md`](../../../Docs/_WG/Cathedral/DESIGN.md)
- [`Docs/_WG/Cathedral/Faces.md`](../../../Docs/_WG/Cathedral/Faces.md)
- [`Docs/_WG/Cathedral/Feasts.md`](../../../Docs/_WG/Cathedral/Feasts.md)
- [`Docs/_WG/Cathedral/Floors.md`](../../../Docs/_WG/Cathedral/Floors.md)
- [`Docs/_WG/Cathedral/Land.md`](../../../Docs/_WG/Cathedral/Land.md)
- [`Docs/_WG/Cathedral/Laws.md`](../../../Docs/_WG/Cathedral/Laws.md)
- [`Docs/_WG/Cathedral/Look.md`](../../../Docs/_WG/Cathedral/Look.md)
- [`Docs/_WG/Cathedral/Memory.md`](../../../Docs/_WG/Cathedral/Memory.md)
- [`Docs/_WG/Cathedral/News.md`](../../../Docs/_WG/Cathedral/News.md)
- [`Docs/_WG/Cathedral/Orbit.md`](../../../Docs/_WG/Cathedral/Orbit.md)
- [`Docs/_WG/Cathedral/People.md`](../../../Docs/_WG/Cathedral/People.md)
- [`Docs/_WG/Cathedral/Pews.md`](../../../Docs/_WG/Cathedral/Pews.md)
- [`Docs/_WG/Cathedral/Plan.md`](../../../Docs/_WG/Cathedral/Plan.md)
- [`Docs/_WG/Cathedral/Procession.md`](../../../Docs/_WG/Cathedral/Procession.md)
- [`Docs/_WG/Cathedral/Relics.md`](../../../Docs/_WG/Cathedral/Relics.md)
- [`Docs/_WG/Cathedral/Returned.md`](../../../Docs/_WG/Cathedral/Returned.md)
- [`Docs/_WG/Cathedral/Rift.md`](../../../Docs/_WG/Cathedral/Rift.md)
- [`Docs/_WG/Cathedral/Rising.md`](../../../Docs/_WG/Cathedral/Rising.md)
- [`Docs/_WG/Cathedral/Rooms.md`](../../../Docs/_WG/Cathedral/Rooms.md)
- [`Docs/_WG/Cathedral/Sight.md`](../../../Docs/_WG/Cathedral/Sight.md)
- [`Docs/_WG/Cathedral/Sound.md`](../../../Docs/_WG/Cathedral/Sound.md)
- [`Docs/_WG/Cathedral/Steeple.md`](../../../Docs/_WG/Cathedral/Steeple.md)
- [`Docs/_WG/Cathedral/Strange.md`](../../../Docs/_WG/Cathedral/Strange.md)
- [`Docs/_WG/Cathedral/Visit.md`](../../../Docs/_WG/Cathedral/Visit.md)
- [`Docs/_WG/Cathedral/Voices.md`](../../../Docs/_WG/Cathedral/Voices.md)
- [`Docs/_WG/Cathedral/World.md`](../../../Docs/_WG/Cathedral/World.md)

## Non-modular edits

- [`Content.Client/_FarHorizons/StarSystem/PlanetOverlay.cs`](../../../Content.Client/_FarHorizons/StarSystem/PlanetOverlay.cs)
  - the Shard's disc shows its state, live
  - the planet is named here to feed its shader
  - it does nothing for any other world
- [`Content.Client/_FarHorizons/StarSystem/StarSystemMapSystem.cs`](../../../Content.Client/_FarHorizons/StarSystem/StarSystemMapSystem.cs): with the planets added mid-round
- [`Content.Client/GPS/UI/HandheldGpsStatusControl.cs`](../../../Content.Client/GPS/UI/HandheldGpsStatusControl.cs): on the Shard it has no minus sign, so two places straight across from each other read the same
- [`Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml`](../../../Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml): coming back on the Shard, shown only when it has room
- [`Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs`](../../../Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs): the time left until there is a way back on the Shard
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - the Wall of Names
  - what the Shard remembers of a round
  - the Wall of Names, every player character who has died, one row per round
  - one thing the Shard remembers of a round, such as a chapel that was broken
- [`Content.Server/_Corvax/Respawn/RespawnSystem.cs`](../../_Corvax/Respawn/RespawnSystem.cs)
  - a life as a pilgrim on the Shard fills the wait and never adds to it
  - as above
- [`Content.Server/Medical/Stethoscope/StethoscopeSystem.cs`](../../Medical/Stethoscope/StethoscopeSystem.cs): everyone who belongs to the Shard has the one pulse
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs)
  - the words as they were said, since a radio on the Shard changes them below
  - broadcast as well, for the Shard's organ
  - what was added, or nobody could say it again
- [`Content.Shared/_FarHorizons/StarSystem/StarSystemMapComponent.cs`](../../../Content.Shared/_FarHorizons/StarSystem/StarSystemMapComponent.cs): planets put on the map mid-round
- [`Content.Shared/Dice/SharedDiceSystem.cs`](../../../Content.Shared/Dice/SharedDiceSystem.cs): on the Shard a die counts instead of falling

<!-- WOLFGATE-GENERATED END -->

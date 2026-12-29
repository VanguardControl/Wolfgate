# Lantern Post instruments

Use the watch console for the navigation radar. **Chart Table** opens a second instrument in the same case. A freestanding two-tile chart table has no scanner. Its placement point is the southwest corner in the default orientation. Both desks offer **Sector**, which opens the standard public map or brings it to the front. Neither can fly a ship.

The radar face is an optional drawing layer within ShuttleNavControl. Normal detection, obfuscation, range limits, waypoints and blips still come from the game. **TOOLS** reveals the scanner's extra buttons and coordinate display. The sweep is cosmetic. The stick and ball drag to pan and pick. Tap the stick to centre or tap the ball to mark a fix. Ring spacing uses the radar transform. The reference design's 12 km readout is an example.

The blue chart shows public landmarks and the position of the instrument. A click selects a point. **ADD LEG** and **UNDO** edit a local route of up to 16 legs, and nothing else. The plot is a local planning aid: closing the instrument clears the route and the fixes.

**LOG FIX** marks the selected point on the chart, up to the last 32, and lists it under **RECORDED FIXES**. For a duty holder or Envoy it also sends a signed sector bearing and distance to the journal. The same point is never marked twice. Click a row to select its point again. The bin at the end of a row deletes that fix and **Clear All** deletes every one; both ask for a second press. Deleting never touches the route or the journal, where a signed entry stays on record. A fix keeps its number when others are deleted.

**Logbook** opens the station journal with signed watch notes and a text export. Four entries fit on each page. Hover an entry to read its full text. The portable book uses its own paper contents, with the same binding. **Paper and Stamps** opens the original editor. The alternate action still controls the portable lantern. The spare PDA has no ID.

## Lantern Register

On Lantern Post, open either instrument and select **Register**, or use its **Lantern Register** alternate action. The instrument and private session are matched by the console's network identity. Every ASF job can approach the desk. The Envoy can work the register, take the watch, relieve its holder or offer the duty to another crew member with the register open. The candidate must accept within 45 seconds: the desk tells them, and **Change of Watch** at the bottom of it leads to the answer. With no available Envoy, a crew member can claim a vacant watch. Nobody needs permission to depart.

The register belongs to the station for the round. Both the Envoy and the current holder see the entries. Everyone else sees a duty page. Every action checks body, mind, player session, job, company, station, reach, fitness, console anchoring and power. Losing contact disables writes and gives the holder 30 seconds to return before the watch falls vacant. A desk that stayed open joins the register again by itself once its officer is back. Changing officers, moving the console, loss of power and docking do not account for people.

**New Passage** takes a ship name and comma-separated callsigns. A blank list prepares a pickup. This is a handwritten account, so officers must use distinct callsigns for namesakes. Search and pagination run on the server. A proposed lift leaves the traveller on the first list until the officer records confirmation from the receiving ship. Missing travellers need a sighting before another transfer. Each verified return is a separate **Home** action. A docked passage remains available until the officer closes it with no outstanding people or lifts.

The log retains up to 200 entries in memory. Entries carry their original author and station time across a handover. The most recent four are also visible under **Reports**. Traveller rows keep the previous vessel and last action. A shared revision covers the whole register so a competing edit cannot move someone twice. Reports are manual. There is no crew locator, PDA reporting, scheduled reminder or automatic roll call.

## Practice on loopback

Build Content.IntegrationTests in Debug and run `Tools/_WG/AsfWatch/practice.ps1`. Use `-Pair` for Keeper and Relief or `-Capture` to exercise the two clients automatically. The debug-only room creates a fresh station using the Lantern station configuration, with a powered watch desk, chart table, book and spare handset. The first seat starts on a provisional watch. The second seat is the Envoy. No exercise character or entry is added to a normal round.

1. Open **Register** as Vale, arrange a lift for Iri, choose Porter, then confirm boarding after the receiving crew reports it.
2. Confirm Kwen, Fen and Nia home individually. Dock Lamplighter.
3. Select Porter. Report Iri missing, log the last sighting and dock Porter. One lamp should remain.
4. In the second client select the nameplate and take the watch. Check the first client loses the roster. Read the last sighting and the log. Leave a signed note on the most recent spread.
5. Confirm Iri home only after a positive report. The count reaches zero.

The two uncrewed grids in the local exercise provide physical radar targets. The journal and docking reports are manual. The exercise driver uses ordinary watch messages and captures the native game windows.

## Artwork

The faces were rendered from the supplied Lantern-Watch.html study. The case, blank keycaps, compass mark, phosphor background and printed stationery are static textures. Signatures use Caveat. Other labels use IBM Plex Sans, DM Mono and Barlow Condensed from the same study. The SIL Open Font License notices are in Resources/Fonts/_WG/AsfWatch/OFL.txt. There is no HTML runtime.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/AsfWatch/WGWatchBook.cs`](WGWatchBook.cs)
- [`Content.Server/_WG/AsfWatch/WGWatchExercise.cs`](WGWatchExercise.cs)
- [`Content.Server/_WG/AsfWatch/WGWatchSystem.cs`](WGWatchSystem.cs)

### Shared

- [`Content.Shared/_WG/AsfWatch/WGAsfWatchChartUiKey.cs`](../../../Content.Shared/_WG/AsfWatch/WGAsfWatchChartUiKey.cs)
- [`Content.Shared/_WG/AsfWatch/WGWatchRegister.cs`](../../../Content.Shared/_WG/AsfWatch/WGWatchRegister.cs)

### Client

- [`Content.Client/_WG/AsfWatch/ShuttleNavControl.Watch.cs`](../../../Content.Client/_WG/AsfWatch/ShuttleNavControl.Watch.cs)
- [`Content.Client/_WG/AsfWatch/WGAsfWatchChartBoundUserInterface.cs`](../../../Content.Client/_WG/AsfWatch/WGAsfWatchChartBoundUserInterface.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchBookView.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchBookView.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchCapture.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchCapture.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchEui.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchEui.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchFixList.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchFixList.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchPaperBoundUserInterface.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchPaperBoundUserInterface.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchPlot.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchPlot.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchSurface.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchSurface.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchWindow.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchWindow.cs)
- [`Content.Client/_WG/AsfWatch/WGWatchWindow.Desk.cs`](../../../Content.Client/_WG/AsfWatch/WGWatchWindow.Desk.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchDeskTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchDeskTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchEquipmentTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchEquipmentTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchKeysTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchKeysTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchOfficerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchOfficerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchRegisterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchRegisterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchWindowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AsfWatch/AsfWatchWindowTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/AsfWatch/equipment.yml`](../../../Resources/Prototypes/_WG/AsfWatch/equipment.yml)

### Localization

- [`Resources/Locale/en-US/_WG/AsfWatch/bridge.ftl`](../../../Resources/Locale/en-US/_WG/AsfWatch/bridge.ftl)
- [`Resources/Locale/en-US/_WG/AsfWatch/equipment.ftl`](../../../Resources/Locale/en-US/_WG/AsfWatch/equipment.ftl)
- [`Resources/Locale/en-US/_WG/AsfWatch/register.ftl`](../../../Resources/Locale/en-US/_WG/AsfWatch/register.ftl)

### Textures

- [`Resources/Textures/_WG/AsfWatch/chart.rsi/`](../../../Resources/Textures/_WG/AsfWatch/chart.rsi/)
- [`Resources/Textures/_WG/AsfWatch/console.rsi/`](../../../Resources/Textures/_WG/AsfWatch/console.rsi/)
- [`Resources/Textures/_WG/AsfWatch/faces/attributions.yml`](../../../Resources/Textures/_WG/AsfWatch/faces/attributions.yml)
- [`Resources/Textures/_WG/AsfWatch/faces/crest.png`](../../../Resources/Textures/_WG/AsfWatch/faces/crest.png)
- [`Resources/Textures/_WG/AsfWatch/faces/folio.png`](../../../Resources/Textures/_WG/AsfWatch/faces/folio.png)
- [`Resources/Textures/_WG/AsfWatch/faces/housing.png`](../../../Resources/Textures/_WG/AsfWatch/faces/housing.png)
- [`Resources/Textures/_WG/AsfWatch/faces/keys.png`](../../../Resources/Textures/_WG/AsfWatch/faces/keys.png)
- [`Resources/Textures/_WG/AsfWatch/faces/phosphor.png`](../../../Resources/Textures/_WG/AsfWatch/faces/phosphor.png)
- [`Resources/Textures/_WG/AsfWatch/logbook.rsi/`](../../../Resources/Textures/_WG/AsfWatch/logbook.rsi/)
- [`Resources/Textures/_WG/AsfWatch/pda.rsi/`](../../../Resources/Textures/_WG/AsfWatch/pda.rsi/)

### Fonts

- [`Resources/Fonts/_WG/AsfWatch/Barlow.ttf`](../../../Resources/Fonts/_WG/AsfWatch/Barlow.ttf)
- [`Resources/Fonts/_WG/AsfWatch/Caveat.ttf`](../../../Resources/Fonts/_WG/AsfWatch/Caveat.ttf)
- [`Resources/Fonts/_WG/AsfWatch/CaveatBold.ttf`](../../../Resources/Fonts/_WG/AsfWatch/CaveatBold.ttf)
- [`Resources/Fonts/_WG/AsfWatch/Mono.ttf`](../../../Resources/Fonts/_WG/AsfWatch/Mono.ttf)
- [`Resources/Fonts/_WG/AsfWatch/OFL.txt`](../../../Resources/Fonts/_WG/AsfWatch/OFL.txt)
- [`Resources/Fonts/_WG/AsfWatch/Plex.ttf`](../../../Resources/Fonts/_WG/AsfWatch/Plex.ttf)
- [`Resources/Fonts/_WG/AsfWatch/PlexBold.ttf`](../../../Resources/Fonts/_WG/AsfWatch/PlexBold.ttf)

### Tools

- [`Tools/_WG/AsfWatch/practice.ps1`](../../../Tools/_WG/AsfWatch/practice.ps1)

## Non-modular edits

- [`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs`](../../../Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs)
  - the tools bank owns the waypoint panel.
  - the Lantern face sits under the ordinary contacts.
  - the instrument supplies calibrated rings.
  - north is engraved on the dial.
  - the watch uses its own luminous sweep.
  - keep the bearing display clear.

<!-- WOLFGATE-GENERATED END -->

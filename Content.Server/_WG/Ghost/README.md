# Ghost

The ghost menu, in place of the upstream ghost warp window: a dock at the left edge that lists everything a ghost can
follow or warp to and leaves the game in view beside it. It can be dragged, and remembers where.

- **Groups.** By ship or site (the default), by faction, or by status. A ship's group names its owner, with a way to them
  when they are elsewhere, and lists who is aboard, the owner first. The groups nearest the ghost come first; distances are
  worked out when the menu opens, on a regroup and on Refresh, since following somebody would reorder the list all the
  time. Above the groups are the live events, with the notices of the last ten minutes, and pinned and recent targets.
  Below them are ghosts and NPCs, both folded.
- **Search and filters.** Every word has to match something about a target: name, job, ship, faction or its tag, place,
  status, or username for an admin. Enter takes the best match, the arrow keys move and Escape closes. Buttons for
  faction, status and place combine.
- **Rows.** A click warps and opens the row: health, ship, place, faction, who is watching, and buttons for their ship and
  a pin. "Hurt" marks somebody whose health fell within the last half minute, by the lists the client was sent. Rows are
  kept from one update to the next, and nothing moves while the pointer is on the list.
- **Now Watching.** A bar with whom the ghost orbits, Next, Previous, their ship and a pin. When the orbit ends it keeps
  the name, with Resume. After a warp the menu stays open (the default) or folds up into the bar; or the bar has a place of
  its own at the bottom of the screen. That and what Next goes through are behind the menu's gear and in Options >
  Wolfgate > Interface.
- **Wide.** The table button turns the dock into a table of everybody that sorts by any column.

**Admins** also get usernames under the names, also for the dead and the disconnected, with playtime, an antagonist mark, a
Player Panel button, other admins' ghosts and admin-only warp points. The server puts these in the list for active admins
only, and the client drops that list when they step down. Everybody else's list never has them. It also never links a ship
to its owner by account, which would show that two characters are one player: their link needs a listed character with the
name on the deed.

**What the list holds.** `GhostOrbitTarget` is one entry. A ship is one entry by its grid, whatever warp points it carries;
a station or outpost is a `GhostOrbitSite`, and somebody afloat or on a planet's ground is in neither. NPCs are only
counted until a menu asks for them, by opening their group or with a search of three letters. A folded menu asks about the
one target it shows every 2 s (`GhostOrbitWatchRequestEvent`) and gets no list, except for Next and Previous, which don't go
by one older than 6 s. An open menu asks the same way about a target its list doesn't have.

**Ghost hearing.** The hearing toggle on a ghost's action bar is saved on the player's client (`wg.ghost.hear_all`, also
"Hear Everyone While a Ghost" in Options > Wolfgate > Chat) and `WGGhostHearingSystem` applies it to each new ghost they
get, admin ghosts included.

Live events are the game loop's own first: warheads (with their arming state), planted nuclear drop beacons, Monolith
Scions (with their stage) and the Choir's flesh ships. Then singularities, tesla balls, rifts and anything with
`GhostInterestComponent`; a nuke only while armed, and its disk only when it lies loose or someone carries it. Last come
the events the `GhostEvents` module finds: ship fights, sites with people at them, anomalies, boardings and more. The
most urgent come first (`GhostOrbitTarget.Urgency`), then the newest (`StartedAt`). For
ghosts, chat and radio messages also carry a link that orbits their sender.

**Ghost notices**, after SS13's ghost alerts: when something worth watching happens, every ghost gets a chip down the
right of the screen (the source's sprite, a heading, a line and a draining bar, 30 s by default; an anchor breach lasts 45 s and a drop beacon until it lands) and a chat line. Clicking either
orbits the source; right-click dismisses a chip. Sent for a parasite infection and a larva bursting, the Choir's song
offered, answered or turning someone Remade, a corpse offered at a Scion's Tap, a Scion climbing a stage, a flesh ship
launched at an anchor, a drop beacon planted, a warhead armed or counting down, and a primary anchor falling. The same
notice about the same source is held back for 20 s. A notice sent while nobody is a ghost is kept, so whoever dies next
finds it in the menu. Other systems call `GhostNoticeSystem.Notify`.

The server builds a list at most once per `wg.ghost.orbit_share_seconds` (4) for ordinary ghosts and once for admins, each
with or without NPCs, and gives each ghost that list without themselves, since a build walks every mob in the world.

Entry points. Client: `GhostOrbitSystem` (requests, whom the ghost watches, chat links), `GhostOrbitModel` (grouping,
search, order and tours, with no controls in it), `GhostOrbitWindow` (the dock), `GhostOrbitList` and `GhostOrbitTable`,
`GhostOrbitBar` with `GhostOrbitBarSystem` for the separate one, and `GhostOrbitLook` (fonts, boxes and colours of the
skin). Server: `GhostOrbitSystem` (the list and orbit requests) with `GhostOrbitSystem.Grouping.cs` (faction, place, hull,
owners, accounts and which events are live), `GhostOrbitSystem.GameMode.cs` (the game loop's events) and
`GhostOrbitSystem.LiveEvents.cs` (the rows of the `GhostEvents` module). Then `GhostInterestComponent`, and the server and
client `GhostNoticeSystem` with `GhostNoticeChip`.

**Look.** In Wolfgate Retro the casing and the readout are old equipment, with one chipped corner and one key off another
machine, and the bar, the selection and an opened row are new glass clamped onto it (`WolfgateSkin.NewEra`). Wolfgate is new
throughout. The casing art comes from the `Stylesheets` texture generator.

**Orbit diagnostics.** To find out why a ghost's orbit ends, the ghost's player runs `cvar wg.ghost.orbit_diagnostics true`
in the client console before orbiting; the cvar is not saved, so it resets on restart. The client
`GhostOrbitDiagnosticsSystem` then logs a warning (sawmill `wg.ghost.orbit`) each time the orbit ends, and how:
- a stop run on the client, with a stack trace that names the caller;
- the follow removed by a server state, which means the server ended it;
- a move input while orbiting, with the old and new buttons;
- the ghost leaving its target while still following it.

The lines show in the client console and in the launcher's `logs/client.stdout.log`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Ghost/GhostNoticeSystem.cs`](GhostNoticeSystem.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.cs`](GhostOrbitSystem.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.GameMode.cs`](GhostOrbitSystem.GameMode.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.Grouping.cs`](GhostOrbitSystem.Grouping.cs)
- [`Content.Server/_WG/Ghost/GhostOrbitSystem.LiveEvents.cs`](GhostOrbitSystem.LiveEvents.cs)
- [`Content.Server/_WG/Ghost/WGGhostHearingSystem.cs`](WGGhostHearingSystem.cs)

### Shared

- [`Content.Shared/_WG/Ghost/FollowerSystem.Save.cs`](../../../Content.Shared/_WG/Ghost/FollowerSystem.Save.cs)
- [`Content.Shared/_WG/Ghost/GhostInterestComponent.cs`](../../../Content.Shared/_WG/Ghost/GhostInterestComponent.cs)
- [`Content.Shared/_WG/Ghost/GhostNoticeEvents.cs`](../../../Content.Shared/_WG/Ghost/GhostNoticeEvents.cs)
- [`Content.Shared/_WG/Ghost/GhostOrbitDiagnosticsCVars.cs`](../../../Content.Shared/_WG/Ghost/GhostOrbitDiagnosticsCVars.cs)
- [`Content.Shared/_WG/Ghost/GhostOrbitEvents.cs`](../../../Content.Shared/_WG/Ghost/GhostOrbitEvents.cs)
- [`Content.Shared/_WG/Ghost/WGGhostHearing.cs`](../../../Content.Shared/_WG/Ghost/WGGhostHearing.cs)
- [`Content.Shared/_WG/Ghost/WGGhostMenu.cs`](../../../Content.Shared/_WG/Ghost/WGGhostMenu.cs)

### Client

- [`Content.Client/_WG/Ghost/GhostNoticeChip.cs`](../../../Content.Client/_WG/Ghost/GhostNoticeChip.cs)
- [`Content.Client/_WG/Ghost/GhostNoticeSystem.cs`](../../../Content.Client/_WG/Ghost/GhostNoticeSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitBar.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitBar.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitBarSystem.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitBarSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitCard.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitCard.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitDiagnosticsSystem.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitDiagnosticsSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitFilter.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitFilter.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitGroup.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitGroup.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitLinkTag.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitLinkTag.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitList.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitList.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitLook.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitLook.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitModel.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitModel.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitRow.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitRow.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSection.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSection.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSettings.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSettings.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitSystem.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitSystem.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitTable.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitTable.cs)
- [`Content.Client/_WG/Ghost/GhostOrbitWindow.cs`](../../../Content.Client/_WG/Ghost/GhostOrbitWindow.cs)
- [`Content.Client/_WG/Ghost/WGGhostHearingSystem.cs`](../../../Content.Client/_WG/Ghost/WGGhostHearingSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostHearingChoiceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostHearingChoiceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostNoticeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostNoticeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitConsoleTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitConsoleTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitGroupingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitGroupingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitListTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitListTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitModelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitModelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitNullspaceTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitNullspaceTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitShareTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitShareTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitWindowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostOrbitWindowTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostPlanetPoiTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostPlanetPoiTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/GhostRoleRemovalTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/GhostRoleRemovalTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Ghost/PdaActivationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Ghost/PdaActivationTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/Ghost/ghost-hearing.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-hearing.ftl)
- [`Resources/Locale/en-US/_WG/Ghost/ghost-menu.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-menu.ftl)
- [`Resources/Locale/en-US/_WG/Ghost/ghost-notice.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-notice.ftl)
- [`Resources/Locale/en-US/_WG/Ghost/ghost-orbit.ftl`](../../../Resources/Locale/en-US/_WG/Ghost/ghost-orbit.ftl)

## Non-modular edits

- [`Content.Client/UserInterface/Systems/Chat/ChatUIController.cs`](../../../Content.Client/UserInterface/Systems/Chat/ChatUIController.cs): orbit link for ghosts
- [`Content.Client/UserInterface/Systems/Ghost/GhostUIController.cs`](../../../Content.Client/UserInterface/Systems/Ghost/GhostUIController.cs)
  - GhostOrbitWindow fetches its own targets through GhostOrbitSystem.
  - GhostOrbitWindow sends its own orbit requests, no WarpClicked
  - orbit window has no WarpClicked; also unsubscribe the ghostnado button
  - the orbit window requests its targets when it opens
  - the menu docks where the player left it
- [`Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs`](../../../Content.Client/UserInterface/Systems/Ghost/Widgets/GhostGui.xaml.cs): orbit menu replaces GhostTargetWindow
- [`Content.IntegrationTests/PoolManager.Cvars.cs`](../../../Content.IntegrationTests/PoolManager.Cvars.cs): tests read the orbit list right after changing the world
- [`Content.Server/Ghost/GhostSystem.cs`](../../Ghost/GhostSystem.cs): the player's client saves the choice for their next ghost
- [`Content.Server/Ghost/Roles/GhostRoleSystem.cs`](../../Ghost/Roles/GhostRoleSystem.cs)
  - a role already being removed never unregisters again, and its entry broke the count once its body was gone
  - a dead or critical body stays off the list until OnMobStateChanged revives it
- [`Content.Server/Radio/EntitySystems/RadioSystem.cs`](../../Radio/EntitySystems/RadioSystem.cs): ghost orbit link
- [`Content.Shared/Follower/FollowerSystem.cs`](../../../Content.Shared/Follower/FollowerSystem.cs): only followers inside the saved entities let go; saving an item dropped every orbit on its map

<!-- WOLFGATE-GENERATED END -->

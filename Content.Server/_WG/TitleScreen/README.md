# TitleScreen

The lobby's title screen and the game window's title.

- **Window title**: the server's name without its hub tags (`[EN][MRP]...`), then the shift:
  `Wolfgate — Shift #510 · 1h 19m · 75 Players · DEFCON 4`. Before the shift starts it reads `Lobby` in place of
  the shift number and clock. DEFCON shows only while it's turned on. `WGTitleScreenSystem` (server) sends the round
  ID, player count (without the join queue) and DEFCON level to each player on joining and to everyone when they
  change. The client `WGTitleScreenSystem` passes the details to `TitleWindowManager.SetDetails`.
- **Lobby title**: the same name without its hub tags (`WGServerName.Clean`). On a skin with the neon rule (Retro),
  Wolfgate's own name shows as a pixel wordmark instead (`WGTitleWordmark`): the splash logo's lettering on a 12 px
  grid, each letter one colour of the logo's spectrum under a near and far bloom, drawn at whole-pixel scales (3× at
  100% UI). `Tools/_WG/TitleScreen/wordmark.py` draws `Resources/Textures/_WG/TitleScreen/wordmark.png`. Any other
  name, such as a test server's, and the Futurist skin keep the text title. Each letter is its own button: it brightens
  under the pointer, dips and flares on a click, and raises `WGTitleWordmark.OnLetterPressed`. `WGWordmarkLetters` holds
  where each one sits in the texture.
- **Test merges**: `WGTestMergePanel` sits at the foot of the lobby menu and lists the pull requests this build carries.
  It starts at the menu housing's left edge and runs about an inch (96 UI units) past the menu column, less when the
  character preview needs the room (`LobbyGui.SyncTestMergeWidth`). A long title is cut to the row and scrolls across
  while the pointer is over it (`WGMarqueeLabel`). Clicking a row turns its chevron (`WGChevron`), shows the whole title
  and folds open the pull request's "How to test" section. Two small icon buttons end each row, in the look of the chat
  input's: GitHub opens the pull request there, and the question mark opens `WGTestMergeWindow`, the whole description
  laid out from its Markdown (`WGMarkdown`). The list and descriptions come from the test merge stamp
  (`SymphonyTestMerges`), written by `Tools/_WG/Ci/test_merge.py` or by SSymphony's box build; a stamp without `body`
  shows a line saying the description isn't included. Descriptions are cut at 20,000 characters; a cut one is marked
  `truncated` in the stamp (or reaches the limit, from a writer that doesn't mark it), so a row whose notes were cut
  off says so rather than saying there are none. The panel is hidden on a build without test merges. This
  replaces the lobby's round info box. The game mode and its description still show in the in-game status tab.
- **Neon rule**: `WGNeonRule` draws the skin's title rule texture under the lobby title. Its colours drift along it
  (once every 30 seconds by default), it has a soft bloom, and it fades in from both ends, after Aphelion's neon title
  rail. On top of that it plays five effects (`WGNeonEffect`, timings in `WGNeonTimings`): a calibration sweep,
  a tube stutter (also once as the lobby opens) and registration ticks at random; a signal pulse from under the
  pointer when it comes onto the title block; and a charge when the player presses Join Round. Under Reduced Motion it
  holds still and plays nothing. The Futurist skin's rule is clear, so it draws nothing there.
- **Panel control**: `WGNeonRuleSystem` serves `/symphony/lobby/neon` for the SSymphony panel's Lobby card, behind the
  admin API token like the other lobby endpoints. GET returns the settings and the effects with their names. POST
  `{"trigger": "sweep|stutter|ticks|pulse|charge"}` plays one for every client now, enabled or not; POST
  `{"settings": {"drift", "drift_seconds", "glow", "random_rate", "effects": {"<id>": bool}}}` changes only the fields
  sent. Settings are clamped (drift 8 to 180 seconds, rate 0 to 4, where 0 stops the random effects), sent to every
  client and kept in `/symphony/lobby/neon.json` over a restart, written beside it first so a failed save leaves the
  last good one. Added in Symphony module version 23.
- **Glow**: the test merge box and its heading have a faint glow that swells every 5 seconds. The menu entry under the
  pointer glows in its hover colour and breathes every 2.6 seconds (`WGMenuGlow`, a light behind the entries, so the
  buttons themselves are unchanged). Both are drawn by `WGGlow`, and hold steady under Reduced Motion.
- **Menu housing**: the title, the main actions and the menu entries sit in one panel (`LobbyHousing`, the skin's
  window panel at the chat dock's opacity), after Aphelion's lobby nav panel. The active crews and the test merges sit
  outside it. The title is centred over the neon rule under it. The round start
  countdown sits centred above the character preview, on the nameplate's soft shadow (`WGSoftShadow`, which draws
  nothing while the countdown is blank). On a window too narrow for the character column, a copy shows under the
  title instead.

The module also owns the capitalization of the menus reached from the title screen: the lobby, the Options window and
the Character Creator. Their strings follow the rules in
[Wolfgate Guidelines](../../../Wolfgate%20Guidelines.md#player-facing-text).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/TitleScreen/WGNeonRuleSystem.cs`](WGNeonRuleSystem.cs)
- [`Content.Server/_WG/TitleScreen/WGSafeFile.cs`](WGSafeFile.cs)
- [`Content.Server/_WG/TitleScreen/WGTitleScreenSystem.cs`](WGTitleScreenSystem.cs)

### Shared

- [`Content.Shared/_WG/TitleScreen/WGMarkdown.cs`](../../../Content.Shared/_WG/TitleScreen/WGMarkdown.cs)
- [`Content.Shared/_WG/TitleScreen/WGNeonSettings.cs`](../../../Content.Shared/_WG/TitleScreen/WGNeonSettings.cs)
- [`Content.Shared/_WG/TitleScreen/WGServerName.cs`](../../../Content.Shared/_WG/TitleScreen/WGServerName.cs)
- [`Content.Shared/_WG/TitleScreen/WGTitleScreenEvents.cs`](../../../Content.Shared/_WG/TitleScreen/WGTitleScreenEvents.cs)

### Client

- [`Content.Client/_WG/TitleScreen/LobbyGui.TitleScreen.cs`](../../../Content.Client/_WG/TitleScreen/LobbyGui.TitleScreen.cs)
- [`Content.Client/_WG/TitleScreen/TitleWindowManager.Status.cs`](../../../Content.Client/_WG/TitleScreen/TitleWindowManager.Status.cs)
- [`Content.Client/_WG/TitleScreen/WGChevron.cs`](../../../Content.Client/_WG/TitleScreen/WGChevron.cs)
- [`Content.Client/_WG/TitleScreen/WGGlow.cs`](../../../Content.Client/_WG/TitleScreen/WGGlow.cs)
- [`Content.Client/_WG/TitleScreen/WGMarqueeLabel.cs`](../../../Content.Client/_WG/TitleScreen/WGMarqueeLabel.cs)
- [`Content.Client/_WG/TitleScreen/WGMenuGlow.cs`](../../../Content.Client/_WG/TitleScreen/WGMenuGlow.cs)
- [`Content.Client/_WG/TitleScreen/WGNeonRule.cs`](../../../Content.Client/_WG/TitleScreen/WGNeonRule.cs)
- [`Content.Client/_WG/TitleScreen/WGTestMergePanel.cs`](../../../Content.Client/_WG/TitleScreen/WGTestMergePanel.cs)
- [`Content.Client/_WG/TitleScreen/WGTestMergeWindow.cs`](../../../Content.Client/_WG/TitleScreen/WGTestMergeWindow.cs)
- [`Content.Client/_WG/TitleScreen/WGTitleScreenSystem.cs`](../../../Content.Client/_WG/TitleScreen/WGTitleScreenSystem.cs)
- [`Content.Client/_WG/TitleScreen/WGTitleWordmark.cs`](../../../Content.Client/_WG/TitleScreen/WGTitleWordmark.cs)
- [`Content.Client/_WG/TitleScreen/WGWordmarkLetters.cs`](../../../Content.Client/_WG/TitleScreen/WGWordmarkLetters.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/TitleScreen/WGTitleScreenTest.cs`](../../../Content.IntegrationTests/Tests/_WG/TitleScreen/WGTitleScreenTest.cs)

### Unit tests

- [`Content.Tests/_WG/TitleScreen/WGGlowTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGGlowTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGMarkdownTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGMarkdownTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGNeonTimingsTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGNeonTimingsTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGSafeFileTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGSafeFileTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGServerNameTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGServerNameTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGWordmarkLettersTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGWordmarkLettersTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/TitleScreen/title-screen.ftl`](../../../Resources/Locale/en-US/_WG/TitleScreen/title-screen.ftl)
- [`Resources/Locale/en-US/_WG/TitleScreen/trait-buttons.ftl`](../../../Resources/Locale/en-US/_WG/TitleScreen/trait-buttons.ftl)

### Textures

- [`Resources/Textures/_WG/TitleScreen/attributions.yml`](../../../Resources/Textures/_WG/TitleScreen/attributions.yml)
- [`Resources/Textures/_WG/TitleScreen/wordmark.png`](../../../Resources/Textures/_WG/TitleScreen/wordmark.png)
- [`Resources/Textures/_WG/TitleScreen/wordmark.png.yml`](../../../Resources/Textures/_WG/TitleScreen/wordmark.png.yml)

### Tools

- [`Tools/_WG/TitleScreen/wordmark.py`](../../../Tools/_WG/TitleScreen/wordmark.py)

## Non-modular edits

- [`Content.Client/GameTicking/Managers/TitleWindowManager.cs`](../../../Content.Client/GameTicking/Managers/TitleWindowManager.cs): the name once, without hub tags, then the shift details
- [`Content.Client/Lobby/LobbyState.cs`](../../../Content.Client/Lobby/LobbyState.cs)
  - hub tags left off; the title may draw as the pixel wordmark
  - closes the tag cleanup
- [`Content.Client/Lobby/UI/LobbyGui.xaml`](../../../Content.Client/Lobby/UI/LobbyGui.xaml)
  - titleScreen and wgcp namespaces for the neon rule, the test merge panel and the countdown's shadow
  - the title and main actions join the menu entries in the page, so one housing holds all three
  - the housing round the title and menu, after Aphelion's lobby panel; the test merges below share its left edge
  - the light behind the menu entry under the pointer
  - the pixel wordmark, which stands in for the text title on skins that have it
  - the title sits centred over its neon rule
  - the spectrum rule under the title drifts, glows and plays its effects
  - the round start countdown moved above the character preview; this copy shows only while that column is hidden
  - closes the housing
  - the crews line up with the menu text inside the housing
  - the round info gives way to the test merge panel; the shift details are in the window title
  - test merges under the menu, from its housing's left edge to past its right one
  - the round start countdown, centred over the character on the nameplate's shadow
- [`Content.Client/Lobby/UI/LobbyGui.xaml.cs`](../../../Content.Client/Lobby/UI/LobbyGui.xaml.cs): the title's neon rule answers Join Round
- [`Content.Client/Lobby/UI/Roles/TraitExpandCollapseButtons.cs`](../../../Content.Client/Lobby/UI/Roles/TraitExpandCollapseButtons.cs): hard-coded label moved to Fluent
- [`Resources/Locale/en-US/_Common/consent.ftl`](../../../Resources/Locale/en-US/_Common/consent.ftl): title case
- [`Resources/Locale/en-US/_DV/escape-menu/options-menu.ftl`](../../../Resources/Locale/en-US/_DV/escape-menu/options-menu.ftl): title case
- [`Resources/Locale/en-US/_EinsteinEngines/language/language-menu.ftl`](../../../Resources/Locale/en-US/_EinsteinEngines/language/language-menu.ftl): title case
- [`Resources/Locale/en-US/_FarHorizons/escape-menu/options-menu.ftl`](../../../Resources/Locale/en-US/_FarHorizons/escape-menu/options-menu.ftl): title case
- [`Resources/Locale/en-US/_Mono/escape-menu/ui/options-menu.ftl`](../../../Resources/Locale/en-US/_Mono/escape-menu/ui/options-menu.ftl): title case
- [`Resources/Locale/en-US/_NF/escape-menu/ui/options-menu.ftl`](../../../Resources/Locale/en-US/_NF/escape-menu/ui/options-menu.ftl): title case
- [`Resources/Locale/en-US/_white/escape-menu/options-menu.ftl`](../../../Resources/Locale/en-US/_white/escape-menu/options-menu.ftl): title case
- [`Resources/Locale/en-US/escape-menu/ui/options-menu.ftl`](../../../Resources/Locale/en-US/escape-menu/ui/options-menu.ftl): title case
- [`Resources/Locale/en-US/job/role-requirements.ftl`](../../../Resources/Locale/en-US/job/role-requirements.ftl): title case
- [`Resources/Locale/en-US/preferences/loadouts.ftl`](../../../Resources/Locale/en-US/preferences/loadouts.ftl): title case
- [`Resources/Locale/en-US/preferences/ui/character-setup-gui.ftl`](../../../Resources/Locale/en-US/preferences/ui/character-setup-gui.ftl): title case
- [`Resources/Locale/en-US/preferences/ui/humanoid-profile-editor.ftl`](../../../Resources/Locale/en-US/preferences/ui/humanoid-profile-editor.ftl): title case
- [`Resources/Locale/en-US/voting/ui/vote-call-menu-button.ftl`](../../../Resources/Locale/en-US/voting/ui/vote-call-menu-button.ftl): title case

<!-- WOLFGATE-GENERATED END -->

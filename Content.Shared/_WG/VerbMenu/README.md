# VerbMenu

The right-click menu: who or what was clicked, quick buttons, a search, and the actions under headings. It is the
stock context menu (`Content.Client/ContextMenu/UI`, `Content.Client/Verbs/UI`) with its contents filled by this module.

**Players.** Click a row or a quick button. The quick buttons show icons; the name is in the tooltip, and on a greyed one
the reason. The gear in the header, or **Customize Right-Click Buttons** under Options, Wolfgate Interface, opens a window
to add, order, remove and reset them (`WGVerbQuickWindow`). Right-clicking a button changes that one: pick any action from
the open menu, move the button, or reset the row. Each kind of target (Person, Ghost, Item, Machine, Object) has one to
eight buttons of its own, saved on the client. Tab or a click starts the search; the arrow keys (up from the first row to
the quick buttons), Enter and Escape work from the start, and walking goes on until the search has the focus.

**Settings**, under Options, Wolfgate Interface. They are read when a menu opens (`WGVerbMenuParts`):

- **Right-Click Menu** (`wg.verb_menu.classic`): New, or Classic for the menu as it was without this module. Its code is the
  stock one in `ContextMenu/UI` and `Verbs/UI`, behind `ContextMenuUIController.WgClassic`. Classic greys the other settings.
- **Search in the Right-Click Menu** (`wg.verb_menu.search`): the field in the menu, in the list of things and in Smites &
  Tricks. Without it Tab keeps its binding.
- **Quick Buttons in the Right-Click Menu** (`wg.verb_menu.quick_buttons`): the row of buttons. Without it their actions
  stand under their headings, and the gear is gone.
- **Name Header in the Right-Click Menu** (`wg.verb_menu.header`): the name, the picture and the gear.

`wg.verb_menu.compact` is the setting these replaced. It is carried over once and then stays off.

Classic keeps the fixes to what is listed and offered: things stay listed with FOV off and when only their edge was clicked,
the last thing of a group keeps its actions, and the menu opens in the OS window it was called from.

**The list of things** that a right-click opens has a search by name. Tab starts it while no entity's own menu is open
beside the list; a list long enough to scroll shows the field from the start, and a click on it works too. Until then every
key keeps its binding, so a player can walk with the list open. Escape clears the text before it closes the list. Ctrl and a
click on an item picks it up and leaves the list open, also inside a group. If the active hand has no use for the item, a
free hand takes it, and without one nothing happens (`WgHasUseFor` says what counts as a use: only what a click
would do just then, such as pouring when liquid can flow); what was picked, or put away by somebody else,
drops out. Shift and a click examines, as in the world. `EntityMenuUIController.OpenRootMenu` opens the list.

**Admins** get a block at the bottom: Player Panel (the `playerpanel` command's verb) or View Variables, a few short
actions, then the Admin, Debug and Antag submenus and Smites & Tricks as one list by name with its own search. Every
smite asks first, except those with `confirm: false` in `entries.yml`.

## Adding to it

No code is needed. In `Resources/Prototypes/_WG/VerbMenu`:

- `wgVerbEntry`: an action the menu knows, found by the strings its text comes from. It gives the action an icon, a
  heading, a name, a place in its heading, or a question before it runs.
- `wgVerbNames`: Title Case names for verbs and categories whose own text is in sentence case (`names.yml`). A text with a
  part filled in, such as a fire mode, goes under `filled`: it is known by what stands around the part.
- `wgVerbGroup`: a heading, with the verb classes and categories that stand under it without an entry.
- `wgVerbTarget`: a kind of target by its components, with its quick row (and one for staff, if it is another) and short staff actions.

A verb without an entry shows under the heading of its class; one with a category shows in that category's submenu.

```yaml
- type: wgVerbEntry
  id: WGVerbPet
  texts: [ my-pet-verb ]
  group: WGVerbGroupInteract
  icon: paw
```

## Rules

- **The verb is never changed.** The server finds a pressed verb by its text, category, priority and icon. Names and icons
  from entries are only shown.
- **The order is fixed.** Headings stand by `order` in `groups.yml`. Under a heading, rows stand by the entry's `order`,
  then as the game sorts verbs, and submenus come last. The server's verbs arrive after the menu is open and go to those
  same places, in submenus too, so a menu looks the same however late they were. Only icons side by side (rotating) are
  added at the end.
- **The row under the pointer stays.** When late rows go in above it, the list scrolls or the menu moves up by as much
  (`ContextMenuPopup.HoldRow`); it only moves if the screen has no space for that. The same goes for a row with its submenu
  open or picked with the keyboard. Room is kept for as many rows as came late the last time on that kind of entity, in
  reach or out of it, so mostly nothing moves at all. What the answer leaves empty is taken away with it, or after a second
  without an answer. New rows and rows that moved ignore presses for a quarter of a second
  (`ContextMenuUIController.WgNewRowsReadyAt`). The width of the menu and its submenus is set, and once they are laid out
  they scroll instead of being pushed from the edge of the screen. Only a menu that opened too short for its late rows moves
  up for them, while the pointer isn't on it.
- **A quick button keeps its action.** A saved button is `e:` and the ID of its entry, so new wording or another language
  doesn't lose it, and Pull and Stop Pulling are one button. An action without an entry is saved by its class, category
  and text, or by its icon when it has no text. Without its verb a button is greyed, and also when its key fits several
  verbs on offer: it never guesses.
- **No two quick buttons of a row look the same.** A button shows its entry's icon or the verb's own picture. An action
  without either, or whose icon is taken in that row, gets the icon of its heading or a spare one that goes by its key
  (`WGVerbMenuSystem.LooksOf`). Give an entry an `icon` that doesn't look like
  another one's at that size (`ActionIconsDiffer`). A button like Use shows the icon of the verb it stands for just then.
- **The quick row has one height from the start.** It goes by the number of buttons: more than fit side by side stand in two
  rows.
- **Staff actions are only offered to staff.** That goes for the window's list, and for the row a kind starts with
  (`staffQuick` in `targets.yml`). The list has every entry, and the verbs without one seen since the game started.
- **The player's panel comes first** in the staff block of whatever a player is in.
- Rows are as wide as the menu, so the arrows of submenus stand at its edge.
- Submenus are made when they are opened (`ContextMenuElement.SubMenuFactory`). Reading `SubMenu` makes one,
  `MadeSubMenu` doesn't.
- The menu opens in the OS window the mouse is in.
- A menu that code fills with a few actions of its own (`WgOpenVerbs`) is the classic one, whatever the settings say.

`VerbMenuUIController.OpenVerbMenu(NetEntity, bool)` opens it from code.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Shared

- [`Content.Shared/_WG/VerbMenu/WGVerbMenuCVars.cs`](WGVerbMenuCVars.cs)
- [`Content.Shared/_WG/VerbMenu/WGVerbMenuPrototypes.cs`](WGVerbMenuPrototypes.cs)

### Client

- [`Content.Client/_WG/VerbMenu/ContextMenuElement.VerbMenu.cs`](../../../Content.Client/_WG/VerbMenu/ContextMenuElement.VerbMenu.cs)
- [`Content.Client/_WG/VerbMenu/ContextMenuPopup.VerbMenu.cs`](../../../Content.Client/_WG/VerbMenu/ContextMenuPopup.VerbMenu.cs)
- [`Content.Client/_WG/VerbMenu/ContextMenuUIController.VerbMenu.cs`](../../../Content.Client/_WG/VerbMenu/ContextMenuUIController.VerbMenu.cs)
- [`Content.Client/_WG/VerbMenu/EntityMenuUIController.List.cs`](../../../Content.Client/_WG/VerbMenu/EntityMenuUIController.List.cs)
- [`Content.Client/_WG/VerbMenu/EntityMenuUIController.VerbMenu.cs`](../../../Content.Client/_WG/VerbMenu/EntityMenuUIController.VerbMenu.cs)
- [`Content.Client/_WG/VerbMenu/VerbMenuElement.VerbMenu.cs`](../../../Content.Client/_WG/VerbMenu/VerbMenuElement.VerbMenu.cs)
- [`Content.Client/_WG/VerbMenu/VerbMenuUIController.Fill.cs`](../../../Content.Client/_WG/VerbMenu/VerbMenuUIController.Fill.cs)
- [`Content.Client/_WG/VerbMenu/VerbMenuUIController.Keys.cs`](../../../Content.Client/_WG/VerbMenu/VerbMenuUIController.Keys.cs)
- [`Content.Client/_WG/VerbMenu/VerbMenuUIController.Late.cs`](../../../Content.Client/_WG/VerbMenu/VerbMenuUIController.Late.cs)
- [`Content.Client/_WG/VerbMenu/VerbMenuUIController.Quick.cs`](../../../Content.Client/_WG/VerbMenu/VerbMenuUIController.Quick.cs)
- [`Content.Client/_WG/VerbMenu/VerbMenuUIController.Search.cs`](../../../Content.Client/_WG/VerbMenu/VerbMenuUIController.Search.cs)
- [`Content.Client/_WG/VerbMenu/VerbSystem.VerbMenu.cs`](../../../Content.Client/_WG/VerbMenu/VerbSystem.VerbMenu.cs)
- [`Content.Client/_WG/VerbMenu/WGInterfaceTab.VerbMenu.cs`](../../../Content.Client/_WG/VerbMenu/WGInterfaceTab.VerbMenu.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbMenuHeading.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbMenuHeading.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbMenuParts.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbMenuParts.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbMenuSystem.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbMenuSystem.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbMenuSystem.Quick.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbMenuSystem.Quick.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbMenuTop.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbMenuTop.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbQuickButton.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbQuickButton.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbQuickRow.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbQuickRow.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbQuickRows.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbQuickRows.cs)
- [`Content.Client/_WG/VerbMenu/WGVerbQuickWindow.cs`](../../../Content.Client/_WG/VerbMenu/WGVerbQuickWindow.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/VerbMenu/WGVerbMenuTest.cs`](../../../Content.IntegrationTests/Tests/_WG/VerbMenu/WGVerbMenuTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/VerbMenu/entries.yml`](../../../Resources/Prototypes/_WG/VerbMenu/entries.yml)
- [`Resources/Prototypes/_WG/VerbMenu/groups.yml`](../../../Resources/Prototypes/_WG/VerbMenu/groups.yml)
- [`Resources/Prototypes/_WG/VerbMenu/names.yml`](../../../Resources/Prototypes/_WG/VerbMenu/names.yml)
- [`Resources/Prototypes/_WG/VerbMenu/targets.yml`](../../../Resources/Prototypes/_WG/VerbMenu/targets.yml)

### Localization

- [`Resources/Locale/en-US/_WG/VerbMenu/verb-menu.ftl`](../../../Resources/Locale/en-US/_WG/VerbMenu/verb-menu.ftl)

## Non-modular edits

- [`Content.Client/ContextMenu/UI/ContextMenuElement.xaml`](../../../Content.Client/ContextMenu/UI/ContextMenuElement.xaml): the text stands left in a row that is wider than it, with HorizontalAlignment
- [`Content.Client/ContextMenu/UI/ContextMenuElement.xaml.cs`](../../../Content.Client/ContextMenu/UI/ContextMenuElement.xaml.cs)
  - a sub-menu can be made when it is first asked for
  - sub-menus made on demand, and rows picked with the keyboard
  - as wide as its menu
  - or if the keyboard picked it
  - an element without a sub-menu loses the look too, once the keyboard has moved on
- [`Content.Client/ContextMenu/UI/ContextMenuPopup.xaml`](../../../Content.Client/ContextMenu/UI/ContextMenuPopup.xaml): room above the scrolling list for the header, the quick row and the search
- [`Content.Client/ContextMenu/UI/ContextMenuPopup.xaml.cs`](../../../Content.Client/ContextMenu/UI/ContextMenuPopup.xaml.cs)
  - the pointer can rest anywhere on the menu, not only on its rows
  - the limit is on the list, so what stands above it takes none of its room
  - asking for SubMenu would make another
- [`Content.Client/ContextMenu/UI/ContextMenuUIController.cs`](../../../Content.Client/ContextMenu/UI/ContextMenuUIController.cs)
  - partial, for the menu in popped-out windows
  - hovering only looks at a sub-menu that was already made
  - leaving an element doesn't make its sub-menu
  - in the OS window its menu is in
  - one way in for every list of a menu
- [`Content.Client/ContextMenu/UI/EntityMenuElement.cs`](../../../Content.Client/ContextMenu/UI/EntityMenuElement.cs)
- [`Content.Client/ContextMenu/UI/EntityMenuUIController.cs`](../../../Content.Client/ContextMenu/UI/EntityMenuUIController.cs)
  - takes the point the menu was asked for, which an entity stays listed for as well as for its own
  - a search narrows the list
  - not one the search has hidden
  - Ctrl picks one thing after another
  - the same answer as when the menu was opened; without FOV the check was turned on here instead of off
  - or picked up
  - something large can be in view where it was clicked and not at its middle
  - made when it is opened, not for every entity in the list
  - what is left of a group may not fit the search
  - a group somebody is picking from stays open
  - the last one of a group had no actions any more
- [`Content.Client/Verbs/UI/VerbMenuUIController.cs`](../../../Content.Client/Verbs/UI/VerbMenuUIController.cs)
  - a menu opened from a popped-out window opens in that window
  - header, quick row and search
  - what follows is the classic menu
  - what follows is the classic menu, which is filled again
  - picking an action for the quick row, or a row that only just came under the pointer
  - deadly smites ask first too
  - forgotten first, as closing the root menu comes back here
- [`Content.Client/Verbs/VerbSystem.cs`](../../../Content.Client/Verbs/VerbSystem.cs): shared with the check that keeps an entity listed
- [`Content.Server/Administration/Systems/AdminVerbSystem.Smites.cs`](../../../Content.Server/Administration/Systems/AdminVerbSystem.Smites.cs): the name in place of a string key
- [`Content.Server/Administration/Systems/AdminVerbSystem.Tools.cs`](../../../Content.Server/Administration/Systems/AdminVerbSystem.Tools.cs): it was a second Redescribe

<!-- WOLFGATE-GENERATED END -->

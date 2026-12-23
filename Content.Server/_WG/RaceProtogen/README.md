# RaceProtogen

What only a Protogen can do. Every piece is a component on the abstract prototype `WGProtogenBody` (`body.yml`), which
`MobProtogen` inherits. `WGProtogenReadySystem` holds the refusals they share.

- **Visor** (`WGProtogenVisorSystem`): the action opens a wheel of moods (`visor.yml`), one change every 3 seconds. A laugh, a cry, a
  scream or a growl shows for 5 seconds by itself, unless the visor is held blank. The server decides what is shown twice a second
  and sends no mood while a mask, a helmet or a cloak covers the visor. A character without a visor of their own has the mood's
  color on the sprite layer of the visor marking, so the marking and the saved character keep their own colors. The two visors that
  can be colored are listed in `body.yml` with the light their dark art needs. Any other head only gets the examine line. Another
  system adds an effect by handling `WGVisorLookEvent`, and asks `IsVisible` before it says anything about the visor.
- **Visor editor** (`WGVisorEditor`): a tab of the character creator, for a species whose body has `WGProtogenVisorComponent`. See
  below.
- **Night watch** (`WGNightWatchSystem`): an action, changed only while awake, leaves the sensors on for the next sleep. While
  its owner sleeps by choice, lying down and unbound, running feet within 3 tiles or its name said aloud within 10 give one ping, then
  nothing for 30 seconds. The owner gets a popup, a chat line and a sound that name nobody and point nowhere; no component or
  entity is sent. Walking, sneaking, whispering, cloaked and phased bodies are never noticed. `BedSystem` leaves out the sleep
  bonus for `WGKeepingWatchComponent`. It doesn't use the `Vigil` module: a vigil needs its keeper standing, awake and
  still, and ends when they lie down.
- **Paired friend** (`WGPairedFriendSystem`): a right-click question, answered through `PlayerAsk`. Once a second the Protogen feels
  whether the friend is well, hurt (25 damage) or down, within 40 tiles on the same ship or ground, as one heart in the colour
  of the state. While the friend is down, and only then, `DownedFriend` gets their body and shows the arrow. When they go
  down the Protogen is slowed for 3 seconds and its visor glitches. An EMP on either breaks the link for 2 minutes, and a cloaked
  friend can't be felt. The pairing belongs to the two players: it ends when either leaves the body, and the wait of 15 minutes
  is kept by player. The heartbeat on the visor is a line on examine until there is art for it.
- **Ramsticks** (`WGRamstickSystem`, `ramsticks.yml`): three snacks from the autolathe that only a Protogen's stomach takes. For 3
  minutes one makes the visor shimmer, one adds a chime to speech and one makes the visor flicker. The third within 10 minutes
  brings a minute of hiccups. Anyone else who bites one takes 2 damage to the head and keeps the stick. They borrow the art of a data
  stick, in a wrapper, but carry no program. One costs a sheet each of steel, glass and plastic on any lathe.

## The visor a player makes

`WGVisorDesign` holds the shape, the screen and a face for each mood the player changed. A face has eyes, a mouth and two extras,
each one a glyph or a pair of them. `WGVisorCode` writes all of it as one line and reads it back. Reading clamps every number and
drops every name it doesn't know, and the server writes the line anew before it saves or sends it, so nothing else gets through. There is no
free text and no drawing by hand.

- **Saved** in the profile's stored markings, as an entry without an `@`, which builds without this module skip. The density of
  `CharacterSize` is stored the same way, so neither needed a migration. An empty line means the visor marking. `EnsureValid`
  empties it for a species without a visor.
- **On the body** it is `HumanoidAppearanceComponent.Visor`, which clones and copies take along.
- **Drawn** by `WGVisorRaster` on a grid of half pixels over the head, cut to the head's own pixels (`wgVisorHead`). `WGVisorSprites`
  makes a lit and a glowing sprite from it once for each mood and keeps the last 128. Blinking and the idle animation are frames of
  the sprite. With reduced motion on there is one frame. The two layers go right above the snout layer, and the visor marking and the
  eyes are hidden under them. A custom body draws its own head, so it shows no visor.
- **Faces**: a mood (`wgVisorMood`) with a `label` has one. It is the player's, or that of the mood it is `like`, or the one in
  `visor.yml`. `WGVisorRest` is the face while no mood is held and is never sent.
- **Shapes**: `Tools/_WG/RaceProtogen/gen_visor.py` writes the outlines, the glyphs and the head masks to `visor_shapes.yml`. Run it
  again when the Protogen head sprite changes. A shape that players can have saved keeps its ID.
A Protogen with the synthetic biotype has the body of an IPC, so it has no night watch.

Tests: `VisorTest`, `VisorDrawTest`, `VisorDesignTest`, `NightWatchTest`, `PairedFriendTest`, `RamstickTest`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceProtogen/Pair/WGPairedFriendComponents.cs`](Pair/WGPairedFriendComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Pair/WGPairedFriendSystem.cs`](Pair/WGPairedFriendSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Ramstick/WGRamstickComponents.cs`](Ramstick/WGRamstickComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Ramstick/WGRamstickSystem.cs`](Ramstick/WGRamstickSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Visor/WGProtogenVisorSystem.cs`](Visor/WGProtogenVisorSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Watch/WGNightWatchComponents.cs`](Watch/WGNightWatchComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Watch/WGNightWatchSystem.cs`](Watch/WGNightWatchSystem.cs)
- [`Content.Server/_WG/RaceProtogen/WGProtogenReadySystem.cs`](WGProtogenReadySystem.cs)

### Shared

- [`Content.Shared/_WG/RaceProtogen/Visor/HumanoidAppearanceComponent.Visor.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/HumanoidAppearanceComponent.Visor.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/HumanoidCharacterProfile.Visor.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/HumanoidCharacterProfile.Visor.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGProtogenVisorComponent.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGProtogenVisorComponent.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorCode.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorCode.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorDesign.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorDesign.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorMoodPrototype.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorMoodPrototype.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorShapePrototypes.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorShapePrototypes.cs)
- [`Content.Shared/_WG/RaceProtogen/Watch/WGNightWatchActionEvent.cs`](../../../Content.Shared/_WG/RaceProtogen/Watch/WGNightWatchActionEvent.cs)

### Client

- [`Content.Client/_WG/RaceProtogen/HumanoidProfileEditor.Visor.cs`](../../../Content.Client/_WG/RaceProtogen/HumanoidProfileEditor.Visor.cs)
- [`Content.Client/_WG/RaceProtogen/UI/WGVisorEditor.cs`](../../../Content.Client/_WG/RaceProtogen/UI/WGVisorEditor.cs)
- [`Content.Client/_WG/RaceProtogen/UI/WGVisorView.cs`](../../../Content.Client/_WG/RaceProtogen/UI/WGVisorView.cs)
- [`Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.cs`](../../../Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorMoodWheel.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorMoodWheel.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorRaster.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorRaster.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorSprites.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorSprites.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/NightWatchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/NightWatchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/PairedFriendTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/PairedFriendTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/RamstickTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/RamstickTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorDesignTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorDesignTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceProtogen/body.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/body.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/pair.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/pair.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/ramsticks.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/ramsticks.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/visor.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/visor.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/watch.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/watch.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceProtogen/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/pair.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/pair.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/ramstick.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/ramstick.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/visor-editor.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/visor-editor.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/visor.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/visor.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/watch.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/watch.ftl)

### Tools

- [`Tools/_WG/RaceProtogen/gen_visor.py`](../../../Tools/_WG/RaceProtogen/gen_visor.py)

## Non-modular edits

- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs)
  - the doll wears the visor the player made
  - a visor goes and comes back with the layer it is on, before the server confirms it
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - the Visor tab comes and goes with the species
  - the mood being edited stays on the new doll
- [`Content.Server/Bed/BedSystem.cs`](../../Bed/BedSystem.cs): a Protogen that leaves its sensors awake gives up the sleep bonus
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs): a visor the player made goes there too
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs)
  - copies wear the same visor
  - the visor the player made
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): a visor stays within its limits, and only a species with one keeps it
- [`Resources/Prototypes/_Mono/Body/Organs/protogen.yml`](../../../Resources/Prototypes/_Mono/Body/Organs/protogen.yml): takes ramsticks as well as everything else
- [`Resources/Prototypes/_Mono/Entities/Mobs/Player/protogen.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Player/protogen.yml): the visor and the rest of what only a Protogen can do
- [`Resources/Prototypes/_Mono/Entities/Mobs/Species/protogen.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Species/protogen.yml): the creator's doll shows its visor
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): ramstick snacks

<!-- WOLFGATE-GENERATED END -->

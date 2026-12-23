# RaceProtogen

What only a Protogen can do. Every piece is a component on the abstract prototype `WGProtogenBody` (`body.yml`), which
`MobProtogen` inherits. `WGProtogenReadySystem` holds the refusals they share.

- **Visor** (`WGProtogenVisorSystem`): the action opens a wheel of moods (`visor.yml`), one change every 3 seconds. A laugh, a cry, a
  scream or a growl shows for 5 seconds by itself, unless the visor is held blank. The server decides what is shown twice a second
  and sends nothing while a mask, a helmet or a cloak covers the visor. The client puts the colour on the sprite layer of the
  visor marking, so the marking, the saved character and clones keep their own colours. The two visors that can be coloured are
  listed in `body.yml` with the light their dark art needs. Any other head only gets the examine line. Another system adds an effect
  by handling `WGVisorLookEvent`, and asks `IsVisible` before it says anything about the visor.
- **Two halves** (`limbs.yml`): arms, hands, legs and feet are machine limbs, the head and the torso flesh. The limbs use
  `WGProtogenLimbProfile`, the stock machine limb with the pain left on, and `WGProtogenFrameProfile`, which breaks as easily as bone.
  The wounds a machine limb gets hurt less than those of flesh, so `PainSystem.WgProtogenLimbFloor` keeps the lasting pain up by
  the damage in the limb, `WGProtogenLimbSystem` adds the pain of a break, and `AmputationSystem` leaves a bleeding stump on a
  Protogen's arm or leg where a chassis leaves a dry socket. The numbers are on `WGProtogenLimbComponent`.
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

## What asks what a Protogen's limb is made of

| Where | What it reads | What a Protogen's limb gets |
|---|---|---|
| Medicine, topicals, bed and passive healing | the part profile | nothing; the head and the torso as before |
| Coagulants, cryoxadone (`WoundBleedingSystem.ApplyReagentBleeding`) and bone medicine (`MendFractures`) | every wound on the body | skipped by `WGProtogenLimb` |
| Welder, cable, nanite applicator, chassis surgeries, the medical pod | the part profile and `WGInorganicWolfmed` | repaired as any cybernetic limb |
| Infection, dead tissue, scars, burn wounds, gore, wound sounds and looks | `WolfmedWoundTraitSystem.IsOrganic` / `IsMechanical` | a machine's |
| Bleeding | the profile's multiplier | half, and a breach leaks until it is welded |
| Whole-body rules: life, blood, breathing, toxins, the synthetic view, gibs | the torso | flesh, no change |
| Biotype (`SharedWGSyntheticsSystem.IsSynthetic`): lego limbs, chassis panel, bay | the species | organic, no change; a lost limb goes back on by surgery |
| EMP | `CyberneticsComponent` and the profile | what anyone with cybernetic limbs gets, see below |
| Implants, in the creator and by autosurgeon | `CyberneticsComponent`, the damage container | takes those made for machine limbs, at their full price. No implant made for flesh goes in a limb, so no saved choice is lost |
| Gene mutations (`WGAugmentSystem.IsHardware`) | `CyberneticsComponent` | skipped by `WGProtogenLimb`, or no Protogen could have genes, or get its own hand back |
| Bought or free cybernetic limbs, missing limbs, trait limbs | the slot | replace the natural limb as before |
| Clones, saved ships, custom bodies | the prototype ID | the same IDs, so they become machine limbs |
| Price | `StaticPrice`, `PirateBountyItem` | worth nothing, and no bounty |
| Moyo rejection | `CyberneticsComponent` | not rejected |
| Space cleanup (`SpaceCleanupSystem.WGKept`) | `CyberneticsComponent` | swept up like flesh, unless an implant or a paid-for part is in it |

An EMP does to a Protogen what it does to anyone with cybernetic arms and legs. The hands and legs switch off, so the body falls and
drops what it holds. The pulse's own shock damage reaches the limbs a moment later, and `CheckBodyPart` switches them on again:
the hands are back at once. Until the pulse wears off, `BodyPartFunctionalitySystem` still calls the limbs disabled, so work with them is
slow. That reading is stored on each leg and only worked out again when a wound on the leg changes, so the body stays Downed for its
legs after the pulse, until a bit of cable goes on one of them. The head takes pain for each piece of cyberware, up to a limit.

A Protogen with the synthetic biotype has the body of an IPC, so none of this, and no night watch.

Tests: `VisorTest`, `VisorDrawTest`, `HalvesTest`, `NightWatchTest`, `PairedFriendTest`, `RamstickTest`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceProtogen/Halves/WGProtogenLimbSystem.cs`](Halves/WGProtogenLimbSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Pair/WGPairedFriendComponents.cs`](Pair/WGPairedFriendComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Pair/WGPairedFriendSystem.cs`](Pair/WGPairedFriendSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Ramstick/WGRamstickComponents.cs`](Ramstick/WGRamstickComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Ramstick/WGRamstickSystem.cs`](Ramstick/WGRamstickSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Visor/WGProtogenVisorSystem.cs`](Visor/WGProtogenVisorSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Watch/WGNightWatchComponents.cs`](Watch/WGNightWatchComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Watch/WGNightWatchSystem.cs`](Watch/WGNightWatchSystem.cs)
- [`Content.Server/_WG/RaceProtogen/WGProtogenReadySystem.cs`](WGProtogenReadySystem.cs)

### Shared

- [`Content.Shared/_WG/RaceProtogen/Halves/PainSystem.ProtogenLimb.cs`](../../../Content.Shared/_WG/RaceProtogen/Halves/PainSystem.ProtogenLimb.cs)
- [`Content.Shared/_WG/RaceProtogen/Halves/WGProtogenLimbComponent.cs`](../../../Content.Shared/_WG/RaceProtogen/Halves/WGProtogenLimbComponent.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGProtogenVisorComponent.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGProtogenVisorComponent.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorMoodPrototype.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorMoodPrototype.cs)
- [`Content.Shared/_WG/RaceProtogen/Watch/WGNightWatchActionEvent.cs`](../../../Content.Shared/_WG/RaceProtogen/Watch/WGNightWatchActionEvent.cs)

### Client

- [`Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.cs`](../../../Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorMoodWheel.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorMoodWheel.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/HalvesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/HalvesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/NightWatchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/NightWatchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/PairedFriendTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/PairedFriendTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/RamstickTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/RamstickTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceProtogen/body.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/body.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/limbs.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/limbs.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/pair.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/pair.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/ramsticks.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/ramsticks.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/visor.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/visor.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/watch.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/watch.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceProtogen/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/pair.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/pair.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/ramstick.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/ramstick.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/visor.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/visor.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/watch.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/watch.ftl)

## Non-modular edits

- [`Content.Server/Bed/BedSystem.cs`](../../Bed/BedSystem.cs): a Protogen that leaves its sensors awake gives up the sleep bonus
- [`Content.Shared/_Onyx/Wounds/AmputationSystem.cs`](../../../Content.Shared/_Onyx/Wounds/AmputationSystem.cs): a hand torn off a Protogen's arm bleeds, as it did in flesh
- [`Content.Shared/_Onyx/Wounds/PainSystem.cs`](../../../Content.Shared/_Onyx/Wounds/PainSystem.cs): a Protogen's machine limb hurts about as much as flesh
- [`Resources/Prototypes/_Mono/Body/Organs/protogen.yml`](../../../Resources/Prototypes/_Mono/Body/Organs/protogen.yml): takes ramsticks as well as everything else
- [`Resources/Prototypes/_Mono/Body/Parts/protogen.yml`](../../../Resources/Prototypes/_Mono/Body/Parts/protogen.yml): a machine limb that feels pain
- [`Resources/Prototypes/_Mono/Entities/Mobs/Player/protogen.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Player/protogen.yml): the visor and the rest of what only a Protogen can do
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): ramstick snacks

<!-- WOLFGATE-GENERATED END -->

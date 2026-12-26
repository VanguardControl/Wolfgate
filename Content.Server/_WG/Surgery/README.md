# Surgery

State-driven surgery, reproducing /tg/station's surgical gameplay on Wolfgate's anatomy. A body part carries
an anatomical surgical state (skin cut or open, vessels clamped, bone sawed or drilled, organs incised, cavity
widened, and so on). Holding a tool and using it on a patient offers the operations the patient's actual state
permits: one available operation starts immediately, and several open the radial wheel. The old fixed step
window is gone; operations are available because the body is in the right condition, not because the surgeon
reached a numbered step.

Entry points: `SurgicalOperationSystem` (availability, do-after, failure, effects), `SharedSurgicalOperationSystem`
(state gates and radial options), `SurgicalSiteSystem` (part state), `OperatingComputerSystem` and
`OperatingComputerWindow` (patient monitoring and operation catalog). Legacy surgery and step prototypes remain
the effect layer, so every existing Wolfgate wound, organ, limb and synthetic procedure keeps its behaviour.

## How it works

- `SurgicalSiteComponent` caches the part's state; the surgical marker components (`IncisionOpen`, `SkinRetracted`,
  `BleedersClamped`, `RibcageSawed`, `InternalBleedersClamped`, plus the new `BoneDrilled`, `CavityWidened`,
  `PlasticApplied` and `ProstheticUnsecured`) remain the authority. A part that lacks skin, bones or vessels
  reports the matching states as already present, so a skeleton skips the incision and a slime skips sawing.
- Each `surgicalOperation` prototype names the legacy surgery providing its conditions and the step providing its
  effects, plus its state gate, accepted tools (including ghetto substitutes and their speed penalties), time and
  flags. The generic operations cover incision, retraction, clamping, sawing, drilling, organ incision, organ
  manipulation, closing, bone repair and the mechanical equivalents.
- `python Tools/_WG/Surgery/generate_operations.py` derives one operation per procedure-specific legacy step from
  the legacy surgery and step prototypes. Steps already covered generically (organ insertion and removal, the
  per-surgery seal-wound steps) are skipped so the wheel does not repeat them. Run it after editing a legacy surgery.
- The operating computer tracks the patient buckled to an adjacent operating table and publishes vitals, the
  selected zone's surgical state and every operation the state permits. It opens on a hand click or with a
  surgical tool; the table itself has no UI. Its resizable window shows vitals and possible operations in
  side-by-side blocks, a paginated operation catalogue with organic/mechanical filtering defaulted to the
  patient's type, and a research server selector window. Only operations marked `Locked` need the station to
  research the technology named in a `surgicalResearch` prototype; basic operations such as `WGInciseSkin` stay
  available.
- Sawing or drilling a bone leaves a sawed-bone injury that the health analyzer reports and that only mending the
  bone clears, so closing the skin over unfixed bone leaves the injury on the patient. Tending an arm also treats
  its hand, and tending a leg also treats its foot, for both availability and the tend pass itself.

## Compatibility notes

- The legacy step-selection message still starts the equivalent state-driven operation, so the autodoc and older
  internal callers keep working without a second execution engine. The old step window itself (SurgeryWindow,
  SurgeryStepButton) was removed; SurgeryBui keeps its registered name but now opens the radial.
- Detached-limb surgery is limited to operations flagged `NoPatient`; the radial itself opens on a patient.
- The radial is a skin-styled ring of sector buttons, at most eight slots at once, with the rest on further pages
  (the tg next-page sprite), so a deep anatomical state never produces an unreadably large wheel.
- A missing limb is replaced the tg way: open the torso (skin cut, retracted and bleeders clamped), then use the
  detached limb on the patient while targeting the torso. Reattaching clears the stump's amputation-consequence
  wound instead of requiring a separate repair procedure first.
- Organ insertion and removal go through the single generic organ-manipulation operation: the radial shows one
  slice, and choosing it opens a small organ list with OK and Cancel. A reattached limb or organ is secured as
  soon as the insertion operation completes; because the per-surgery seal-wound steps are not generated, close
  the site afterwards with `WGMendSkin` to seal the incision. The autodoc keeps calling the legacy surgery and
  step prototypes directly, so it needs no changes.
- Cavity widening and closing are not offered at present: the chest cavity state and its marker still exist for
  legacy compatibility, but nothing sets it.
- A procedure's last generated step ends its Wolfmed "in progress" listing instead of waiting for the skipped
  legacy closing step, so stopping internal bleeding or extracting embedded objects removes those slices as soon
  as the part no longer has the wound or object.
- The operating computer keeps its shell while state updates arrive: the active page is refreshed, the
  possible-operations and catalog scroll positions are preserved, and the organic/mechanical filters apply in
  place instead of blocking incompatible operations. Its possible-operations list also checks each operation's
  body part and zone, so an open torso does not list head or limb procedures.
- Advanced tg operations without a Wolfgate equivalent yet (lobotomy, pacify, brainwash, revival, autopsy,
  dentals, plastic surgery naming, bioware, xeno surgery) are not shipped. The framework supports them; they need
  Wolfgate-side effects before they can be added honestly.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Surgery/OperatingComputerSystem.cs`](OperatingComputerSystem.cs)
- [`Content.Server/_WG/Surgery/SurgicalOperationSystem.cs`](SurgicalOperationSystem.cs)

### Shared

- [`Content.Shared/_WG/Surgery/OperatingComputerComponent.cs`](../../../Content.Shared/_WG/Surgery/OperatingComputerComponent.cs)
- [`Content.Shared/_WG/Surgery/SharedSurgerySystem.Cavity.cs`](../../../Content.Shared/_WG/Surgery/SharedSurgerySystem.Cavity.cs)
- [`Content.Shared/_WG/Surgery/SharedSurgicalOperationSystem.cs`](../../../Content.Shared/_WG/Surgery/SharedSurgicalOperationSystem.cs)
- [`Content.Shared/_WG/Surgery/SurgeryMarkers.cs`](../../../Content.Shared/_WG/Surgery/SurgeryMarkers.cs)
- [`Content.Shared/_WG/Surgery/SurgeryState.cs`](../../../Content.Shared/_WG/Surgery/SurgeryState.cs)
- [`Content.Shared/_WG/Surgery/SurgicalAnatomyPrototype.cs`](../../../Content.Shared/_WG/Surgery/SurgicalAnatomyPrototype.cs)
- [`Content.Shared/_WG/Surgery/SurgicalCavityHelper.cs`](../../../Content.Shared/_WG/Surgery/SurgicalCavityHelper.cs)
- [`Content.Shared/_WG/Surgery/SurgicalOperationDoAfterEvent.cs`](../../../Content.Shared/_WG/Surgery/SurgicalOperationDoAfterEvent.cs)
- [`Content.Shared/_WG/Surgery/SurgicalOperationEvents.cs`](../../../Content.Shared/_WG/Surgery/SurgicalOperationEvents.cs)
- [`Content.Shared/_WG/Surgery/SurgicalOperationPrototype.cs`](../../../Content.Shared/_WG/Surgery/SurgicalOperationPrototype.cs)
- [`Content.Shared/_WG/Surgery/SurgicalResearchPrototype.cs`](../../../Content.Shared/_WG/Surgery/SurgicalResearchPrototype.cs)
- [`Content.Shared/_WG/Surgery/SurgicalSiteComponent.cs`](../../../Content.Shared/_WG/Surgery/SurgicalSiteComponent.cs)
- [`Content.Shared/_WG/Surgery/SurgicalSiteSystem.cs`](../../../Content.Shared/_WG/Surgery/SurgicalSiteSystem.cs)
- [`Content.Shared/_WG/Surgery/WGSurgeryAffixOnCloseComponent.cs`](../../../Content.Shared/_WG/Surgery/WGSurgeryAffixOnCloseComponent.cs)
- [`Content.Shared/_WG/Surgery/WGSurgeryAffixSystem.cs`](../../../Content.Shared/_WG/Surgery/WGSurgeryAffixSystem.cs)

### Client

- [`Content.Client/_WG/Surgery/BodyZoneSelectorControl.cs`](../../../Content.Client/_WG/Surgery/BodyZoneSelectorControl.cs)
- [`Content.Client/_WG/Surgery/OperatingComputerBui.cs`](../../../Content.Client/_WG/Surgery/OperatingComputerBui.cs)
- [`Content.Client/_WG/Surgery/OperatingComputerServerWindow.cs`](../../../Content.Client/_WG/Surgery/OperatingComputerServerWindow.cs)
- [`Content.Client/_WG/Surgery/OperatingComputerWindow.xaml`](../../../Content.Client/_WG/Surgery/OperatingComputerWindow.xaml)
- [`Content.Client/_WG/Surgery/OperatingComputerWindow.xaml.cs`](../../../Content.Client/_WG/Surgery/OperatingComputerWindow.xaml.cs)
- [`Content.Client/_WG/Surgery/OrganSelectionWindow.xaml`](../../../Content.Client/_WG/Surgery/OrganSelectionWindow.xaml)
- [`Content.Client/_WG/Surgery/OrganSelectionWindow.xaml.cs`](../../../Content.Client/_WG/Surgery/OrganSelectionWindow.xaml.cs)
- [`Content.Client/_WG/Surgery/SurgicalRadialBui.cs`](../../../Content.Client/_WG/Surgery/SurgicalRadialBui.cs)
- [`Content.Client/_WG/Surgery/SurgicalRadialButton.cs`](../../../Content.Client/_WG/Surgery/SurgicalRadialButton.cs)
- [`Content.Client/_WG/Surgery/SurgicalRadialMenu.xaml`](../../../Content.Client/_WG/Surgery/SurgicalRadialMenu.xaml)
- [`Content.Client/_WG/Surgery/SurgicalRadialMenu.xaml.cs`](../../../Content.Client/_WG/Surgery/SurgicalRadialMenu.xaml.cs)
- [`Content.Client/_WG/Surgery/WGSurgeryControls.cs`](../../../Content.Client/_WG/Surgery/WGSurgeryControls.cs)
- [`Content.Client/_WG/Surgery/WGSurgeryTheme.cs`](../../../Content.Client/_WG/Surgery/WGSurgeryTheme.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Surgery/OperatingComputerTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Surgery/OperatingComputerTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Surgery/SurgeryOperationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Surgery/SurgeryOperationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Surgery/SurgeryUiTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Surgery/SurgeryUiTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Surgery/SurgicalToolGateTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Surgery/SurgicalToolGateTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Surgery/anatomy.yml`](../../../Resources/Prototypes/_WG/Surgery/anatomy.yml)
- [`Resources/Prototypes/_WG/Surgery/legacy_operations.yml`](../../../Resources/Prototypes/_WG/Surgery/legacy_operations.yml)
- [`Resources/Prototypes/_WG/Surgery/operating_computer.yml`](../../../Resources/Prototypes/_WG/Surgery/operating_computer.yml)
- [`Resources/Prototypes/_WG/Surgery/operations.yml`](../../../Resources/Prototypes/_WG/Surgery/operations.yml)
- [`Resources/Prototypes/_WG/Surgery/research.yml`](../../../Resources/Prototypes/_WG/Surgery/research.yml)
- [`Resources/Prototypes/_WG/Surgery/surgeries.yml`](../../../Resources/Prototypes/_WG/Surgery/surgeries.yml)
- [`Resources/Prototypes/_WG/Surgery/surgery_steps.yml`](../../../Resources/Prototypes/_WG/Surgery/surgery_steps.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Surgery/legacy_operations.ftl`](../../../Resources/Locale/en-US/_WG/Surgery/legacy_operations.ftl)
- [`Resources/Locale/en-US/_WG/Surgery/surgery.ftl`](../../../Resources/Locale/en-US/_WG/Surgery/surgery.ftl)

### Textures

- [`Resources/Textures/_WG/Surgery/BodyZones/ATTRIBUTION.md`](../../../Resources/Textures/_WG/Surgery/BodyZones/ATTRIBUTION.md)
- [`Resources/Textures/_WG/Surgery/BodyZones/attributions.yml`](../../../Resources/Textures/_WG/Surgery/BodyZones/attributions.yml)
- [`Resources/Textures/_WG/Surgery/BodyZones/base.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/base.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/chest.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/chest.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/eyes.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/eyes.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/groin.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/groin.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/head.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/head.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/l_arm.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/l_arm.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/l_foot.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/l_foot.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/l_hand.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/l_hand.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/l_leg.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/l_leg.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/mouth.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/mouth.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/r_arm.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/r_arm.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/r_foot.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/r_foot.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/r_hand.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/r_hand.png)
- [`Resources/Textures/_WG/Surgery/BodyZones/r_leg.png`](../../../Resources/Textures/_WG/Surgery/BodyZones/r_leg.png)
- [`Resources/Textures/_WG/Surgery/RadialIcons.rsi/`](../../../Resources/Textures/_WG/Surgery/RadialIcons.rsi/)
- [`Resources/Textures/_WG/Surgery/RadialUI.rsi/`](../../../Resources/Textures/_WG/Surgery/RadialUI.rsi/)

### Tools

- [`Tools/_WG/Surgery/generate_operations.py`](../../../Tools/_WG/Surgery/generate_operations.py)

## Non-modular edits

- [`Content.Client/_Shitmed/Medical/Surgery/SurgeryBui.cs`](../../../Content.Client/_Shitmed/Medical/Surgery/SurgeryBui.cs)
  - the step window is now the radial
  - the registered type is the radial wheel's client half.
- [`Content.Server/_Shitmed/Medical/Surgery/SurgerySystem.cs`](../../_Shitmed/Medical/Surgery/SurgerySystem.cs): replaced by the state-driven radial
- [`Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.Steps.cs`](../../../Content.Shared/_Shitmed/Surgery/SharedSurgerySystem.Steps.cs)
  - replaces the step-selection UI
  - caller-validated tools skip the step's list
  - a caller-validated quality substitute still gets the used tool's end sound.
  - an arm tends its hand too, and a leg its foot; wounds with no damage left still close.
  - validate the item and move it out of its hand or tray cleanly.
  - read the part's own item slot without assuming it was duplicated client-side.
- [`Content.Shared/_Shitmed/Surgery/Steps/SurgeryCanPerformStepEvent.cs`](../../../Content.Shared/_Shitmed/Surgery/Steps/SurgeryCanPerformStepEvent.cs): caller-validated tools
- [`Content.Shared/_Shitmed/Surgery/SurgeryStepEvent.cs`](../../../Content.Shared/_Shitmed/Surgery/SurgeryStepEvent.cs): caller-validated tools
- [`Content.Shared/Containers/ItemSlot/ItemSlotsComponent.cs`](../../../Content.Shared/Containers/ItemSlot/ItemSlotsComponent.cs)
  - the torso cavity is filled through surgery, not generic item insertion
  - the torso cavity is surgery-only
- [`Content.Shared/Containers/ItemSlot/ItemSlotsSystem.cs`](../../../Content.Shared/Containers/ItemSlot/ItemSlotsSystem.cs): the torso cavity is surgery-only
- [`Resources/Prototypes/_Onyx/Wounds/wounds.yml`](../../../Resources/Prototypes/_Onyx/Wounds/wounds.yml): a bone sawed open during surgery, removed only by mending it.
- [`Resources/Prototypes/_Shitmed/Entities/Surgery/surgery_steps.yml`](../../../Resources/Prototypes/_Shitmed/Entities/Surgery/surgery_steps.yml)
  - health analyzer feedback for sawed bones
  - prying the ribs open is still a sawed-bone injury
  - mending the bone clears the sawed-bone injury
  - a reattached limb is secured immediately; closing the skin only seals the incision.
- [`Resources/Prototypes/Body/Parts/base.yml`](../../../Resources/Prototypes/Body/Parts/base.yml): the cavity is surgery-only; clicking an item on a torso never inserts it.
- [`Resources/Prototypes/Recipes/Lathes/Packs/medical.yml`](../../../Resources/Prototypes/Recipes/Lathes/Packs/medical.yml)
  - the operating computer board prints beside the basic surgical tools
  - the operating computer board prints with the other medical boards

<!-- WOLFGATE-GENERATED END -->

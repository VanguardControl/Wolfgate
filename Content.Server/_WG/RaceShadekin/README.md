# RaceShadekin

What Shadekin do with the dark. Each part is a component on `BaseMobShadekin`. None of them measures light: they read the
state `ShadekinSystem` works out once a second (`ShadekinComponent.CurrentState`). That system asks
`WGShadekinShadeSystem` for what lamps alone don't tell it.

## The dark heals

Every Shadekin heals 0.18 a second of each brute and burn type but acid in real darkness, wounds included. It is the
`ShadekinRegenerationComponent` that the Dark Healing trait gave, now on the race.

- Darkness ends at 0.4 light exposure, about five tiles from one light tube. Open daylight counts as Annoying.
- Extreme Dark Healing costs 3 points and replaces the component with one of 0.36 a second that also heals acid, poison
  and radiation.
- Dark Healing is retired, and the two stronger light sensitivity traits are closed to the race: `ShadekinSystem` does
  the race's own light effects, so they gave points for nothing. A character saved with one of them joins as before. The
  character creator takes it off and says why (`SpeciesLostReason`, module `Traits`).

## Snuff a Lamp

An action that puts one wall lamp out for 45 seconds. Each minute in darkness gives a charge, up to three, and annoying
or brighter light takes one every 30 seconds.

- The hand stays on the lamp for 2 seconds, which everyone near sees and hears: it crackles and flickers. It needs an
  empty hand and doesn't work under a cloak. One Shadekin can have one lamp out at a time.
- `WGSnuffLampComponent.Lamps` lists the lamps it works on by exact prototype: signs, floor lights, landing lights and
  emergency lights share parents with wall lamps.
- The lamp's switch is never changed. `WGSnuffedLampComponent` holds it dark in `SharedPoweredLightSystem.UpdateLight`,
  and isn't saved with a ship. Anyone can take it off with an empty-hand touch. Each lamp put out is in the admin log.

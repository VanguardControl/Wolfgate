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

## A Hand in the Dark

A Shadekin standing in darkness holds out a hand to one person in reach, who has 20 seconds to take it (`PlayerAsk`).
While the hands hold, the guest sees dimly in the dark and the Shadekin leads them at a walk.

- It is an ordinary pull with the guest's hand taken as well (`WGDarkHandSystem`). Both need a free hand. Whatever ends a
  pull ends it: letting go, a shove, or the guest walking off by themselves.
- It also ends when either is hit by something, when either draws a gun or a heavy melee weapon or goes into combat mode,
  and when the light on the Shadekin goes above Low. At Low the guest sees nothing extra, as the Shadekin doesn't.
- The sight is a `NightVisionComponent` lent to the guest, at 0.06 light where a Shadekin has 0.15. Someone who has one
  already keeps their own.

## Dusk lamps

A violet tube or bulb for an ordinary fixture. One sheet of glass and one of steel make an empty one in the crafting
menu. Used in hand, it takes 10u of its maker's blood, which has to be a Shadekin's (`DarkBlood`).

- It lights 5 tiles. Wherever it reaches it counts as 1 light exposure (`WGDuskBulbComponent`), so Low: night vision and
  healing stop. Dusk lamps never add up, with each other or with other lamps, so they can't push anyone past Low.
- `ShadekinSystem.GetLightExposure` asks for it as it goes over the lamps in reach; there is no scan of its own.

## Shade Hood

A recoloured Abyss hooded cloak, sold by the ClothesMate. The cloak takes the neck slot and its hood the head slot. The
hood takes 2 seconds to pull up (`WGShadeHoodSystem`) and comes down at once.

- On a Shadekin, the light counts as one step weaker while the hood is up, so High feels like Annoying. Low stays Low: a
  hood under a lamp isn't darkness, or the lamp would no longer stop the healing.
- The eyes are covered, so night vision of any kind is off and the Shadekin can't lead anyone through the dark.
- It has no armour. On any other race it is only a hood.

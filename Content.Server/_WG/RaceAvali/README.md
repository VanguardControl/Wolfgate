# RaceAvali

What Avali can do that other races can't. Each part is a component on `BaseMobAvali`. Their feathers, flight settings
and organs are in `Avali`, the dishes in `AvaliCuisine`, and the nanite shell itself in the ported stasis systems.

## Served cold (`ServedCold`)

A finished Avali dish (`WGFoodAvaliDish`) chills after 60 seconds in a fridge or freezer, on snow or ice, or in freezing
air, and keeps it for 3 minutes elsewhere. Eaten chilled, it holds an Avali near 15 below for 5 minutes, which is under
the line its blood needs to recover. The blood still needs protein. Anyone else gets 3 seconds of brain freeze.

- It takes the one meal slot of `WGMealSystem` with the trait `Chilled`, so any other meal ends it.
- `WGServedColdSystem` lowers the body's own `NormalBodyTemperature` meanwhile and puts it back after. Anything that
  brings a body to its normal temperature, such as a warm drink, then aims for the lower one too.
- A body over 285 K gets no cooling from it, so it is no help in a fire.

## Room for one more (`SharedShell`)

An Avali that closes its shell while carrying someone takes them in. Someone awake is asked first, with 10 seconds to
accept; using the action again goes in alone. The guest's bleeding is held, they chill to 265 K unless they are Avali,
and nothing mends them.

- The time limit, the wait and the mending stay with `StasisSystem` and `WolfmedStasisSystem`. This only listens to their
  events: any end of the stasis lets the guest out.
- The guest leaves by walking or by clicking the alert. An unconscious one can be pulled out by anyone in 5 seconds.
- A hit of more than 20 damage breaks a shared shell. If the Avali is deleted or turned into something else, the guest is
  put on the floor first.

## Pack braid (`PackBraid`)

Cloth or cable used on a feather weaves the given feathers in reach into a braid: two to four people, one feather each.
A feather is given if its owner preened it out themselves (`WGGivenFeatherComponent`), so one torn out in a fight never
names anybody. Clicking someone without feathers with the braid offers them a strand. It can be worn on the neck or
head, burns, and comes apart under a blade. The pack's name is read from the members' names (`WGPackNames`).

The sprite is the feather art, stacked and tinted. A sprite of its own is wanted.

## The long glide (`LongGlide`)

An action readies the wings. While it is on, a fall becomes a glide: a level every 6 seconds, always forward at walking
speed, steered with the movement keys, hands useless. Off, which is the default, a fall is a fall.

- `WGGlideSystem` works on the z-level physics directly and only for `WGGlideComponent`. The flight shared with other
  races isn't changed. `WGGlideFlightSystem` turns a flight into a glide just before the stamina runs out.
- A hit in the air, or using the action, folds the wings for 5 seconds.
- Hardsuits, modsuit plating, clothing that slows its wearer below 85% and a carried person are too heavy.
- Water or something solid under the landing trips the glider.

## Ears up

The `Vigil` module with ripples, a range of 8 tiles and shut eyes. See its README.

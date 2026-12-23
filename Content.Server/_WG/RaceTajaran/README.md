# RaceTajaran

What a Tajaran does as a cat of the caravans. Each part is a component on `BaseMobTajaran`, so any body can be given one.

- **Own eyes** (`WGEyeShine`, `WGEyeShineSystem`): the night vision on the mob is one clear picture in silver. The free
  quirk `WGGoldenNightEyes` recolors it through `WGEyeShineTint`. While it is on, the eyes shine in a light the body
  doesn't carry itself, for anyone within 8 tiles in front, and a flash blinds for 1.5 times as long. The client works the
  shine out five times a second for bodies with the component, and draws it as an unshaded layer over the eyes.
- **Caravan signs** (`WGCaravanScratcher`, `WGCaravanSignSystem`): right-click a wall, rock or shut door. The signs are
  `wgCaravanSign` prototypes and there is no free text.
- **Guest tea** (`WGTeaHost`, `WGGuestTeaSystem`): caravan tea is brewed with the Cooking module. A cup taken through
  `WGItemOfferSystem` and drunk makes the drinker the pourer's guest.
- **Snow and sand bath** (`WGDustBath`, `WGDustBathSystem`): an action for snow, sand or ash on a world. The kinds of
  ground are `wgDustGround` prototypes.

## Eyes

`lightingColor` and the amplification are those of the third and fourth generation goggles, so the dark is lit no
better. What changed is the edge: the goggles draw four round lenses, and this draws one that is wider than the screen, as
the Tapetum implant does. Goggles have no price of their own; this has two.

`FlashDurationMultiplierEvent` isn't raised by the flash system, so the longer blindness is added after the flash, as the
Moyo's is. The slowdown keeps its length.

## Signs

A sign is `WGScratchedSurfaceComponent` on the wall itself, not an entity. It goes when the wall does, moves with a ship,
and is never saved. Each player has five whatever body they are in, a surface holds one, a ship with a deed holds
`MaxPerShip` and any other place `MaxPerPlace`. Making and removing one is logged as `CrayonDraw` at low impact, with the
player, the sign, the surface and where it is. An admin can also read `Maker` on the surface with View Variables, and
removing the component removes the sign.

Readers are those with the scratcher component and those who speak one of the languages listed in the system. An ID that
doesn't exist here is harmless in that list, so a renamed language only has to be added.

A welder takes a sign off from the right-click menu only. A click with one would otherwise start on the scratches when
someone wants to weld a door or a hull.

## Guest tea

The shared pot's comfort goes through `WGMealSystem.ShareGuestTea`, with the same amount, cap and two minute limit as
sharing a cup. The wait for the next guest belongs to the player. The mark belongs to the body that drank, so it doesn't
follow a player to another character, and it isn't shown while the guest's face is covered.

## Bath

It takes off water and fresh blood on the outermost layer (`WGCoatingSystem.RubOffFresh`), and nothing else. Acid, fuel,
dried blood, bloody soles, `ForensicsComponent` and scents are left alone. A bath isn't a wash, so it must not raise the
Vulpkanin nose's `WGScentWashedEvent`: a bather's trail goes on, and a tracker can still follow it from where they rolled.

It says nothing about how warm the fur is. It sets `Wetness` to zero, as a fire does in time, and snow only takes heat from
a body over its normal temperature. Both hold whatever insulation or cold damage a Tajaran has.

The signs are crayon decal sprites and the bath's mark is the crayon splatter, all recolored. The herbs are the dried tea
leaves, recolored.

## Working around a ship (draft)
wg-protean-work-held = You can't move enough of yourself for that.
wg-protean-work-far = That is out of reach.

## Plug a breach (draft)
ent-ActionWGProteanPlug = Plug a breach
    .desc = Pour part of yourself over a hole in the hull, or against a side that is open to space. It holds air for ten minutes or until plating goes over it. Costs 15 mass. Use it on a patch to draw it back in for 10.
wg-protean-patch-name = grey patch
ent-WGProteanPatch = grey patch
    .desc = Grey sludge stretched tight over a breach. It gives a little underfoot.
wg-protean-plug-planet = There is no space on the other side of the ground.
wg-protean-plug-sound = Nothing is getting out here.
wg-protean-plug-edge = There isn't enough hull around that to hold on to.
wg-protean-plug-start = { $name } leans over the breach, and grey sludge runs out to meet the edges.
wg-protean-plug-done = Part of you sets hard. It holds.
wg-protean-patch-examine = It will hold for { $minutes ->
        [one] about a minute.
       *[other] about { $minutes } minutes.
    } Plating can go straight over it.
wg-protean-patch-failing = The grey patch is going thin. It won't hold much longer.
wg-protean-patch-gone = The grey patch lets go.
wg-protean-patch-verb = Draw it back in
wg-protean-patch-taken = You take back what you left there.

## Feel it out (draft)
ent-ActionWGProteanFeel = Feel it out
    .desc = Lay a hand on a door to feel for air and footsteps on the far side, or on an item to feel what it is made of and how much of you it would make. Costs nothing. Anyone standing still goes unnoticed.
wg-protean-feel-others = { $name } lays a hand flat on { THE($thing) } and goes still.
wg-protean-feel-someone = Warm, and it moves by itself. That is someone.
wg-protean-feel-air-none = There is no air on the far side.
wg-protean-feel-air-thin = The air on the far side is thin.
wg-protean-feel-air-good = There is air on the far side.
wg-protean-feel-air-hot = The air on the far side is burning.
wg-protean-feel-steps-none = Nobody is moving there.
wg-protean-feel-steps-one = Someone is moving there. Just one.
wg-protean-feel-steps-few = Two or three of them are moving there.
wg-protean-feel-steps-many = You lose count of the footsteps.
wg-protean-feel-item = Made of { $materials }. It would come to about { $mass } mass.
wg-protean-feel-item-poor = Made of { $materials }. Hardly a mouthful.
wg-protean-feel-food = Food. You could have it for the taste.
wg-protean-feel-nothing = There is nothing in it you can use.

## Eating the furniture (draft)
ent-ActionWGProteanEat = Eat
    .desc = Eat metal within reach: loose material, or furniture and dead machines a bite at a time. Walls, windows, doors, consoles and anything in use are off the menu. On a ship that isn't yours, everyone aboard will hear it.
wg-protean-eat-verb = Take a bite
wg-protean-eat-start = { $name } spreads a grey hand over { THE($thing) }, and it starts to creak.
wg-protean-eat-self = You bite into { THE($thing) }.
wg-protean-eat-gone = You finish { THE($thing) }. Not a screw left.
wg-protean-eat-heard = The whole ship heard that.
wg-protean-eat-aboard = Metal shrieks somewhere aboard. Something is eating the ship.
wg-protean-eat-refuse = That isn't on the menu.
wg-protean-eat-refuse-used = Someone is using that.
wg-protean-eat-refuse-locked = It is locked, and you can't tell what is inside.
wg-protean-eat-refuse-station = That belongs to the people who run this place. They count the chairs.
wg-protean-bitten-little = Something has taken a bite out of it.
wg-protean-bitten-half = About half of it has been eaten. The edges are smooth.
wg-protean-bitten-most = Most of it has been eaten. What is left hardly stands.

## Fold down (draft)
ent-ActionWGProteanFold = Fold down
    .desc = Fold into your seed so someone can carry you. You stay awake in there and can whisper. Your clothes and what you carry drop. You keep your mass and your injuries, and standing up again costs 10 mass. You need 25 to do it.
ent-ActionWGProteanUnfold = Stand up
    .desc = Grow your body back out of your seed. It takes five seconds and 10 mass.
wg-protean-fold-start = { $name } starts folding in on themselves.
wg-protean-fold-self = You are your seed. You can hear everything, and you can whisper.
wg-protean-fold-thin = There isn't enough of you to stand up again after.
wg-protean-fold-pet = Call your pet back first.
wg-protean-fold-shut = You are shut in. There is no room to stand up.
wg-protean-folded-examine = Someone is awake in there. They folded down by choice.
wg-protean-folded-alert-name = Folded down
wg-protean-folded-alert-desc = You are in your seed by choice, with all your mass. No clock is running. Stand up whenever you like.

## What hunger says, to itself (draft)
wg-protean-hunger-railing = That railing would go down easily.
wg-protean-hunger-table = Four legs. A table can stand on three. I'm nearly sure.
wg-protean-hunger-chair = Nobody is sitting in { THE($thing) }. Nobody has to find out.
wg-protean-hunger-locker = The locker sounds hollow. So do I.
wg-protean-hunger-rack = A rack is mostly holes. That makes it a snack.
wg-protean-hunger-machine = { CAPITALIZE(THE($thing)) } is humming. I used to hum like that, when I was full.
wg-protean-hunger-window = Windows are only crackers. No. Not the windows.
wg-protean-hunger-door = That is a lot of door for one doorway.
wg-protean-hunger-sheets = They stack them like pancakes and expect me to walk past.
wg-protean-hunger-gun = Somebody put { THE($thing) } down. It is steel all the way through. I checked, from here.
wg-protean-hunger-tool = Whoever left { THE($thing) } out doesn't love it the way I would.
wg-protean-hunger-person = They have a filling. Upper left. I'm not going to do anything about it.
wg-protean-hunger-idle-wall = I could eat this wall. I won't. I'd like someone to know that I could.
wg-protean-hunger-idle-spoon = I keep thinking about spoons.
wg-protean-hunger-idle-bolts = Everything here is bolted down. That is only packaging.
wg-protean-hunger-idle-floor = How much floor do people really use?

## What things taste of, the first time each round (draft)
wg-protean-taste-steel = Steel. Plain and filling, like bread.
wg-protean-taste-glass = Glass. All crunch and no supper.
wg-protean-taste-plasteel = Plasteel. You have to chew it. Worth it.
wg-protean-taste-silver = Silver. Cold, and a bit pleased with itself.
wg-protean-taste-gold = Gold. Soft as butter. It gets everywhere.
wg-protean-taste-plasma = Plasma. Far too spicy. You will do this again.
wg-protean-taste-uranium = Uranium. Warm going down. Still warm. Still warm.
wg-protean-taste-plastic = Plastic. It squeaks, and then it's gone, and you feel no better.
wg-protean-taste-wood = Wood. So this is salad.

## Telling people what it eats (draft)
wg-protean-first-spawn = You eat metal. Ten sheets are in your harness.
wg-protean-examine-feed = They eat metal. A sheet, an ingot or a lump of ore will do.
wg-protean-examine-treat = A bruise pack works on them as it would on anyone.
wg-protean-rig-strip-search = That is part of them. It does not come off. Cuff them to search it.

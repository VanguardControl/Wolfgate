# The Player Panel's Inventory tab

wg-player-panel-section-inventory = Inventory

## Picking and moving
wg-player-panel-inventory-hint = Pick a slot or a thing to see what can be done with it. Drag a thing to move it: onto a slot, a bag, the floor or your own hands.
wg-player-panel-inventory-empty = Empty
wg-player-panel-inventory-amount = { $item } ({ $amount })
wg-player-panel-inventory-floor-tooltip = Drop a thing here to put it on the floor beside them.
wg-player-panel-inventory-you-tooltip = Drop a thing here to take it yourself. It goes into your free hand, or beside your ghost.
wg-player-panel-inventory-to-floor = Put on the Floor
wg-player-panel-inventory-move = Move
wg-player-panel-inventory-take = Take It Yourself
wg-player-panel-inventory-take-tooltip = It goes into your free hand, or beside your ghost.
wg-player-panel-inventory-force = Force Off
wg-player-panel-inventory-force-tooltip = Takes it off although the game says it stays, and puts it on the floor.
wg-player-panel-inventory-force-warning = The game keeps this on them for a reason. Some things are destroyed when they are torn off.
wg-player-panel-inventory-give = Give a Thing
wg-player-panel-inventory-swap = Swap for Another
wg-player-panel-inventory-put-in = Put a Thing In
wg-player-panel-inventory-delete = Delete
wg-player-panel-inventory-delete-warning = It is gone for good, with everything in it.
wg-player-panel-inventory-charge = Charge
wg-player-panel-inventory-pick-title = Give a Thing: { $place }

## Outfits
wg-player-panel-inventory-dress = Dress as Outfit
wg-player-panel-inventory-dress-confirm = Dress Them
wg-player-panel-inventory-dress-tooltip = Puts a whole outfit on them, ID included. Their own things go into a bag at their feet.
wg-player-panel-inventory-loadout = Give Back Loadout
wg-player-panel-inventory-loadout-tooltip = What they picked for their character, without a new ID or money. A window asks whether they pay for it.
wg-player-panel-inventory-strip = Strip All to a Bag
wg-player-panel-inventory-strip-tooltip = Puts everything they wear and hold into a bag at their feet.
wg-player-panel-inventory-save = Save This Outfit
wg-player-panel-inventory-save-tooltip = Remembers what they wear until the end of the shift, without the ID and without what is in the bags.
wg-player-panel-inventory-wear = Wear Saved Outfit
wg-player-panel-inventory-wear-tooltip = Gives them new copies of the { $count ->
    [one] piece
   *[other] { $count } pieces
} { $by } saved at { $time }. What they still wear of it stays, and what is in the way goes into a bag at their feet.

## What they carry
wg-player-panel-inventory-heading-carried = Bags
wg-player-panel-inventory-search = Search all they carry
wg-player-panel-inventory-open = Open
wg-player-panel-inventory-close = Close
wg-player-panel-inventory-floor = On the Floor
wg-player-panel-inventory-floor-note = Within two metres of them
wg-player-panel-inventory-count = { $count } inside
wg-player-panel-inventory-detail = { $place }, { $count } inside
wg-player-panel-inventory-nothing = Nothing.
wg-player-panel-inventory-more = Show more ({ $count } left)
wg-player-panel-inventory-more-not-listed = { $count } more aren't listed. Search for them by name.
wg-player-panel-inventory-no-hits = Nothing they carry matches.
wg-player-panel-inventory-more-hits = { $count } more match. Type more of the name.
wg-player-panel-inventory-path = { $outer } > { $inner }
wg-player-panel-inventory-free-module = Free Module Slot
wg-player-panel-inventory-parts = Modules { $count } of { $max }, Cell, Brain
wg-player-panel-inventory-parts-charged = Modules { $count } of { $max }, Cell { $charge }%, Brain

## Places
wg-player-panel-inventory-place-implant = Implant
wg-player-panel-inventory-place-module = Module
wg-player-panel-inventory-place-cell = Power Cell
wg-player-panel-inventory-place-brain = Brain
wg-player-panel-inventory-place-floor = the floor
wg-player-panel-inventory-hand-left = Left Hand
wg-player-panel-inventory-hand-right = Right Hand
wg-player-panel-inventory-hand-middle = Hand
wg-player-panel-inventory-slot-shoes = Shoes
wg-player-panel-inventory-slot-jumpsuit = Jumpsuit
wg-player-panel-inventory-slot-outerclothing = Suit
wg-player-panel-inventory-slot-gloves = Gloves
wg-player-panel-inventory-slot-neck = Neck
wg-player-panel-inventory-slot-neck2 = Neck, Second
wg-player-panel-inventory-slot-neck3 = Neck, Third
wg-player-panel-inventory-slot-mask = Mask
wg-player-panel-inventory-slot-eyes = Eyes
wg-player-panel-inventory-slot-ears = Ears
wg-player-panel-inventory-slot-head = Head
wg-player-panel-inventory-slot-pocket1 = Left Pocket
wg-player-panel-inventory-slot-pocket2 = Right Pocket
wg-player-panel-inventory-slot-suitstorage = Suit Storage
wg-player-panel-inventory-slot-id = ID
wg-player-panel-inventory-slot-belt = Belt
wg-player-panel-inventory-slot-back = Back
wg-player-panel-inventory-slot-wallet = Wallet
wg-player-panel-inventory-slot-balaclava = Balaclava
wg-player-panel-inventory-slot-leftarmband = Left Armband
wg-player-panel-inventory-slot-rightarmband = Right Armband
wg-player-panel-inventory-slot-helmetcover = Helmet Cover
wg-player-panel-inventory-slot-helmetattachment = Helmet Attachment

## Why something stays where it is
wg-player-panel-inventory-held = The game doesn't let it come off.
wg-player-panel-inventory-held-attached = It belongs to { $item } and comes off with it.
wg-player-panel-inventory-held-implant = An implant only comes out with an implanter. What is in it can be taken.
wg-player-panel-inventory-held-brain = Without its brain the player is out of the cyborg.
wg-player-panel-inventory-held-module = It is part of one of the cyborg's modules.
wg-player-panel-inventory-held-busy = This hand is busy with { $item }.

## Why something doesn't go there
wg-player-panel-inventory-no-place = They have no such place any more.
wg-player-panel-inventory-why-fit = Can't put { $item } there: { $place }.
wg-player-panel-inventory-why-wear = They can't wear { $item } there: { $place }. The part of the body for it may be missing.
wg-player-panel-inventory-why-said = Can't put { $item } there. { $reason }
wg-player-panel-inventory-why-hangs = Can't put { $item } there while this is empty: { $place }.
wg-player-panel-inventory-why-busy = That hand is busy: { $place }.
wg-player-panel-inventory-why-hands = It takes { $count } free hands to hold { $item }.
wg-player-panel-inventory-why-itself = Can't put { $item } into itself.
wg-player-panel-inventory-why-inside = Can't put { $item } into { $holder }.
wg-player-panel-inventory-why-inside-said = Can't put { $item } into { $holder }. { $reason }
wg-player-panel-inventory-why-module = Only cyborg modules go there, not { $item }.
wg-player-panel-inventory-why-modules-full = All { $max } module slots are full.
wg-player-panel-inventory-why-module-refused = This cyborg doesn't take { $item }. It may have one like it.

## Results
wg-player-panel-inventory-gone = It isn't there any more.
wg-player-panel-inventory-there = Nothing to move: { $item } already there.
wg-player-panel-inventory-stuck = { $item } can't be taken away. { $reason }
wg-player-panel-inventory-refused = The game refused to put { $item } there: { $place }.
wg-player-panel-inventory-moved = { $item } moved to: { $place }.
wg-player-panel-inventory-swapped = { $item } and { $other } changed places.
wg-player-panel-inventory-replaced = { $item } put in place of { $other }, now on the floor beside them.
wg-player-panel-inventory-given = { $item } given to: { $place }.
wg-player-panel-inventory-no-item = There is no such thing to give.
wg-player-panel-inventory-taken = You hold { $item } now.
wg-player-panel-inventory-taken-beside = Put beside you: { $item }.
wg-player-panel-inventory-forced = Forced off: { $item }.
wg-player-panel-inventory-deleted = Deleted { $item }.
wg-player-panel-inventory-somebody = There is a player in { $item }. Take them out first.
wg-player-panel-inventory-fell = { $text } { $count ->
    [one] One thing that hung on it fell to the floor.
   *[other] { $count } things that hung on it fell to the floor.
}
wg-player-panel-inventory-charged = The power cell is full.
wg-player-panel-inventory-no-cell = There is no power cell in it.
wg-player-panel-inventory-stripped = { $count ->
    [one] One thing is in a bag at their feet.
   *[other] { $count } things are in a bag at their feet.
}
wg-player-panel-inventory-stripped-some = { $count ->
    [one] One thing is in a bag at their feet.
   *[other] { $count } things are in a bag at their feet.
} Still on them: { $items }.
wg-player-panel-inventory-strip-nothing = They wear and hold nothing.
wg-player-panel-inventory-strip-stuck = Nothing came off. Still on them: { $items }.
wg-player-panel-inventory-no-outfit = There is no such outfit, or nothing to wear it on.
wg-player-panel-inventory-dress-stuck = Not dressed, because these don't come off: { $items }. Force them off first.
wg-player-panel-inventory-dressed = Dressed as { $outfit }. { $count ->
    [0] They had nothing of their own on.
    [one] One thing of their own is in a bag at their feet.
   *[other] { $count } things of their own are in a bag at their feet.
}
wg-player-panel-inventory-dressed-some = Dressed as { $outfit }, but these didn't fit and are on the floor: { $items }. { $count ->
    [0] They had nothing of their own on.
    [one] One thing of their own is in a bag at their feet.
   *[other] { $count } things of their own are in a bag at their feet.
}
wg-player-panel-inventory-save-nothing = They wear nothing that can be saved.
wg-player-panel-inventory-outfit-saved = { $count ->
    [one] One piece
   *[other] { $count } pieces
} saved until the end of the shift.
wg-player-panel-inventory-outfit-none = No outfit is saved for them this shift.
wg-player-panel-inventory-outfit-worn = They wear all of the saved outfit already.
wg-player-panel-inventory-outfit-given = { $count ->
    [one] One piece
   *[other] { $count } pieces
} of the saved outfit given. { $packed ->
    [0] Nothing was in the way.
    [one] One thing went into a bag at their feet.
   *[other] { $packed } things went into a bag at their feet.
}
wg-player-panel-inventory-outfit-given-some = { $count ->
    [0] None
    [one] One piece
   *[other] { $count } pieces
} of the saved outfit given. These couldn't be changed: { $items }.

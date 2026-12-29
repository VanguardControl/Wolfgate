# The core
wg-psionics-power-be-still = Be Still
wg-psionics-power-be-still-desc = Draw Focus somewhere quiet. Move, act or get hurt and you'll have to start again.
ent-WGActionPsionicBeStill = Be Still
    .desc = Draw Focus somewhere quiet. Move, act or get hurt and you'll have to start again.

# DRAFT (Claude, 29 December). Yours to change.
wg-psionics-power-afloat = Afloat
wg-psionics-power-afloat-desc = Keep what you carry in the air beside you. Everybody sees it, and anyone close enough can take it. Fall, sink or get cuffed and it drops. One Focus to raise, nothing to keep. Use it with an empty hand to take one back.
ent-WGActionPsionicAfloat = Afloat
    .desc = Keep what you carry in the air beside you. Everybody sees it, and anyone close enough can take it. Fall, sink or get cuffed and it drops. One Focus to raise, nothing to keep. Use it with an empty hand to take one back.
wg-psionics-afloat-empty = There's nothing in your hand.
wg-psionics-afloat-cannot = { CAPITALIZE(THE($item)) } won't stay up.
wg-psionics-afloat-alive = There's somebody in there.
wg-psionics-afloat-heavy = { CAPITALIZE(THE($item)) } is too much for you to keep up.
wg-psionics-afloat-full = { $count ->
        [one] You can only keep one thing up.
       *[other] You can only keep { $count } things up.
    }
wg-psionics-afloat-taken = { CAPITALIZE(THE($user)) } takes { THE($item) } out of the air.
wg-psionics-afloat-examine = It hangs there on somebody's thought. You could just take it.

wg-psionics-power-overdraw = Overdraw
wg-psionics-power-overdraw-desc = Borrow up to two Focus. Costs blood. Borrow while strained and you risk brain damage.
ent-WGActionPsionicOverdraw = Overdraw
    .desc = Borrow up to two Focus. Costs blood. Borrow while strained and you risk brain damage.

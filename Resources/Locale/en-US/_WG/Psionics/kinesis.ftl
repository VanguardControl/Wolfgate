## Kinesis: the weight of the deep.

wg-psionics-power-grip = Grip
wg-psionics-power-grip-desc = Guide a loose item or someone lying down with your cursor. Swing and release to throw objects. One Focus every few seconds.
ent-WGActionPsionicGrip = Grip
    .desc = Guide a loose item or someone lying down with your cursor. Swing and release to throw objects. One Focus every few seconds.

wg-psionics-power-phantom-hand = Phantom Hand
wg-psionics-power-phantom-hand-desc = A missing arm or leg works again while you hold it, theirs or yours. One Focus every twenty seconds. Use it again to let go.
ent-WGActionPsionicPhantomHand = Phantom Hand
    .desc = A missing arm or leg works again while you hold it, theirs or yours. One Focus every twenty seconds. Use it again to let go.

wg-psionics-power-pull = Pull
wg-psionics-power-pull-desc = Pull someone off their feet and over to yours. Buckles, bolts and magboots hold.
ent-WGActionPsionicPull = Pull
    .desc = Pull someone off their feet and over to yours. Buckles, bolts and magboots hold.

wg-psionics-power-wrest = Wrest
wg-psionics-power-wrest-desc = Take a weapon straight from their hand. Aim at the floor to spend all your Focus disarming those nearby, one for each point past two.
ent-WGActionPsionicWrest = Wrest
    .desc = Take a weapon straight from their hand. Aim at the floor to spend all your Focus disarming those nearby, one for each point past two.

wg-psionics-power-lift = Lift
wg-psionics-power-lift-desc = Lift someone off their feet for four seconds. Take a hit and down they go.
ent-WGActionPsionicLift = Lift
    .desc = Lift someone off their feet for four seconds. Take a hit and down they go.

wg-psionics-power-slam = Slam
wg-psionics-power-slam-desc = Lift someone and introduce them to the floor. Firmly. Four Focus, or one if you're already lifting them.
ent-WGActionPsionicSlam = Slam
    .desc = Lift someone and introduce them to the floor. Firmly. Four Focus, or one if you're already lifting them.

wg-psionics-power-throw = Throw
wg-psionics-power-throw-desc = Pick a landing spot for whoever you're lifting. They land on their back. Walls hurt. So do other people.
ent-WGActionPsionicThrow = Throw
    .desc = Pick a landing spot for whoever you're lifting. They land on their back. Walls hurt. So do other people.

# DRAFT (Claude, 29 December). Yours to change.
wg-psionics-power-surge = Surge
wg-psionics-power-surge-desc = A wave three tiles wide, straight down the way you point, for eight tiles. People and loose things are knocked down and flung back. Friends too. Seats and bolts hold. Magboots stay put, whoever's in them doesn't. Three Focus.
ent-WGActionPsionicSurge = Surge
    .desc = A wave three tiles wide, straight down the way you point, for eight tiles. People and loose things are knocked down and flung back. Friends too. Seats and bolts hold. Magboots stay put, whoever's in them doesn't. Three Focus.
ent-WGPsionicSurgeWave = surge
    .desc = The corridor clears its throat.

wg-psionics-power-ebb = Ebb
wg-psionics-power-ebb-desc = The same wave, coming home. It brings people and loose things to your feet from eight tiles out. Three Focus.
ent-WGActionPsionicEbb = Ebb
    .desc = The same wave, coming home. It brings people and loose things to your feet from eight tiles out. Three Focus.
ent-WGPsionicEbbWave = ebb
    .desc = Everything leans one way.

wg-psionics-power-crush = Crush
wg-psionics-power-crush-desc = Pin someone down for up to eight seconds. It gets heavier by the second. Move or take a hit and it lets up.
ent-WGActionPsionicCrush = Crush
    .desc = Pin someone down for up to eight seconds. It gets heavier by the second. Move or take a hit and it lets up.

wg-psionics-kinesis-grip-nothing = Nothing loose there.
wg-psionics-kinesis-grip-anchored = { CAPITALIZE(THE($target)) } is fixed in place.
wg-psionics-kinesis-grip-person = { CAPITALIZE(THE($target)) } is still on { POSS-ADJ($target) } feet. Try Grip when they're down.
wg-psionics-kinesis-grip-heavy = { CAPITALIZE(THE($target)) } is a bit heavy for you just yet.
wg-psionics-kinesis-resists = { CAPITALIZE(THE($target)) } isn't budging.
wg-psionics-kinesis-unarmed = { CAPITALIZE(THE($target)) } isn't holding a weapon.
wg-psionics-kinesis-unarmed-spot = No weapons to take.
wg-psionics-kinesis-no-lift = Lift someone first.
wg-psionics-kinesis-slam-nobody = Nobody there to slam.
wg-psionics-kinesis-pulled = Something drags you off your feet.
wg-psionics-kinesis-wrested = Your weapon slips from your hand!
wg-psionics-kinesis-lifted = Your feet leave the floor. You can't move.
wg-psionics-kinesis-crushed = Something's weighing you down. Heavier.. and heavier..

wg-psionics-surge-no-way = There's nowhere for it to go.
wg-psionics-surge-hit = It hits you like a door!
wg-psionics-ebb-hit = Something drags you off your feet!
wg-psionics-surge-held = It breaks over you. You hold on.
wg-psionics-surge-boots = Your boots hold. The rest of you doesn't.

# Phantom Hand
wg-psionics-phantom-nothing = Nothing's missing.
wg-psionics-phantom-taken = Somebody else is already holding it for them.
wg-psionics-phantom-arm = { $side ->
        [right] right arm
       *[left] left arm
    }
wg-psionics-phantom-hand = { $side ->
        [right] right hand
       *[left] left hand
    }
wg-psionics-phantom-leg = { $side ->
        [right] right leg
       *[left] left leg
    }
wg-psionics-phantom-felt = You can feel your { $limb } again.
wg-psionics-phantom-gone = Your { $limb } is gone again.
wg-psionics-phantom-examine = { CAPITALIZE(POSS-ADJ($who)) } [color={ $colour }]{ $limb }[/color] isn't really there. It works all the same.

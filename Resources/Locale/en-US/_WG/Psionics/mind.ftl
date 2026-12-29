## The closed-eye view (Content.Client/_WG/Psionics/Mind). Each impression has the same thing in plain words under it.

wg-field-mind = Shut My Eyes When I Awaken or Choose a Path
wg-mind-wont-shut = You can't shut your eyes just now.

wg-mind-join = { $first }. { $second }

wg-mind-up-1 = Open your eyes
wg-mind-up-2 = Back to the room
wg-mind-up-3 = Rise
wg-mind-up-4 = Turn back
wg-mind-down-1 = Sink into yourself
wg-mind-down-2 = Sink further

wg-mind-listen-everything = everything
wg-mind-listen-power = power
wg-mind-listen-warmth = warmth
wg-mind-listen-iron = iron
wg-mind-listen-cracks = cracks
wg-mind-listen-movement = movement
wg-mind-listen-people = people

## Being thrown out, and going out on purpose

wg-mind-hurt = Pain. Your eyes are open.
wg-mind-hurt-plain = Being hurt or stunned brings you straight back to the room.
wg-mind-carried = Somebody has hold of you. Your eyes are open.
wg-mind-carried-plain = Nothing answers while you're being carried.
wg-mind-reach = Eyes open, already reaching.
wg-mind-reach-plain = { $name } is yours to place.

## The room

wg-mind-room = The room, without eyes.
wg-mind-room-plain = Point at anything you can feel. Air { $pressure } kPa{ $heat ->
    [none] {""}
    *[other] , { $heat }°C
}, noise { $noise }%.
wg-mind-listening = Listening only for { $what }.
wg-mind-sheltered = Held. Everything else is outside.
wg-mind-radiation = Something is ticking in your bones.
wg-mind-radiation-plain = Radiation, { $level } of 4.
wg-mind-pain = It hurts, and it's louder than the room.
wg-mind-pain-plain = Pain, { $pain }%. It gets in the way of drawing Focus.
wg-mind-thin = There's hardly any air to listen through.
wg-mind-thin-plain = Pressure, { $pressure } kPa.
wg-mind-radio = Somebody is talking, a long way off, very fast.
wg-mind-radio-plain = A radio pulse nearby.
wg-mind-loud = Too loud to think.
wg-mind-loud-plain = The noise is shaking your Focus loose. Find somewhere quieter.
wg-mind-dampened-plain = A dampener is running. You can't draw, and what you hold is going fast.

wg-mind-contact = { CAPITALIZE($name) }: { $bands }. { $tiles ->
    [one] One tile
    *[other] { $tiles } tiles
} away.
wg-mind-band-power = power
wg-mind-load = power { $step }/{ $max } ({ $level })
wg-plot-load = Power { $step }/{ $max }  ·  { $bearing }
wg-mind-band-heat = heat
wg-mind-band-magnetic = magnetism
wg-mind-band-vibration = vibration
wg-mind-band-damage = damage
wg-mind-band-critical = about to break

wg-mind-power-1 = Power, held very still.
wg-mind-power-2 = A small, patient pulse.
wg-mind-power-3 = Something in there is awake.
wg-mind-heat-1 = Warmth, banked low, like a stove in the next room.
wg-mind-heat-2 = It has been warm for a while.
wg-mind-heat-3 = Heat, looking for somewhere to go.
wg-mind-magnetic-1 = Iron, leaning north. It has always leaned north.
wg-mind-magnetic-2 = Iron, and content.
wg-mind-magnetic-3 = A slow pull, the same in every direction.
wg-mind-vibration-1 = Something large, turning. It does not stop.
wg-mind-vibration-2 = A long, low note with a lot of weight behind it.
wg-mind-vibration-3 = It is pushing against something, and winning.
wg-mind-damage-1 = The note is wrong. Something in it has come loose.
wg-mind-damage-2 = Whole, if nobody leans on it.
wg-mind-damage-3 = There is a crack in this, and it knows where it is going.
wg-mind-critical-1 = One more knock.
wg-mind-critical-2 = It is only still standing out of habit.
wg-mind-critical-3 = This is about to be several things.

wg-mind-person = { CAPITALIZE($name) }, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away.
wg-mind-person-1 = A slow heart. Somebody has all day.
wg-mind-person-2 = Warm, and thinking about something else.
wg-mind-person-3 = Somebody, being themselves as quietly as possible.
wg-mind-person-critical = A heart losing its place.
wg-mind-person-dead = A quiet where somebody was.

wg-mind-esper = Somebody else is listening.
wg-mind-esper-plain = Another Esper, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away.
wg-mind-esper-sunk = Somebody who isn't quite here.
wg-mind-esper-sunk-plain = An Esper under the surface, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away.

wg-mind-mind-calm = A lit window, and somebody at home.
wg-mind-mind-afraid = A heart going too fast.
wg-mind-mind-hurt = Somebody is holding on to something that hurts.
wg-mind-mind-dying = A light, guttering.
wg-mind-mind-plain = A mind, { $mood }, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away.{ $marked ->
    [yes] {" "}You are following this one.
    *[other] {""}
}

wg-mind-echo-gunfire = The air still has a hole in it.
wg-mind-echo-gunfire-plain = Shots, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away, not long ago.
wg-mind-echo-blast = For a moment, everything here was somewhere else.
wg-mind-echo-blast-plain = A blast, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away, not long ago.
wg-mind-echo-other = The noise hasn't finished leaving.
wg-mind-echo-other-plain = Something loud, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away, not long ago.
wg-mind-echo-death = Somebody stopped here.
wg-mind-echo-death-plain = A death, { $tiles ->
    [one] one tile
    *[other] { $tiles } tiles
} away, not long ago.

# The Esper Lab's own things.
wg-mind-felt-WGMeditationChamber = A held breath.
wg-mind-felt-WGEsperPatientMonitor = Somebody else's heartbeat, borrowed.
wg-mind-felt-WGEsperMindScanner = It is waiting for somebody to lie down.
wg-mind-felt-WGEsperLabControl = A great deal of power, and every wire of it ends here.
wg-mind-felt-WGEsperLabService = It would rather be asked nicely.
wg-mind-felt-WGEsperLabTerminal = A small, patient pulse. It is copying somebody.
wg-mind-felt-WGEsperTestPlate = The floor is listening.
wg-mind-felt-WGEsperHuntCoil = Iron, humming a tune it expects back.
wg-mind-felt-WGFieldCalibrationCoil = Iron, and very sure of its pitch.
wg-mind-felt-WGEsperSuperpositionCradle = Two answers, sealed in with each other.
wg-mind-felt-WGEsperThermalBench = Warmth in one hand and none in the other.
wg-mind-felt-WGEsperLabBlastDoor = An open door. The current in it would like to close.
wg-mind-felt-WGEsperLabBlastDoorClosed = A door with its mind made up.
wg-mind-felt-WGEsperInterference = It is not making a sound, very loudly.

wg-mind-shrine = A shrine is calling.
wg-mind-shrine-quiet = Somewhere out there, a shrine.
wg-mind-shrine-waiting = Something waits for you { $metres } m { $way }. Follow the lanterns.
wg-mind-shrine-way = The nearest is { $metres } m { $way }. The lanterns know the way.
wg-mind-shrine-nowhere = None on this world. They float out in space.
wg-mind-way = { $way ->
    [north] to the north
    [northeast] to the north-east
    [east] to the east
    [southeast] to the south-east
    [south] to the south
    [southwest] to the south-west
    [west] to the west
   *[northwest] to the north-west
}
wg-mind-lantern = A lantern, going somewhere without you.
wg-mind-shrine-here = A shrine, riding the swell.
wg-mind-shrine-away = { $tiles ->
    [one] One tile
    *[other] { $tiles } tiles
} away. Get close enough to touch it. The water will hold you.
wg-mind-shrine-touch = Press it to lay a hand on it.

wg-mind-perhaps = Perhaps.

## Yourself

wg-mind-you = This is you.
wg-mind-you-powers = Everything you can do is further in.
wg-mind-you-habits = Your colour, and your habits.
wg-mind-focus = Focus { $holds } of { $max }
wg-mind-self = Quiet, and all of it within reach.
wg-mind-self-plain = Point at a power, or at yourself.
wg-mind-empty = Quiet, and all of it just out of reach.
wg-mind-empty-plain = No Focus. Be Still somewhere quiet to draw some.
wg-mind-still = Quiet. Let it come in.
wg-mind-still-drawing = It comes back one at a time, faster the quieter it is.
wg-mind-still-full = That's all you can hold.
wg-mind-still-waiting = It's too loud here to draw any.
wg-mind-armed = More than there is. It will want paying back.
wg-mind-armed-plain = Overdraw is ready. The next power can borrow up to two Focus, and each one costs blood.
wg-mind-debt = Something here is only on loan.
wg-mind-debt-plain = { $debt } more owed. What you draw pays that back first.
wg-mind-strain = Something in you has pulled, and hasn't let go.
wg-mind-strain-plain = Strain, { $grade } of 3. Rest somewhere quiet, and don't borrow.
wg-mind-burnout = Burnt down to the wick.
wg-mind-burnout-plain = Burnt out for another { $seconds } { $seconds ->
    [one] second
    *[other] seconds
}. Nothing that takes Focus will answer.
wg-mind-stilled = Nothing. As if it had never been there.
wg-mind-stilled-plain = You've been stilled. It passes.
wg-mind-chrome = Metal, where the quiet should be.
wg-mind-chrome-plain = Powered implants are keeping the field out.
wg-mind-jam = Something is leaning on this place.
wg-mind-jam-dampen = Dampened. You draw at half speed, and powers cost one more Focus.
wg-mind-jam-suppress = Suppressed. You draw at half speed. Depth 1 at most, no Keystones and no Overdraw.
wg-mind-jam-silence = Silenced. No powers until you're out of the generator's sight.

wg-mind-unearned = Something further out.
wg-mind-unearned-plain = Not yet.
wg-mind-refused = It won't come.
wg-mind-short = Not enough left.
wg-mind-short-plain = { $name } needs { $cost } Focus, and you hold { $holds }.
wg-mind-cooling = It's still settling.
wg-mind-cooling-plain = { $name } answers again in { $seconds } { $seconds ->
    [one] second
    *[other] seconds
}.
wg-mind-power = { $name }. { $price }. { $description }

wg-mind-do-reach = Reach
wg-mind-do-release = Let go
wg-mind-do-still = Be still
wg-mind-do-stir = Stir
wg-mind-do-more = Take more
wg-mind-do-less = Leave it
wg-mind-do-look = Back to the room
wg-mind-reflex = Reflex { $index }
wg-mind-reflex-set = It will come without being called.
wg-mind-reflex-set-plain = Reflex { $index }, on { $key }. It works with your eyes open too.
wg-mind-reflex-unbound = Reflex { $index } has no key yet. Give it one under Controls.
wg-mind-on-wheel = On the wheel
wg-mind-on-wheel-hint = Whether it has a place on the quick wheel.

# One line for each power. No line says who it is used on.
wg-mind-power-WGPsionicBeStill = Quiet. Let it come in.
wg-mind-power-WGPsionicLook = The room, without eyes.
wg-mind-power-WGPsionicSink = Half a step out of the world.
wg-mind-power-WGPsionicOverdraw = There is more, if something else pays.
wg-mind-power-WGPsionicResonance = An ear, laid against the metal.
wg-mind-power-WGPsionicExchange = Warmth is only a thing that hasn't moved yet.
wg-mind-power-WGPsionicPair = Two things that have stopped pretending to be two.
wg-mind-power-WGPsionicLance = All of it, in one straight line.
wg-mind-power-WGPsionicTempest = Rain that hasn't decided which way to fall.
wg-mind-power-WGPsionicKingTide = Let go of everything at once.
wg-mind-power-WGPsionicRead = Every mind is a lit window.
wg-mind-power-WGPsionicUnobserved = Nobody is looking, so it need not be here.
wg-mind-power-WGPsionicDread = The dark, with a heartbeat in it.
wg-mind-power-WGPsionicSummon = Something in the deep already knows your name.
wg-mind-power-WGPsionicBlink = There was never anything between here and there.
wg-mind-power-WGPsionicEntangle = One thread, tied where nobody will look.
wg-mind-power-WGPsionicSwap = Here and there change their minds.
wg-mind-power-WGPsionicExile = Somewhere else can have them for a while.
wg-mind-power-WGPsionicGate = A door is only two places agreeing.
wg-mind-power-WGPsionicRecall = The way home, held open.
wg-mind-power-WGPsionicSeam = Leave a stitch loose, to find the way back.
wg-mind-power-WGPsionicSeamHere = Leave a stitch loose, to find the way back.
wg-mind-power-WGPsionicHush = A voice is a thing that can be put down.
wg-mind-power-WGPsionicStillwater = No wind reaches this far under.
wg-mind-power-WGPsionicSeverance = Every line out of here goes slack.
wg-mind-power-WGPsionicDeadAir = The silence before there were ears.
wg-mind-power-WGPsionicGrip = A hand where there is no hand.
wg-mind-power-WGPsionicManifest = Remember the shape of a thing, and it is there.
wg-mind-power-WGPsionicPull = The distance between you gives up.
wg-mind-power-WGPsionicWrest = It was never really theirs.
wg-mind-power-WGPsionicLift = The floor lets go of them.
wg-mind-power-WGPsionicSlam = The floor remembers.
wg-mind-power-WGPsionicThrow = Weight is mostly a matter of direction.
wg-mind-power-WGPsionicCrush = The weight of the abyss, and one person under it.
wg-mind-power-WGPsionicSnuff = One small light, pinched out.
wg-mind-power-WGPsionicJam = Every moving part forgets its turn.
wg-mind-power-WGPsionicBlackout = The current holds its breath.
wg-mind-power-WGPsionicDeadShip = Tell the whole ship to sleep.
wg-mind-power-WGPsionicDeadCalm = Nothing here has anywhere to be.
wg-mind-power-WGPsionicCatch = It was going to stop anyway. Let it stop here.
wg-mind-power-WGPsionicBarrier = The air, asked to stand its ground.
wg-mind-power-WGPsionicNotYet = It breaks when I say it does.
wg-mind-power-WGPsionicHold = One moment, kept.
wg-mind-power-WGPsionicStop = Every clock in the room looks up.
wg-mind-power-WGPsionicReturn = It can all go back where it came from.
# DRAFTS (Claude, 29 December). Surge's is the same line as in awakening.ftl.
wg-mind-power-WGPsionicAfloat = Two hands were never going to be enough.
wg-mind-power-WGPsionicSurge = The whole room, asked to step back.
wg-mind-power-WGPsionicEbb = And everything comes home.
# DRAFTS (Claude, 25 December). The same lines as in awakening.ftl.
wg-mind-power-WGPsionicRouse = Not dead. Only waiting to be asked.
wg-mind-power-WGPsionicPhantomHand = The body never quite believed it was gone.
wg-mind-power-WGPsionicFetch = Nobody gets left over there.
wg-mind-power-WGPsionicVigil = One window, and you don't look away.
wg-mind-power-WGPsionicLastWords = The room remembers the last thing it was told.
wg-mind-power-WGPsionicLull = Put it down for a while. All of it.
wg-mind-power-WGPsionicKeep = Nobody said it had to be now.
wg-mind-power-WGPsionicSounding = Put your ear to them, from over here.
wg-mind-power-WGPsionicStaunch = It was only looking for a way out.
wg-mind-power-WGPsionicEase = It still hurts. Only not here.
wg-mind-power-WGPsionicQuicken = It knows the way. Walk a little faster.
wg-mind-power-WGPsionicKnit = Half of this is yours now. That's all right.
wg-mind-power-WGPsionicHarbour = Not here. Not while you're standing.
wg-mind-power-WGPsionicThrowVoice = Somebody said something. It was you, over there.
wg-mind-power-WGPsionicOverride = It was only ever waiting for a hand.
wg-mind-power-WGPsionicWard = This far, and no further. Not you. The air.
wg-mind-power-WGPsionicReach = Knock first.
wg-mind-power-WGPsionicTint = Light, from no lamp in the room.
wg-mind-power-WGPsionicFeeling = It has no words, and gets there first.
wg-mind-power-WGPsionicThread = Wherever you are, that way is me.
wg-mind-power-WGPsionicThought = Something said in a voice they already trust.
wg-mind-power-WGPsionicUrge = A slope, where the floor was level.
wg-mind-power-WGPsionicTouch = A hand on the shoulder, and nobody there.

## Underneath

wg-mind-latent = Not yet.
wg-mind-under-latent = Something is listening back. It hasn't said what it wants with you.
wg-mind-under-one = Power level { $rank } of { $max }. { $first } runs { $a } deep, on the right.
wg-mind-under-two = Power level { $rank } of { $max }. { $first } runs { $a } deep on the right, { $second } { $b } deep on the left.
wg-mind-rank-behind = Level { $rank }, already behind you.
wg-mind-rank-next = Level { $rank }. A little further yet. Experience so far, { $experience }.
wg-mind-rank-ready = Level { $rank }. All it wants now is a shrine.
wg-mind-rank-far = Level { $rank }. A long way down.

## Habits

wg-mind-habits = Choose the colour of your mind, and settle your habits.
wg-mind-hue = Your powers, your threads and your light take this colour.
wg-mind-hue-violet = Violet.
wg-mind-hue-rose = Rose.
wg-mind-hue-ember = Ember.
wg-mind-hue-gold = Gold.
wg-mind-hue-moss = Moss.
wg-mind-hue-tide = Tide.
wg-mind-hue-blue = Blue.
wg-mind-hue-ash = Ash.
wg-mind-habit-quick = Grip takes loose things right under the pointer
wg-mind-habit-context = The wheel shows only what fits the thing I point at
wg-mind-habit-hands = Let what I hold float off my hands
    .menu = Let What I Hold Float off My Hands
wg-mind-habit-hands-tip = A look and nothing more. Everybody sees it.
wg-mind-habit-tell = Show other Espers' powers at the edge of my sight
    .menu = Show Other Espers' Powers at the Edge of My Sight
wg-mind-habit-bleed = See my own burn run across my sight
    .menu = See My Own Burn Run Across My Sight
wg-mind-habit-ringing = Let my ears ring after something great
    .menu = Let My Ears Ring After Something Great
wg-mind-habit-window = Keep my Esper window open over all this

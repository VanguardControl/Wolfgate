# The gauge
alerts-wg-psionic-holds-name = Focus
alerts-wg-psionic-astral-name = Astral
alerts-wg-psionic-astral-desc = The ASF has named you Astral. It's a trust, not a power.
alerts-wg-psionic-holds-desc = Click to Be Still. Click again to stop. One Focus per lit edge. Red is what you owe. Noise drains Focus. Grey all over means nothing will answer for now.

# Drawing and losing Focus
wg-psionics-still-begin = You settle.
wg-psionics-hold-slips = Too loud. One Focus slips away.
wg-psionics-overdraw-armed = Overdraw ready. Just this once..
wg-psionics-overdraw-disarmed = On second thought.. Overdraw off.
wg-psionics-overdraw = Something warm runs over your lip. Easy now..
wg-psionics-overdraw-risk = Still strained. Borrow again and you risk brain damage.
wg-psionics-overdraw-last = Another blackout this soon means burnout.
wg-psionics-burnout = Burnt out. Give it a little time..
wg-psionics-burnout-clear = There you are~ You can draw again.
wg-psionics-strain-clear = The ache lets go.

# What pushing too hard leaves behind
wg-psionics-bleed-examine = { $grade ->
        [1] Faint { $colour } veins show at { POSS-ADJ($target) } temples.
        [2] Fine { $colour } veins spread from { POSS-ADJ($target) } temples.
       *[3] Bright { $colour } veins have crept from { POSS-ADJ($target) } temples to { POSS-ADJ($target) } eyes.
    }
wg-psionics-bleed-examine-ash = The veins at { POSS-ADJ($target) } temples have gone grey.
wg-psionics-tremor = Your hands are shaking. Be Still somewhere quiet and it'll pass sooner.
wg-psionics-tremor-end = Your hands are your own again.
wg-psionics-tremor-examine = { CAPITALIZE(POSS-ADJ($target)) } hands are shaking.
wg-psionics-tremor-slip = { CAPITALIZE(THE($item)) } slips out of your hand.
wg-psionics-tremor-slip-grip = Your grip on { THE($item) } slips.
wg-psionics-ringing = Your ears are ringing. Everything is a long way off..
wg-psionics-overreach = It should have broken. So should you.

# Just once more: the one chance in a burnout
wg-psionics-last-chance-shield = { CAPITALIZE(THE($target)) } is down. There's a little left in you. Just once more..
wg-psionics-last-chance-life = { CAPITALIZE(THE($target)) } is gone. There's a little left in you. Go to them. Just once more..
wg-psionics-last-chance-gone = No. That was all of it.
wg-psionics-last-chance-shielded = Somebody isn't letting go of you.
ent-WGActionPsionicLastChance = Just Once More
    .desc = Shield the one who fell, or offer your life for the one who died. It starts your burnout all over again. There won't be another chance in it.

# A life for a life
wg-psionics-trade-verb = Give Them Your Life
wg-psionics-trade-verb-message = They wake up. You die. They're asked first, and then so are you.
wg-psionics-trade-ask-title = Somebody Is Reaching for You
wg-psionics-trade-ask = { $name } is offering you their life. Say yes and you wake up whole. They die in your place.
wg-psionics-trade-ask-yes = Wake Up
wg-psionics-trade-ask-no = Let Them Live
wg-psionics-trade-asking = You reach for them. Wait..
wg-psionics-trade-title = A Life for a Life
wg-psionics-trade-question = { $name } wakes up. You die. Do it?
wg-psionics-trade-yes = Do It
wg-psionics-trade-no = Not Like This
wg-psionics-trade-warning = You die here, and no medic can bring this body back. Somebody could still clone you.
wg-psionics-trade-done = { CAPITALIZE(THE($esper)) } goes still. { CAPITALIZE(THE($target)) } breathes in.
wg-psionics-trade-unrevivable = Nothing left in this brain to start again.
wg-psionics-trade-nobody = Nobody answers.
wg-psionics-trade-declined = They let go of your hand.
wg-psionics-trade-kept = Not like this.
wg-psionics-trade-late = The moment's gone.
wg-psionics-trade-alive = They're still here. They don't need it.
wg-psionics-trade-far = You have to be beside them.
wg-psionics-trade-gone = There's nobody left to wake.

# A power that is new to somebody burns until they have trained it.
wg-psionics-practice-new = New to you: { $powers }. It'll burn until you've got the feel of it.
wg-psionics-practice-fresh = This brain is new. You remember every power you had. It doesn't, so each will burn until you've got the feel of it again.
wg-psionics-asleep = Your abilities don't work in a synthetic body. They're kept for you, and come back when this character is Organic again.
wg-psionics-practice-burn = It burns on the way through. { $left ->
        [one] Once more
       *[other] { $left } more times
    } and it won't.
wg-psionics-practice-soon = It burns. Give that one a couple of minutes to sink in.
wg-psionics-practice-done = There. That one's yours now~

# Coherency. Only the two of them ever see these.
wg-psionics-coherency-1 = You're starting to know when { $name } needs a minute.
wg-psionics-coherency-2 = You and { $name } have stopped having to explain.
wg-psionics-coherency-3 = You can tell how { $name } is from across the room.
wg-psionics-coherency-4 = Whatever this is with { $name }, it holds.
wg-psionics-coherency-examine-1 = [color=#8fb8e8]You're getting to know them.[/color]
wg-psionics-coherency-examine-2 = [color=#8fb8e8]You work well together.[/color]
wg-psionics-coherency-examine-3 = [color=#8fb8e8]You know them very well.[/color]
wg-psionics-coherency-examine-4 = [color=#8fb8e8]You'd know them anywhere.[/color]
wg-psionics-overdraw-brain = Something tears behind your eyes.
wg-psionics-overdraw-blackout = Everything goes dark. Another blackout risks burnout.

# Why nothing happened
wg-psionics-refuse-off = Nothing answers.
wg-psionics-refuse-unready = You haven't learnt that one yet.
wg-psionics-refuse-stilled = You've been shut out. Nothing to draw.
wg-psionics-refuse-dampened = Far too loud to think.
wg-psionics-refuse-carried = Nothing answers while you're being carried.
wg-psionics-refuse-sight = You can't see it from here.
wg-psionics-refuse-synthetic = Too much noise. Nothing to get a grip on.
wg-psionics-refuse-holds = You need { $cost } Focus. You've got { $holds }.
wg-psionics-nothing-to-hold = Nothing to hold on to.

# What an Esper with augments is told, once a round
wg-psionics-augments-dormant = [color=#8fb8d8][italic]Your augments have gone dormant. An arm is still an arm and a heart is still a heart, but that's all they'll do for you now.[/italic][/color]

# Hush
wg-psionics-hushed-self = Your lips move. That's about it.
wg-psionics-hushed-others = Their lips move. You don't hear a thing.
wg-psionics-hushed-end = Your voice comes back.

# Growing
wg-psionics-trial-ready-popup = Somewhere far off, something is very quiet.
wg-psionics-trial-ready = [color=#8fb8d8][italic]Somewhere, a long way off.. there it is again. Turn Sense on, and follow the lanterns.[/italic][/color]

# Disciplines
wg-psionics-discipline-hush = Hush
wg-psionics-discipline-hush-desc = A word, a voice.. a whole room, if you like.
wg-psionics-discipline-null = Null
wg-psionics-discipline-null-desc = Lights, guns, engines. Anything with a current.
wg-psionics-discipline-stasis = Stasis
wg-psionics-discipline-stasis-desc = Hold that thought. Or the round headed your way.
wg-psionics-discipline-kinesis = Kinesis
wg-psionics-discipline-kinesis-desc = A little push. A rather firm grip.
wg-psionics-discipline-fold = Fold
wg-psionics-discipline-fold-desc = Here, there.. the bit in between is negotiable.
wg-psionics-discipline-echo = Echo
wg-psionics-discipline-echo-desc = A feeling that isn't yours. Someone looking back.
wg-psionics-discipline-mend = Mend
wg-psionics-discipline-mend-desc = A wound held shut. A little more time.

# THE AWAKENING. Every word of the scene in which an Esper finds their path, and of letting one go again.
#
# How to change it:
#   Change what stands to the right of the = sign and save the file. Leave the name on the left alone.
#   With the game open, click back into its window: the new words are there at once, even in the middle of the scene.
#   To see the scene without playing up to it, open the console with ~ and type one of these:
#     wg_awakening          all of it, from the beginning
#     wg_awakening ask 4    from the fourth question
#     wg_awakening sky      the seven constellations
#     wg_awakening own      two paths of your own, and letting one go with a Handler
#     wg_awakening alone    one path of your own, and letting it go alone
#   None of that changes the character.
#
# Good to know:
#   Words in curly brackets, like { $path }, are filled in by the game. Move them about, or leave them out.
#   A line can be as long as you like. It is broken where it fits.
#   A line that starts with # is a note to ourselves. The game never shows it.
#   To leave a line empty, write {""} after the = sign.

## 1. Closing your eyes

wg-awakening-room = It has been waiting for you.
wg-awakening-close = Close your eyes

wg-awakening-fall-1 = The lights go.
wg-awakening-fall-2 = Then the engines.
wg-awakening-fall-3 = Then there is only you.

## 2. The questions
#
# Each answer leans strongly towards the first discipline named above it, and a little towards the second.
# The leaning itself is set in Resources/Prototypes/_WG/Psionics/Progression/awakening.yml, beside the order of the
# questions. Questions can be added or taken away there too.

wg-awakening-ask-voice = Somebody is talking, a long way off. You can't make out the words.
# Echo, a little Fold
wg-awakening-ask-voice-1 = Lean closer.
# Mend, a little Fold
wg-awakening-ask-voice-2 = Go to them.
# Stasis, a little Hush
wg-awakening-ask-voice-3 = Wait for them to finish.
# Hush, a little Null
wg-awakening-ask-voice-4 = Wish they would stop.

wg-awakening-ask-light = A light has been left on in an empty room.
# Null, a little Hush
wg-awakening-ask-light-1 = Turn it off.
# Kinesis, a little Fold
wg-awakening-ask-light-2 = Move it to where it's needed.
# Mend, a little Stasis
wg-awakening-ask-light-3 = Leave it. Somebody may be coming back.
# Stasis, a little Null
wg-awakening-ask-light-4 = Shut the door, and keep the room as it is.

wg-awakening-ask-fall = Something is falling.
# Kinesis, a little Stasis
wg-awakening-ask-fall-1 = Catch it.
# Stasis, a little Kinesis
wg-awakening-ask-fall-2 = Stop it where it is.
# Hush, a little Echo
wg-awakening-ask-fall-3 = Listen for it to land.
# Fold, a little Echo
wg-awakening-ask-fall-4 = Be somewhere else.

wg-awakening-ask-door = There is a door, and it is locked.
# Echo, a little Hush
wg-awakening-ask-door-1 = Knock, and ask who's there.
# Kinesis, a little Null
wg-awakening-ask-door-2 = Lean on it until it isn't.
# Null, a little Kinesis
wg-awakening-ask-door-3 = Cut the power to the lock.
# Fold, a little Echo
wg-awakening-ask-door-4 = Find another way round.

wg-awakening-ask-afraid = Everyone in the room is afraid.
# Echo, a little Null
wg-awakening-ask-afraid-1 = Find out of what.
# Fold, a little Echo
wg-awakening-ask-afraid-2 = Get them out.
# Null, a little Kinesis
wg-awakening-ask-afraid-3 = Put an end to whatever is doing it.
# Hush, a little Stasis
wg-awakening-ask-afraid-4 = Quieten them.

# DRAFT (Claude, 25 December), the question and its four answers. Yours to change.
wg-awakening-ask-hurt = Somebody is hurt, and trying not to show it.
# Mend, a little Stasis
wg-awakening-ask-hurt-1 = Put your hand over it.
# Kinesis, a little Mend
wg-awakening-ask-hurt-2 = Carry them.
# Fold, a little Mend
wg-awakening-ask-hurt-3 = Be there before they fall.
# Echo, a little Mend
wg-awakening-ask-hurt-4 = Ask them where.

wg-awakening-ask-apart = It is coming apart in your hands.
# Mend, a little Kinesis
wg-awakening-ask-apart-1 = Hold it together.
# Hush, a little Fold
wg-awakening-ask-apart-2 = Let it go quietly.
# Stasis, a little Mend
wg-awakening-ask-apart-3 = Buy it one more minute.
# Null, a little Hush
wg-awakening-ask-apart-4 = Shut it down before it goes.

## 3. The seven constellations

wg-awakening-sky = Seven ways down. One was already leaning towards you.
wg-awakening-sky-unasked = Seven ways down. None is nearer than the others.
wg-awakening-sky-again = Seven ways down, all open again.
wg-awakening-sky-second = There's room for one more.
# Small, under the name of the path the questions found.
wg-awakening-leaning = leaning your way
# Under one they already have.
wg-awakening-yours = already yours
wg-awakening-choose = Go this way
# With one path open: back to all of them.
wg-awakening-back = All seven

# When you point at one star. The second line is the plain one.
wg-awakening-star-plain = { $power }, depth { $depth }. { $plain }

# Hush: its line, then what to expect of it, then each star.
wg-awakening-hush = A word, a voice.. a whole room, if you like.
wg-awakening-hush-about = You take sound away. One voice first, then a pocket of quiet where you draw faster, then radios, then a whole room. Patient, gentle, very hard to argue with. It will not move or hurt anybody by itself.
wg-awakening-star-WGPsionicHush = A voice is a thing that can be put down.
wg-awakening-star-WGPsionicHush-plain = No talking, whispering or headset. They can still sign and write.
wg-awakening-star-WGPsionicStillwater = No wind reaches this far under.
wg-awakening-star-WGPsionicStillwater-plain = A pocket of quiet. No sound or radio gets out, and you draw faster in it.
wg-awakening-star-WGPsionicSeverance = Every line out of here goes slack.
wg-awakening-star-WGPsionicSeverance-plain = Cuts one person or a group off from radio and messages.
wg-awakening-star-WGPsionicDeadAir = The silence before there were ears.
wg-awakening-star-WGPsionicDeadAir-plain = No sound at all for anyone. Espers draw at full speed, everyone else slows.
# DRAFT (Claude, 25 December). Yours to change.
wg-awakening-star-WGPsionicLull = Put it down for a while. All of it.
wg-awakening-star-WGPsionicLull-plain = Somebody willing sleeps through surgery. Being hurt wakes them.
wg-awakening-star-WGPsionicThrowVoice = Somebody said something. It was you, over there.
wg-awakening-star-WGPsionicThrowVoice-plain = What you say comes from any spot you can see, for twenty seconds.

# Null
wg-awakening-null = Lights, guns, engines. Anything with a current.
wg-awakening-null-about = You put machines to sleep. One lamp or door, then the guns in a corridor, then all the power around you, and in the end a ship. Useless against a knife. Mind your friends with implants or synthetic bodies.
wg-awakening-star-WGPsionicSnuff = One small light, pinched out.
wg-awakening-star-WGPsionicSnuff-plain = Turns off one powered device in sight. It comes back by itself.
wg-awakening-star-WGPsionicJam = Every moving part forgets its turn.
wg-awakening-star-WGPsionicJam-plain = Guns near a spot jam or lose power for a moment.
wg-awakening-star-WGPsionicBlackout = The current holds its breath.
wg-awakening-star-WGPsionicBlackout-plain = Cuts the power around you. Implants seize, synthetics stagger.
wg-awakening-star-WGPsionicDeadShip = Tell the whole ship to sleep.
wg-awakening-star-WGPsionicDeadShip-plain = Touch a machine aboard an idling ship, and all of it shuts down.
# Stands in for Dead Ship while powers that stop whole ships are switched off.
wg-awakening-star-WGPsionicDeadCalm = Nothing here has anywhere to be.
wg-awakening-star-WGPsionicDeadCalm-plain = Everything powered within twelve tiles dies. Never engines, shields or gyroscopes.
# DRAFT (Claude, 24 December). Yours to change.
wg-awakening-star-WGPsionicRouse = Not dead. Only waiting to be asked.
wg-awakening-star-WGPsionicRouse-plain = One dead machine runs on you for thirty seconds. Stay close to it.
wg-awakening-star-WGPsionicOverride = It was only ever waiting for a hand.
wg-awakening-star-WGPsionicOverride-plain = Works a door, a switch or a console across the room, with your own access.

# Stasis
wg-awakening-stasis = Hold that thought. Or the round headed your way.
wg-awakening-stasis-about = You make things wait. Catch a shot, stand behind a shell, keep somebody dying exactly as they are until help comes, stop every bullet in the room. The most protective of the seven. Blades still get through.
wg-awakening-star-WGPsionicCatch = It was going to stop anyway. Let it stop here.
wg-awakening-star-WGPsionicCatch-plain = Catches the next shot or beam within two seconds.
wg-awakening-star-WGPsionicBarrier = The air, asked to stand its ground.
wg-awakening-star-WGPsionicBarrier-plain = A shell against shots and thrown things, up to twenty seconds.
wg-awakening-star-WGPsionicHold = One moment, kept.
wg-awakening-star-WGPsionicHold-plain = Freezes and protects someone for four seconds. A full minute if they are dying.
wg-awakening-star-WGPsionicStop = Every clock in the room looks up.
wg-awakening-star-WGPsionicStop-plain = A dome where shots hang in the air for ten seconds.
wg-awakening-star-WGPsionicReturn = And back the way they came.
wg-awakening-star-WGPsionicReturn-plain = Drops the dome and sends every round home.
# DRAFT (Claude, 25 December). Yours to change.
wg-awakening-star-WGPsionicKeep = Nobody said it had to be now.
wg-awakening-star-WGPsionicKeep-plain = A severed limb or a body goes no further off for ten minutes.
wg-awakening-star-WGPsionicWard = This far, and no further. Not you. The air.
wg-awakening-star-WGPsionicWard-plain = A pane across an opening holds the air in for two minutes. People walk through.

# Kinesis
wg-awakening-kinesis = A little push. A rather firm grip.
wg-awakening-kinesis-about = You move things without touching them. Carry, throw, make a blade or a shield in an empty hand, then pull and lift whole people. The easiest to read, for you and for everybody watching. A blow to you breaks the big holds.
wg-awakening-star-WGPsionicGrip = A hand where there is no hand.
wg-awakening-star-WGPsionicGrip-plain = Guides a loose thing, or somebody lying down, with your pointer.
wg-awakening-star-WGPsionicManifest = Remember the shape of a thing, and it is there.
wg-awakening-star-WGPsionicManifest-plain = A blade, a tool or a shield in an empty hand.
wg-awakening-star-WGPsionicPull = The distance between you gives up.
wg-awakening-star-WGPsionicPull-plain = Pulls one person off their feet and over to yours.
wg-awakening-star-WGPsionicWrest = It was never really theirs.
wg-awakening-star-WGPsionicWrest-plain = Takes a weapon straight out of somebody's hand.
wg-awakening-star-WGPsionicLift = The floor lets go of them.
wg-awakening-star-WGPsionicLift-plain = Raises one person for four seconds. Then slam them, or throw them.
wg-awakening-star-WGPsionicCrush = The weight of the abyss, and one person under it.
wg-awakening-star-WGPsionicCrush-plain = Pins one person for up to eight seconds, heavier each second.
# DRAFT (Claude, 29 December). Yours to change.
wg-awakening-star-WGPsionicSurge = The whole room, asked to step back.
wg-awakening-star-WGPsionicSurge-plain = A wave down the way ahead that flings everyone and everything loose. Or draws it all to you.
# DRAFT (Claude, 24 December). Yours to change.
wg-awakening-star-WGPsionicPhantomHand = The body never quite believed it was gone.
wg-awakening-star-WGPsionicPhantomHand-plain = A missing arm or leg works again for as long as you hold it.

# Fold
wg-awakening-fold = Here, there.. the bit in between is negotiable.
wg-awakening-fold-about = You treat distance as an opinion. Short skips, trading places with something you marked, sending somebody away for ten seconds, and a door back to a spot you chose. For scouts, rescuers and anyone who hates corridors.
wg-awakening-star-WGPsionicBlink = There was never anything between here and there.
wg-awakening-star-WGPsionicBlink-plain = Skips up to six tiles in sight. Not through walls, glass or doors.
wg-awakening-star-WGPsionicEntangle = One thread, tied where nobody will look.
wg-awakening-star-WGPsionicEntangle-plain = Quietly marks someone or something for ten minutes.
wg-awakening-star-WGPsionicSwap = The other end of it.
wg-awakening-star-WGPsionicSwap-plain = Trade places with your mark, within twelve tiles.
wg-awakening-star-WGPsionicExile = Somewhere else can have them for a while.
wg-awakening-star-WGPsionicExile-plain = Sends someone to the Deep for ten seconds. Only if they allow Psionic horror.
wg-awakening-star-WGPsionicGate = A door is only two places agreeing.
wg-awakening-star-WGPsionicGate-plain = Opens a way to a spot you prepared. Anyone can use it.
# Stands in for Gate while powers that reach across whole ships are switched off.
wg-awakening-star-WGPsionicRecall = Home was only ever one step away.
wg-awakening-star-WGPsionicRecall-plain = Opens a way to a spot you prepared on the same ship. Anyone can use it.
# DRAFT (Claude, 24 December). Yours to change.
wg-awakening-star-WGPsionicFetch = Nobody gets left over there.
wg-awakening-star-WGPsionicFetch-plain = Somebody who is down is at your side, from anywhere you can see them.

# Echo
wg-awakening-echo = A feeling that isn't yours. Someone looking back.
wg-awakening-echo-about = You feel other minds. Know who is behind the wall, step where nobody is looking, leave somebody alone with their own heartbeat, and in the end call something up from the Deep. Quiet, strange, a little frightening.
wg-awakening-star-WGPsionicRead = Every mind is a lit window.
wg-awakening-star-WGPsionicRead-plain = Shows minds through walls, within ten tiles. Follow one for a minute.
wg-awakening-star-WGPsionicUnobserved = Nobody is looking, so it need not be here.
wg-awakening-star-WGPsionicUnobserved-plain = Slip up to eight tiles, as long as nobody is watching either end.
wg-awakening-star-WGPsionicDread = The dark, with a heartbeat in it.
wg-awakening-star-WGPsionicDread-plain = Twenty seconds alone with their own heartbeat. Only if they allow Psionic horror.
wg-awakening-star-WGPsionicSummon = Something in the deep already knows your name.
wg-awakening-star-WGPsionicSummon-plain = Calls an Angler for three minutes. Only Espers see it, until it strikes.
# DRAFTS (Claude, 24 December). Yours to change.
wg-awakening-star-WGPsionicVigil = One window, and you don't look away.
wg-awakening-star-WGPsionicVigil-plain = Always know where one willing person is, and how badly they are doing.
wg-awakening-star-WGPsionicLastWords = The room remembers the last thing it was told.
wg-awakening-star-WGPsionicLastWords-plain = Hear the last words spoken where somebody died.

# Mend
# DRAFTS (Claude, 25 December), all of it. The first two lines are the ones on the picture you said yes to.
wg-awakening-mend = It still remembers being whole. Remind it.
wg-awakening-mend-about = You read a body the way others read a room. Hold a wound shut, quieten the pain, help it heal at its own pace. The doctor still does the mending. You buy them the time.
wg-awakening-star-WGPsionicSounding = Put your ear to them, from over here.
wg-awakening-star-WGPsionicSounding-plain = Reads a body like a health analyzer, from across the room. Theirs or yours.
wg-awakening-star-WGPsionicStaunch = It was only looking for a way out.
wg-awakening-star-WGPsionicStaunch-plain = Holds one bleed shut, inside or out, for as long as you can keep it up.
wg-awakening-star-WGPsionicEase = It still hurts. Only not here.
wg-awakening-star-WGPsionicEase-plain = Moves somebody's pain a long way off. It walks back over a minute and a half.
wg-awakening-star-WGPsionicQuicken = It knows the way. Walk a little faster.
wg-awakening-star-WGPsionicQuicken-plain = For two minutes a body heals itself faster, and gets hungry doing it.
wg-awakening-star-WGPsionicTransference = Half of this is yours now. That's all right.
wg-awakening-star-WGPsionicTransference-plain = Closes one wound, or a broken bone. You take half of it on yourself.
wg-awakening-star-WGPsionicHarbour = Not here. Not while you're standing.
wg-awakening-star-WGPsionicHarbour-plain = Nobody near you dies for thirty seconds. You can't move, and the wounds stay.

## 4. Choosing one

wg-awakening-sure = { $path }, then?
wg-awakening-sure-plain = Its first depth wakes now. The others wait until you go deeper. You can let go of a path later, but not for free.
wg-awakening-sure-yes = Yes. { $path }
wg-awakening-sure-no = Keep looking

wg-awakening-done = { $path }. Oh, that does suit you.
wg-awakening-done-second = { $path }. There's room for two, it seems.
# Under it: the first power that wakes, and its line.
wg-awakening-done-power = { $power }. { $line }
wg-awakening-open = Open your eyes

## 5. Looking at the paths you have, and letting one go

wg-awakening-own = This is what you have made of it.
wg-awakening-own-choose = Let go of this one
# With one path open: back to both of them.
wg-awakening-own-back = Both of them

wg-awakening-release = Let go of { $path }?
wg-awakening-release-plain = Everything on it goes quiet at once. Your colour, your Keystones and your other path stay.
wg-awakening-release-yes = Let { $path } go
wg-awakening-release-no = Keep it
wg-awakening-kept = { $path }. Still yours.
wg-awakening-released = There. Quiet again.
# When there is no other path to choose straight away.
wg-awakening-released-later = There will be room for another when you are deeper again.

# What it costs, under the question. Only the one that is true where they are is shown.
wg-awakening-price-rank = Here, alone, it costs you one level, and what you had gathered towards the next. With a Handler, in the chamber, only what you had gathered.
wg-awakening-price-growth = It costs what you had gathered towards your next level. You are on your first, and that stays.
wg-awakening-price-handler = Somebody is with you. It costs only what you had gathered towards your next level.

## 6. Being pulled out of it

wg-awakening-hurt = Pain. Your eyes are open.
wg-awakening-hurt-plain = Nothing is decided. Come back to it when it's quiet.

## 7. What is written in the chat afterwards
#
# The server sends these three, so a change here shows the next time you start the game.

wg-awakening-chat-first = [color=#8fb8d8][italic]{ $path }. Oh, that does suit you.[/italic][/color]
wg-awakening-chat-second = [color=#8fb8d8][italic]{ $path }. There's room for two, it seems.[/italic][/color]
wg-awakening-chat-released = [color=#8fb8d8][italic]{ $path }.. gone quiet. It was good while it lasted.[/italic][/color]

## 8. The plain window, for players who have turned the scene off

wg-awakening-window = Your path
wg-awakening-window-question = Question { $number } of { $total }
wg-awakening-window-pick = Choose a path
wg-awakening-window-close = Close

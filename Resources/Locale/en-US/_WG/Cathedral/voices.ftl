# What the Shard's people say on the road. The same twelve calls in every round, so whoever learns them has them for good.

wg-cathedral-call-1 = Who keeps the lamp?
wg-cathedral-answer-1 = It is kept.
wg-cathedral-call-2 = What is the hour?
wg-cathedral-answer-2 = The same hour.
wg-cathedral-call-3 = Is there room?
wg-cathedral-answer-3 = There is always room.
wg-cathedral-call-4 = How far is it?
wg-cathedral-answer-4 = As far as you walk.
wg-cathedral-call-5 = Did you shut the door?
wg-cathedral-answer-5 = There was no door.
wg-cathedral-call-6 = What did you leave behind?
wg-cathedral-answer-6 = Nothing that was mine.
wg-cathedral-call-7 = Who comes after you?
wg-cathedral-answer-7 = Whoever came before.
wg-cathedral-call-8 = Are you cold?
wg-cathedral-answer-8 = Not since.
wg-cathedral-call-9 = Were you asleep?
wg-cathedral-answer-9 = I was listening.
wg-cathedral-call-10 = What does it want?
wg-cathedral-answer-10 = It wants for nothing.
wg-cathedral-call-11 = Whose voice is that?
wg-cathedral-answer-11 = It is ours.
wg-cathedral-call-12 = Where does it end?
wg-cathedral-answer-12 = It goes round.
# This one has no answer that anybody gives.
wg-cathedral-call-13 = Who is missing?
# To a visitor who had the answer.
wg-cathedral-call-right = Walk on.
# To a visitor who asks about the steeple or about the crypts. Nobody there speaks of either.
wg-cathedral-asked-steeple = It's the steeple.
wg-cathedral-asked-crypts = There's a cellar.
wg-cathedral-asked-crypts-beadle = Mind the step.
# Who asks one of the twelve on the common channel before a rising, and what an answer is worth to whoever meets them first.
wg-cathedral-caller = Unknown
wg-cathedral-caller-thanks = Thank you for answering. Hardly anybody does.

# Said to a line that nobody walks, by the name of whoever it is kept for.
wg-cathedral-kept-greets = Evening, { $name }. { $call }
# Whoever takes the place that is kept for them, by saying the name or by walking the whole of the line.
wg-cathedral-kept-said = They nod. That's everybody, then.
wg-cathedral-kept-round = You've walked all the way round.
# When a visitor steps out of the space in a procession.
wg-cathedral-file-step = Mind the step.
# On somebody who was a visitor, with your eyes shut.
wg-cathedral-stayed = It's { $name }. { CAPITALIZE(SUBJECT($entity)) } { CONJUGATE-BE($entity) } smiling.

# Said to nobody in particular, the same line all over the world in the same second. $count is everyone near, and one more.
wg-cathedral-road-1 = I had a ship. It's in the wall now. They did a nice job of it.
wg-cathedral-road-2 = My hands stopped shaking on the second day.
wg-cathedral-road-3 = They told us it would be quiet here. It isn't, but you get used to it.
wg-cathedral-road-4 = I used to sleep beside the viewport.
wg-cathedral-road-5 = There were nine of us aboard. All nine of us came.
wg-cathedral-road-6 = There are { $count } of us on this road.
wg-cathedral-road-7 = My sister writes to me. I'll read them when my eyes are open.
wg-cathedral-road-8 = You'll want to walk slower. It's not far if you walk slower.
wg-cathedral-road-9 = I only meant to stay the night.
wg-cathedral-road-10 = I keep thinking about bacon. Isn't that funny?
wg-cathedral-road-11 = My stone is by the third lamp. I nod to it when I go by.
wg-cathedral-road-12 = There's bread, if you haven't eaten. It's still warm.
wg-cathedral-road-13 = We were four days overdue. I wonder if they ever called it in.
wg-cathedral-road-14 = The captain is in the choir now. She has a lovely voice. She never sang aboard.
wg-cathedral-road-15 = I kept the night watch alone for a month once. I wouldn't go back to it.
wg-cathedral-road-16 = You'd be surprised who's here.
wg-cathedral-road-17 = It takes a while to stop counting the days.
wg-cathedral-road-18 = I had a name for this place before I came. I forget what it was.
wg-cathedral-road-19 = Somebody had a good cry here once. We all waited for them.
wg-cathedral-road-20 = I keep thinking I've left the stove on.
wg-cathedral-road-21 = They've made my bed again. I haven't slept in it.
wg-cathedral-road-22 = The tune's not hard. You've been humming it since you landed.
wg-cathedral-road-23 = My brother is out there looking for me. He'll be here soon.
wg-cathedral-road-24 = I know where all of you are going to sit.
wg-cathedral-road-25 = I couldn't tell you what's behind us. We don't turn round.
wg-cathedral-road-26 = We used to play for matches. Now we just say who's won.
wg-cathedral-road-27 = It'll be over the Cells by now. They'll be asking.
wg-cathedral-road-28 = You can walk with it, out by the villages. You have to step along.
wg-cathedral-road-29 = I stood out there a good while myself. You don't notice it.
wg-cathedral-road-30 = She's always at the third lamp about now.
# Instead of one of those, where it is true: when the steeple's shadow is about to come over, and on the open ground round the church.
wg-cathedral-road-coming = Mind, it's coming over. It's only the steeple.
wg-cathedral-road-waiting = Mind the ones who are waiting.

ent-WGMobPilgrim = pilgrim
    .desc = Someone in a hood, barefoot, with their eyes shut.
ent-WGCathedralRobe = pilgrim's robe
    .desc = Heavy cloth. It stops short of the ankles.
ent-WGCathedralHood = pilgrim's hood
    .desc = Deep enough to hide your whole face.
wg-cathedral-pilgrim-shut = { CAPITALIZE(SUBJECT($entity)) } { CONJUGATE-HAVE($entity) } { POSS-ADJ($entity) } eyes shut.
wg-cathedral-pilgrim-open = { CAPITALIZE(SUBJECT($entity)) } { CONJUGATE-BE($entity) } looking at you.
ent-WGCathedralRobePeat = { ent-WGCathedralRobe }
    .desc = { ent-WGCathedralRobe.desc }
ent-WGCathedralHoodPeat = { ent-WGCathedralHood }
    .desc = { ent-WGCathedralHood.desc }
ent-WGCathedralRobeClay = { ent-WGCathedralRobe }
    .desc = { ent-WGCathedralRobe.desc }
ent-WGCathedralRobeWool = { ent-WGCathedralRobe }
    .desc = { ent-WGCathedralRobe.desc }
ent-WGCathedralRobeSoot = { ent-WGCathedralRobe }
    .desc = { ent-WGCathedralRobe.desc }
ent-WGCathedralHoodClay = { ent-WGCathedralHood }
    .desc = { ent-WGCathedralHood.desc }
ent-WGCathedralHoodWool = { ent-WGCathedralHood }
    .desc = { ent-WGCathedralHood.desc }
ent-WGCathedralHoodSoot = { ent-WGCathedralHood }
    .desc = { ent-WGCathedralHood.desc }
ent-WGPilgrimCape = pilgrim's cape
    .desc = A square of rough wool with a hole for the head.
ent-WGPilgrimCloak = pilgrim's cloak
    .desc = A long cloak for the road. The hem is stiff with ash.
ent-WGPilgrimHat = pilgrim's hat
    .desc = A broad felt hat with a hood under it.
ent-WGPilgrimSatchel = pilgrim's satchel
    .desc = A small leather bag on a long strap.
ent-WGPilgrimBundle = pilgrim's bundle
    .desc = A cloth sack tied with cord. You can carry it on your back.
ent-WGPilgrimStaff = pilgrim's staff
    .desc = A knotted stick, worn smooth where the hand goes.
ent-WGPilgrimCapePeat = { ent-WGPilgrimCape }
    .desc = { ent-WGPilgrimCape.desc }
ent-WGPilgrimCapeClay = { ent-WGPilgrimCape }
    .desc = { ent-WGPilgrimCape.desc }
ent-WGPilgrimCapeWool = { ent-WGPilgrimCape }
    .desc = { ent-WGPilgrimCape.desc }
ent-WGPilgrimCloakPeat = { ent-WGPilgrimCloak }
    .desc = { ent-WGPilgrimCloak.desc }
ent-WGPilgrimCloakClay = { ent-WGPilgrimCloak }
    .desc = { ent-WGPilgrimCloak.desc }
ent-WGPilgrimCloakWool = { ent-WGPilgrimCloak }
    .desc = { ent-WGPilgrimCloak.desc }
ent-WGPilgrimHatPeat = { ent-WGPilgrimHat }
    .desc = { ent-WGPilgrimHat.desc }
ent-WGPilgrimHatClay = { ent-WGPilgrimHat }
    .desc = { ent-WGPilgrimHat.desc }
ent-WGPilgrimHatWool = { ent-WGPilgrimHat }
    .desc = { ent-WGPilgrimHat.desc }

# One more than you came with, on the crew channel.
wg-cathedral-here = Here.

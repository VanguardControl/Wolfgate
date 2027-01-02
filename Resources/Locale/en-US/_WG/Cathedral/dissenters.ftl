# Those of the Shard who are awake, and want to be gone from it. They say "I", "maybe" and "sorry", and lose their thread.

ent-WGMobDissenter = { ent-WGMobPilgrim }
    .desc = Someone in a hood, barefoot, with their eyes open.
ent-WGMobDissenterRoad = { ent-WGMobPilgrim }
    .desc = { ent-WGMobDissenter.desc }
ent-WGMobFreed = someone in ordinary clothes
    .desc = They're barefoot, and they keep looking around.
ent-WGCathedralLooseShelf = { ent-WGCathedralShelf }
    .desc = { ent-WGCathedralShelf.desc }
ent-WGCathedralMarkArrow = chalk mark
    .desc = A small arrow, drawn low down where most people wouldn't look.
ent-WGCathedralMarkSafe = chalk mark
    .desc = A small hand with its thumb up, drawn low down where most people wouldn't look.
wg-cathedral-loose-shelf = There's a curved scratch on the floor in front of it.

# Talk.
wg-cathedral-dissenter-hail = You're awake. Sorry. Sorry, come in, shut that.
wg-cathedral-dissenter-awake = They don't look in here. They can't see the chalk. You can stay as long as you like, I think. I think that's how it works.
wg-cathedral-dissenter-road-hail = You're awake. Sorry. Sorry, stand this side of me, would you.
wg-cathedral-dissenter-road-awake = I hum, and they go past. I don't think it has to be the right tune. There's rooms down in the crypts where nobody looks. There's chalk by the doors, low down.
wg-cathedral-dissenter-ask-who = Who are you?
wg-cathedral-dissenter-who = I was a cook. On the, on a hauler. I think it was a hauler. I've stopped shutting my eyes. It's awful out there. Is it always that colour?
wg-cathedral-dissenter-road-who = I was a cook. On the, on a hauler. I think it was a hauler. I've stopped shutting my eyes. It's awful. Is it always this colour?
wg-cathedral-dissenter-who-1 = I drove a loader. Dock 6. No, sorry, dock 4. I had a sister on nights. I keep thinking she'll be wondering where I am.
wg-cathedral-dissenter-who-2 = I did the accounts for a, for a salvage crew. I still count things. There's 48 candles up that steeple. It helps, a bit, counting.
wg-cathedral-dissenter-who-3 = I was only visiting. I came to find somebody. I did find them, I think. They walked straight past me.
wg-cathedral-dissenter-ask-way = How do we get out of here?
wg-cathedral-dissenter-way = There's a chapel with no roof, right at the edge. It's { $side } of here. There's nothing behind the door. Go through it anyway. Somebody marked the last of the way, low down.
wg-cathedral-dissenter-way-none = I don't know. There's the ships. I don't know another way, sorry.
wg-cathedral-dissenter-ask-held = Is one of ours being held?
wg-cathedral-dissenter-held = In the Cells. On the { $side } side. There's a bar in every one of them that comes out. They don't tell you that. I'm telling you that.
wg-cathedral-dissenter-held-none = In the Cells? No. Not when I was last up. Maybe I missed them, sorry.
wg-cathedral-dissenter-ask-bell = What happens at the bell?
wg-cathedral-dissenter-bell = You stop. Please stop. If you stop they go right past.
wg-cathedral-dissenter-ask-box = Is any of what's on these shelves worth taking?
wg-cathedral-dissenter-box = There's one with { $name } on it. That's somebody who's still up there, walking about. About { $steps } steps { $side } of here. If they heard it, maybe. If you stood right next to them.
wg-cathedral-dissenter-box-none = Not that I know of. I only come out to listen. There was one about soup.
wg-cathedral-dissenter-ask-come = Come with us.
wg-cathedral-dissenter-come = Now? Like this? ... Yes. Yes. Don't run. I'll keep up if you don't run.
wg-cathedral-dissenter-ask-leave = We can't take you.
wg-cathedral-dissenter-leave = No. No, that's all right. I've got the bread.
wg-cathedral-dissenter-word = Don't. Don't say that here. They'll think you mean them.
wg-cathedral-dissenter-hums = hums along with the others, a bit off the tune.

# Which way something is.
wg-cathedral-side = { $side ->
    [North] north
    [NorthEast] north-east
    [East] east
    [SouthEast] south-east
    [South] south
    [SouthWest] south-west
    [West] west
   *[NorthWest] north-west
}

# On the way.
wg-cathedral-beadle-astray = One of ours is out of step.
wg-cathedral-beadle-found = There you are. It's this way.
wg-cathedral-dissenter-taken = The beadles have taken { $name } back.
wg-cathedral-dissenter-quiet = I can't hear it any more.
wg-cathedral-dissenter-ashore = I don't know how to sleep in this. There's nobody breathing.
wg-cathedral-dissenter-home = { $name } is home. You were paid ${ $pay }.

# What they tell you once they are at a station.
wg-cathedral-dissenter-tells-rises = It comes up again in about { $minutes } minutes. I can still feel it.
wg-cathedral-dissenter-tells-spot = They've settled where it comes up next. It's { $x }, { $y }.
wg-cathedral-dissenter-tells-feast = They're getting ready for something the next time it comes up. { $feast }, they call it.
wg-cathedral-dissenter-tells-sinks = It goes down in about { $minutes } minutes. Is everyone off?
wg-cathedral-dissenter-tells-tolling = Listen. It's on its way up now.
wg-cathedral-dissenter-tells-nothing = I don't know where it goes. I only walked there.

# Whoever had the place that somebody else has taken.
wg-cathedral-exchange-room = I think somebody's taken my place. Is there room?
wg-cathedral-exchange-home = { $name } came home.

# A way that somebody walked the last time it rose, and that pilgrims have walked again.
wg-cathedral-kept-walk-end = Pilgrims on the Shard walked the way { $name } had walked before: { $tiles } tiles of it.

# Signs that visitors leave for each other.
wg-cathedral-mark-verb = Scratch a Sign
wg-cathedral-mark-arrow = This Way
wg-cathedral-mark-hand = Safe Here
wg-cathedral-mark-barred = Don't Go On
wg-cathedral-mark-danger = Danger
wg-cathedral-mark-skull = Somebody Died Here
wg-cathedral-mark-question = What Is This?
wg-cathedral-mark-paw = Hounds
wg-cathedral-mark-box = Something Is Hidden Here
wg-cathedral-mark-full = There is a sign here already.
wg-cathedral-mark-scrape = Scrape Off
wg-cathedral-mark-scraped = You scrape it away with your heel.
wg-cathedral-mark-scraped-choir = You scrape it away with your heel, so nobody else can follow it.
ent-WGCathedralScratchedArrow = scratched sign
    .desc = An arrow, scratched in with something sharp.
ent-WGCathedralScratchedHand = scratched sign
    .desc = A hand with its thumb up, scratched in with something sharp.
ent-WGCathedralScratchedBarred = scratched sign
    .desc = A ring with a line through it, scratched in with something sharp.
ent-WGCathedralScratchedDanger = scratched sign
    .desc = A triangle with an exclamation mark in it, scratched in with something sharp.
ent-WGCathedralScratchedSkull = scratched sign
    .desc = A skull, scratched in with something sharp.
ent-WGCathedralScratchedQuestion = scratched sign
    .desc = A question mark, scratched in with something sharp.
ent-WGCathedralScratchedPaw = scratched sign
    .desc = A paw print, scratched in with something sharp.
ent-WGCathedralScratchedBox = scratched sign
    .desc = A box with a handle, scratched in with something sharp.

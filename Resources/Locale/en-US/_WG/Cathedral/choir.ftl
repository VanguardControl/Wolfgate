# What the Choir can do on the Shard: lead its people, the pulpit, prayer at the altar and the Chapter House's chart.

wg-cathedral-order-come = Come with Me
wg-cathedral-order-come-all = All of You, Come with Me
wg-cathedral-order-hold = Wait Here
wg-cathedral-order-go = Go Back
wg-cathedral-order-full = No more of them will come with you.
wg-cathedral-order-beadle = Lead on.
wg-cathedral-order-beadle-hold = We'll stand here.

# Places.
wg-cathedral-place-church = The Church
wg-cathedral-place-belfry = Belfry
wg-cathedral-place-organloft = Organ Loft
wg-cathedral-place-charnelhouse = Charnel House
wg-cathedral-place-kennel = Kennel
wg-cathedral-place-cells = Cells
wg-cathedral-place-slipway = Slipway

# The pulpit.
wg-cathedral-pulpit-title = Pulpit
wg-cathedral-pulpit-nothing = Nobody is listening to you.
wg-cathedral-pulpit-beadles = Beadles: { $left } of { $most }
wg-cathedral-pulpit-pews = Pews filled: { $seated } of { $seats }
wg-cathedral-pulpit-send = Free Squads
wg-cathedral-pulpit-send-here = Send
wg-cathedral-pulpit-search-here = Search
wg-cathedral-pulpit-sent = { $count ->
        [0] Every squad is busy.
        [1] One squad is on its way.
       *[other] { $count } squads are on their way.
    }
wg-cathedral-pulpit-searches = { $count ->
        [0] Every squad is busy.
        [1] One squad goes to search there.
       *[other] { $count } squads go to search there.
    }
wg-cathedral-pulpit-ready = The squads can be sent now.
wg-cathedral-pulpit-wait = The squads can be sent again in { $seconds } s.
wg-cathedral-pulpit-stands = { $left ->
        [0] Nothing whole
       *[other] { $left } of { $parts } whole
    }
wg-cathedral-pulpit-turned = Turned by a crew
wg-cathedral-pulpit-broken = Broken
wg-cathedral-pulpit-people = The People
wg-cathedral-pulpit-people-text = Everyone on the roads goes home for 5 minutes. A robe hides nobody until they come out again.
wg-cathedral-pulpit-call-in = Call Them In
wg-cathedral-pulpit-let-them-out = Let Them Out
wg-cathedral-pulpit-in-for = They stay in for another { $time }.
wg-cathedral-pulpit-call-again = They can be called in again in { $time }.
wg-cathedral-pulpit-called-in = They're going home. Anyone still on the road isn't one of them.
wg-cathedral-pulpit-let-out = They're coming out again.
wg-cathedral-pulpit-heard = What Has Been Heard
wg-cathedral-pulpit-quiet = Nothing has been heard.
wg-cathedral-pulpit-noise-some = { $place }: something
wg-cathedral-pulpit-noise-more = { $place }: a good deal
wg-cathedral-pulpit-noise-most = { $place }: shots, or as loud
wg-cathedral-pulpit-sermon = Sermon
wg-cathedral-pulpit-sermon-text = For 60 seconds the whole sector hears what you say at the pulpit. Once each time the Shard rises.
wg-cathedral-pulpit-preach = Begin the Sermon
wg-cathedral-pulpit-speak = The whole sector can hear you now.
wg-cathedral-pulpit-left = The sector can hear you for another { $seconds } s.
wg-cathedral-pulpit-soon = Wait { $seconds } s before the next line.
wg-cathedral-pulpit-over = The sermon is over.
wg-cathedral-pulpit-preached = No more sermons until the Shard next rises.
wg-cathedral-sermon-sender = The Choir
wg-cathedral-sermon-begins = Someone is preaching on the Monolithian Shard.

# Prayer.
wg-cathedral-pray = Pray
wg-cathedral-pray-up = The Shard has already risen.
wg-cathedral-pray-enough = Prayer won't bring it up any sooner this time.
wg-cathedral-pray-nobody = Nobody has been brought to the pews since the last prayer.
wg-cathedral-prayed = { $minutes ->
        [0] It won't come any sooner than it is.
        [1] It will rise a minute sooner.
       *[other] It will rise { $minutes } minutes sooner.
    }

# The Chapter House.
wg-cathedral-chapter-title = Chart of the Sector
wg-cathedral-chapter-feast = The Feast It Keeps
wg-cathedral-chapter-feast-item = { CAPITALIZE($feast) }
wg-cathedral-chapter-any-feast = whichever feast comes
    .menu = Whichever Feast Comes
wg-cathedral-chapter-anywhere = wherever the dead are
wg-cathedral-chapter-unplanned = Nothing is planned for the next rising.
wg-cathedral-chapter-plan = Next rising: { $world }, { $feast }.
wg-cathedral-chapter-is-up = The Shard is up. You can plan the next rising once it's down.
wg-cathedral-chapter-is-torn = The chart has been torn in two.
wg-cathedral-chapter-chosen = Your choice: { $world }, { $feast }.
wg-cathedral-chapter-put-forward = Put This Forward
wg-cathedral-chapter-proposed = { $name }: { $world }, { $feast } ({ $seconds } s)
wg-cathedral-chapter-agree = Agree
wg-cathedral-chapter-forward = Another Choir member has to agree to this plan.
wg-cathedral-chapter-settled = The next rising is settled.
wg-cathedral-chapter-tear = Tear the Chart Up
wg-cathedral-chapter-torn = You tear the chart in two.

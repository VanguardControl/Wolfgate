## Mend: medical aid.

wg-psionics-power-sounding = Sounding
wg-psionics-power-sounding-desc = Read a body from across the room, as closely as any analyzer. Theirs or yours. They'll know they're being looked at.
ent-WGActionPsionicSounding = Sounding
    .desc = Read a body from across the room, as closely as any analyzer. Theirs or yours. They'll know they're being looked at.

wg-psionics-power-staunch = Staunch
wg-psionics-power-staunch-desc = Hold one bleed shut, inside or out. It isn't treated, only held. One Focus every twenty seconds. Use it again to let go.
ent-WGActionPsionicStaunch = Staunch
    .desc = Hold one bleed shut, inside or out. It isn't treated, only held. One Focus every twenty seconds. Use it again to let go.

wg-psionics-power-ease = Ease
wg-psionics-power-ease-desc = Move somebody's pain a long way off. It walks back over a minute and a half.
ent-WGActionPsionicEase = Ease
    .desc = Move somebody's pain a long way off. It walks back over a minute and a half.

wg-psionics-power-quicken = Quicken
wg-psionics-power-quicken-desc = For two minutes a body mends all over, even one that never heals by itself. Wounds, blood, organs, poison. It'll want feeding.
ent-WGActionPsionicQuicken = Quicken
    .desc = For two minutes a body mends all over, even one that never heals by itself. Wounds, blood, organs, poison. It'll want feeding.

wg-psionics-power-transference = Transference
wg-psionics-power-transference-desc = Take somebody's worst wound on yourself. It closes on them, and opens on you at half the size. Aim at a part to choose. Broken bones count.
ent-WGActionPsionicTransference = Transference
    .desc = Take somebody's worst wound on yourself. It closes on them, and opens on you at half the size. Aim at a part to choose. Broken bones count.

wg-psionics-power-harbour = Harbour
wg-psionics-power-harbour-desc = Nobody dies within six tiles of you for thirty seconds, and nothing hurts them. Stand still. It doesn't choose sides, and the wounds are all there afterwards. So is the pain.
ent-WGActionPsionicHarbour = Harbour
    .desc = Nobody dies within six tiles of you for thirty seconds, and nothing hurts them. Stand still. It doesn't choose sides, and the wounds are all there afterwards. So is the pain.

## What it feels like, and why it won't

wg-psionics-sounding-felt = Somebody is looking you over, very carefully.

wg-psionics-staunch-nothing = Nothing's bleeding.
wg-psionics-staunch-held = You hold the { $part } shut.
wg-psionics-staunch-felt = Something takes hold of your { $part }. The bleeding stops.
wg-psionics-staunch-gone = Whatever had hold of your { $part } lets go. It's bleeding again.
# $who is the body held.
wg-psionics-staunch-examine = { CAPITALIZE(POSS-ADJ($who)) } [color={ $colour }]{ $part }[/color] is being held shut. You can't see what by.

wg-psionics-ease-nothing = Nothing hurts.
wg-psionics-ease-felt = The pain goes a long way off.

wg-psionics-quicken-felt = Your heart picks up. The rest of you follows.
wg-psionics-quicken-gone = Your body settles back to its own pace.
wg-psionics-quicken-examine = { CAPITALIZE(SUBJECT($who)) } { CONJUGATE-BE($who) } healing faster than anybody should.

wg-psionics-transference-nothing = There's no wound here you can take.
wg-psionics-transference-pumping = It's bleeding too fast to take. Hold it shut first.
wg-psionics-transference-closed = Your { $part } remembers how it was.
wg-psionics-transference-taken = It opens on your own { $part }, half the size.

wg-psionics-harbour-felt = It goes very still. Nothing hurts. Nobody dies here.

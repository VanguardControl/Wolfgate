wg-thaven-cairn-examine = { $builder } built it.
wg-thaven-cairn-examine-added = Stones were laid on top by { $names }.
wg-thaven-cairn-added = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "lay", "lays") } a stone on the cairn.
wg-thaven-cairn-already = One of these stones is yours already.
wg-thaven-cairn-full = Another stone would bring it down.

wg-thaven-cairn-verb-let-go = Sit and Let a Mood Go
wg-thaven-cairn-verb-let-go-message = Sit still for a minute. Another Mood comes in its place, and you can't choose which.
wg-thaven-cairn-verb-note = Sit and Look Back
wg-thaven-cairn-verb-note-message = Sit still for a minute and note that you kept your code. Your Moods stay as they are.
wg-thaven-cairn-sit = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "sit", "sits") } with the stones.
wg-thaven-cairn-wait = { $minutes ->
    [one] The stones have heard enough from you. Come back in a minute.
   *[other] The stones have heard enough from you. Come back in { $minutes } minutes.
}
wg-thaven-cairn-swapped = You let the Mood go, and another one settles in.
wg-thaven-cairn-nothing = No other Mood comes to you. The old one stays.
wg-thaven-cairn-noted = You look back over the day. You kept your code.

ent-WGThavenCairn = cairn
    .desc = Rocks stacked with care. Thaven sit with these when a Mood weighs on them.

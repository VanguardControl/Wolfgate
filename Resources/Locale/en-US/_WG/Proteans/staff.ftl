## Staff verbs (draft)
wg-protean-staff-category = Protean
wg-protean-staff-verb-mass = Set nanomass
wg-protean-staff-verb-collapse = Collapse
wg-protean-staff-verb-rebuild = Rebuild now
wg-protean-staff-verb-release = End control
wg-protean-staff-verb-eject = Eject rider
wg-protean-staff-verb-pick = Pick as rider
wg-protean-staff-verb-ride = Put { $name } on them
wg-protean-staff-verb-shape = End shape
wg-protean-staff-verb-unstaple = Pull staple
wg-protean-staff-verb-staple = Put staple back
wg-protean-staff-verb-suit-show = Suit: show
wg-protean-staff-verb-suit-give = Suit: give
wg-protean-staff-verb-suit-take = Suit: take
wg-protean-staff-verb-suit-restore = Suit: restore the last one lost
wg-protean-staff-verb-suit-clear = Suit: clear starvations
wg-protean-staff-verb-suit-bring = Suit: hand it over now
wg-protean-staff-mass-prompt = Nanomass, 0 to 100
wg-protean-staff-plates-give = Plates to give, or none for the harness alone. "all" gives every one.
wg-protean-staff-plates-take = Plates to take, or none to take the whole suit.
wg-protean-staff-plates-unknown = No such plate: { $plates }.
wg-protean-staff-done = Done.
wg-protean-staff-fail-mass = That isn't a Protean with a seed.
wg-protean-staff-fail-collapse = They have collapsed already, or can't.
wg-protean-staff-fail-rebuild = They haven't collapsed.
wg-protean-staff-fail-release = Nobody is driving that body.
wg-protean-staff-fail-eject = Nobody is riding there.
wg-protean-staff-fail-ride = That can't go on them. A collapsed or bonded Protean can't ride, and a host carries one at most.
wg-protean-staff-fail-shape = They are in their own shape.
wg-protean-staff-fail-unstaple = That Protean has no staple in it.
wg-protean-staff-fail-staple = Only a Protean whose staple was pulled can be put back.
wg-protean-staff-ejected = Staff took the Protean off you.

## Staff and the bonded suit (draft)
wg-protean-staff-suit-done = The suit was changed.
wg-protean-staff-suit-nothing = Nothing changed. They may own it already, own none, have lost none, be a Protean, or have a harness out.
wg-bonded-suit-staff-show = { $name } (slot { $slot }) owns a bonded suit. Found: { $found }. Plates: { $plates }. Found plates: { $foundPlates }. Modules: { $modules }. Starved: { $neglect }. Harness out: { $harness }.
wg-bonded-suit-staff-show-lost = { $name } (slot { $slot }) owns no bonded suit. The last one they lost had these plates: { $plates }.
wg-bonded-suit-staff-show-none = { $name } (slot { $slot }) owns no bonded suit and has lost none.
wg-bonded-suit-staff-given = Staff gave { $name } a bonded suit or plates for it.
wg-bonded-suit-staff-taken = Staff took { $name }'s bonded suit or some of its plates.
wg-bonded-suit-staff-restored = Staff gave { $name } back the bonded suit they lost.
wg-bonded-suit-staff-cleared = Staff cleared the starvations of the Protean in { $name }'s bonded harness.

## protean command (draft)
cmd-protean-desc = Controls a Protean in the round: its mass, collapse, rider, shape and staple.
cmd-protean-help = Usage: { $command } <entity> <action> [mass or host]
    The entity can be the Protean, its shape, seed or harness, or whoever wears it.
    mass <0-100>: sets its nanomass
    collapse, rebuild: drops it into its seed, or stands it up now
    release: ends its control of its host
    eject: takes it off its host
    ride <host>: puts it on a host
    shape: ends a puddle, animal or copied object
    unstaple, staple: pulls a bonded Protean's staple, or puts a pulled one back
cmd-protean-invalid = Expected an entity and an action.
cmd-protean-needs-mass = Expected the mass to set.
cmd-protean-needs-host = Expected the host to put it on.
cmd-protean-hint-target = <entity>
cmd-protean-hint-action = <action>
cmd-protean-hint-extra = [mass or host entity]

## bondedsuit command (draft)
cmd-bondedsuit-desc = Shows or changes the bonded suit a character owns, online or not.
cmd-bondedsuit-help = Usage: { $command } <player> <action> [plates...] [slot=number]
    Without a slot it is the character they have selected.
    show: what they own, or last lost
    give, take: the harness and any plates named. Taking with none named takes everything. What is given can't be sold.
    restore: gives back the last suit they lost to a lapse, a theft or a pulled staple
    clear: clears its starvations
    bring: puts the harness on them now, if none of theirs is out
cmd-bondedsuit-invalid = Expected a player and an action.
cmd-bondedsuit-no-character = No such player, or no character in that slot.
cmd-bondedsuit-hint-player = <player>
cmd-bondedsuit-hint-action = <action>
cmd-bondedsuit-hint-plates = [plates] [slot=number]

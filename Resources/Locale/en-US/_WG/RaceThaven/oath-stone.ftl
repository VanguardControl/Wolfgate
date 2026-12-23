wg-thaven-rock-verb = Break Off a Rock

wg-thaven-oath-verb-carve = Carve an Oath
wg-thaven-oath-verb-carve-message = Carve a promise into this rock. Someone else has to set their mark on it before it counts.
wg-thaven-oath-dialog-title = Carve an Oath
wg-thaven-oath-dialog-prompt = What do you promise? Up to { $max } characters, and it can't be changed later.
wg-thaven-oath-too-long = That won't fit. A stone holds { $max } characters.
wg-thaven-oath-no-rock = You need to hold the rock you carve.
wg-thaven-oath-too-many = You already keep as many oaths as you can. Settle one first.
wg-thaven-oath-carved = You carve your promise. Hold the stone out to someone, so that they can set their mark.

wg-thaven-oath-verb-offer = Offer the Oath
wg-thaven-oath-verb-offer-message = Ask them to set their mark beside yours. They can read it first.
wg-thaven-oath-not-yours = Only the one who carved an unmarked stone can offer it.
wg-thaven-oath-not-held = You have to hold the stone.
wg-thaven-oath-far = { CAPITALIZE(THE($person)) } can't set a mark from there.
wg-thaven-oath-asked = You have only just asked { THE($person) }.
wg-thaven-oath-offered = You hold the stone out to { THE($person) }.
wg-thaven-oath-offer = { CAPITALIZE(THE($carver)) } holds out a stone and asks for your mark.
wg-thaven-oath-offer-words = { $carver } offers you an oath: "{ $words }" Click the alert to set your mark beside it.
wg-thaven-oath-missed = The mark can't be set now.
wg-thaven-oath-sworn = { CAPITALIZE(THE($carver)) } and { THE($marker) } set their marks on a stone.

wg-thaven-oath-alert-name = An oath
wg-thaven-oath-alert-desc = Someone holds out a stone with a promise on it. The words are in your chat. Click to set your mark beside theirs, or leave it.

wg-thaven-mood-oath-name = An Oath
wg-thaven-mood-oath-desc = You gave { $person } your word: "{ $words }"

wg-thaven-oath-examine-words = { $carver } promises: "{ $words }"
wg-thaven-oath-examine-unmarked = There is no second mark on it yet.
wg-thaven-oath-examine-marked = { $marker } has set a mark beside it.
wg-thaven-oath-examine-kept = [color=#8fce6a]Kept[/color], says { $person }, { $when }.
wg-thaven-oath-examine-broken = [color=#e0605a]Broken[/color], says { $person }, { $when }.
wg-thaven-oath-when = at { $time } on { $day }

wg-thaven-oath-verb-kept = Declare It Kept
wg-thaven-oath-verb-broken = Declare It Broken
wg-thaven-oath-verb-settle-message = The stone will say so for good.
wg-thaven-oath-kept = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "declare", "declares") } an oath kept.
wg-thaven-oath-broken = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "declare", "declares") } an oath broken.

ent-WGThavenOathStone = oath stone
    .desc = A flat stone with a promise carved into it.

# Echo: the powers
wg-psionics-power-read = Read
wg-psionics-power-read-desc = With Sense on, feel minds through walls within ten tiles. Spend one Focus to follow one of them for a minute.
ent-WGActionPsionicRead = Read
    .desc = With Sense on, feel minds through walls within ten tiles. Spend one Focus to follow one of them for a minute.

wg-psionics-power-vigil = Vigil
wg-psionics-power-vigil-desc = One person who has said yes. You know which way they are and how badly they're doing. Use it on them again to stop.
ent-WGActionPsionicVigil = Vigil
    .desc = One person who has said yes. You know which way they are and how badly they're doing. Use it on them again to stop.

wg-psionics-power-unobserved = Unobserved
wg-psionics-power-unobserved-desc = Slip up to eight tiles along a walkable path with no doors. Nobody can be watching either end.
ent-WGActionPsionicUnobserved = Unobserved
    .desc = Slip up to eight tiles along a walkable path with no doors. Nobody can be watching either end.

wg-psionics-power-last-words = Echo of the Dead
wg-psionics-power-last-words-desc = The last words spoken where somebody died. Sense shows you the places. A Judge would pay for that.
ent-WGActionPsionicLastWords = Echo of the Dead
    .desc = The last words spoken where somebody died. Sense shows you the places. A Judge would pay for that.

wg-psionics-power-dread = Dread
wg-psionics-power-dread-desc = Twenty seconds alone with their heartbeat. They drop what they're holding and their aim shakes. Requires Psionic horror.
ent-WGActionPsionicDread = Dread
    .desc = Twenty seconds alone with their heartbeat. They drop what they're holding and their aim shakes. Requires Psionic horror.

wg-psionics-power-summon = Summon
wg-psionics-power-summon-desc = Call an Angler for three minutes. Only Espers see it until it strikes. A cold touch, then silence.
ent-WGActionPsionicSummon = Summon
    .desc = Call an Angler for three minutes. Only Espers see it until it strikes. A cold touch, then silence.

# Unobserved
wg-psionics-unobserved-watched = Someone's looking.
wg-psionics-unobserved-no-way = You couldn't walk there.

# Vigil
alerts-wg-psionic-vigil-name = Vigil
alerts-wg-psionic-vigil-desc = An Esper is keeping an eye on you. They know which way you are and how you're doing. Click to send them away.
wg-psionics-ask-vigil-title = Vigil
wg-psionics-ask-vigil-text = { $name } would like to keep a Vigil over you.

    They'd always know which way you are and how badly you're doing. Nothing else. You can end it whenever you like.
wg-psionics-ask-vigil-yes = Let Them
wg-psionics-ask-vigil-no = No, Thank You
wg-psionics-vigil-cannot = You can't ask them that now.
wg-psionics-vigil-asked = You ask { $name }. Give them a moment.
wg-psionics-vigil-no = They'd rather you didn't.
wg-psionics-vigil-yes = { $name } lets you in.
wg-psionics-vigil-ended = You leave { $name } be.
wg-psionics-vigil-sent-away = { $name } would like to be alone.
wg-psionics-vigil-alone = Nobody's watching over you now.
wg-psionics-vigil-lost = You can't feel { $name } any more.
wg-psionics-vigil-dying = { $name } is dying.
wg-psionics-vigil-dead = { $name } is dead.
wg-psionics-vigil-back = { $name } is still with you.

# Echo of the Dead
wg-psionics-last-words-none = Nobody died here. Not lately.
wg-psionics-last-words-when = { $minutes ->
        [0] Somebody died here. Just now.
        [one] Somebody died here, a minute ago.
       *[other] Somebody died here, { $minutes } minutes ago.
    }
wg-psionics-last-words-own = { $whisper ->
        [true] Their own voice, barely: "{ $words }"
       *[false] Their own voice: "{ $words }"
    }
wg-psionics-last-words-voice = { $voice ->
        [1] Somebody
        [2] Somebody else
        [3] A third voice
       *[other] Another voice
    }{ $whisper ->
        [true] , under their breath
       *[false] {""}
    }: "{ $words }"
wg-psionics-last-words-over = Then nothing.
wg-psionics-last-words-silence = Nobody said a word.
wg-psionics-last-words-lost = You lose the thread of it.

# Dread
wg-psionics-dread-begin = Something under the floor just noticed you.

# Summon and the Angler
wg-psionics-summon-already = Your Angler's already here.
wg-psionics-summon-no-room = No room for it here.
ent-MobWGPsionicAngler = angler
    .desc = One eye, a black shell and a sudden chill.
wg-psionics-angler-role = Angler
wg-psionics-angler-role-desc = Called up for three minutes. Stay close to your Esper.
wg-psionics-angler-role-rules = You're an [color=#6fb6ff][bold]Angler[/bold][/color]. Serve the Esper who called you. Stay close. You've only a few minutes together.

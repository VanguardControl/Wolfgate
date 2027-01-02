cmd-wg_psion-desc = Inspect or edit an Esper.
cmd-wg_psion-help = Usage: {$command} info <player> | make <player> [level 0-6] [primary] [secondary] | remove <player> | holds <player> <holds> [debt] | burn <player> <0-3|out> | keystone <player> <keystone> [grant|revoke] | experience <player> <amount> | attention <player> <value> | response <player> <headache|nosebleed|whisper|vision|silence|still|release> | deep <player> [seconds] | awaken <player> | astral <player> [on|off] | coherency <player> <player> [0-100]
cmd-wg_psion-no-player = No active body for { $name }.
cmd-wg_esper_file-desc = Read, write or clear an Esper's file on Academy Arxum's register.
cmd-wg_esper_file-help = Usage: {$command} show <player> | see <player> <reading|stillness|blindplate|controlledcast|taught> | entry <player> [words] | forget <player>
cmd-wg_esper_file-no-character = No body with a saved character for { $name }.
cmd-wg_esper_file-file = { $number } { $name }. { $certificate }. Seen: { $seen }. Handler's entry: { $entry }
cmd-wg_esper_file-none = { $name } isn't on the register.
cmd-wg_esper_file-hint-entry = What the Handler's entry says. Nothing clears it.
cmd-wg_esper_file-arxum = Academy Arxum
cmd-wg_psion-not-psion = { $name } isn't an Esper.
cmd-wg_psion-no-discipline = No such discipline.
cmd-wg_psion-synthetic = { $name } is in a synthetic body, and nothing synthetic can be an Esper. Their character has to be Organic.
cmd-wg_psion-awakened = { $name } starts over with no path, and their awakening has begun.
cmd-wg_psion-removed = { $name } is no longer an Esper.
cmd-wg_psion-burnt = Changed how badly { $name } is burnt.
cmd-wg_psion-keystone-done = Updated Keystone · { $keystone }
cmd-wg_psion-keystone-failed = No change. Check the Keystone ID and current grant for { $keystone }.
cmd-wg_psion-answered = Response · { $answer }
cmd-wg_psion-deep-sent = { $name } is in the Deep for { $seconds } seconds.
cmd-wg_psion-deep-failed = Can't send { $name } to the Deep. Check their location and whether they're alive.
cmd-wg_psion-deep-back = Recalled { $name } if they were in the Deep.
cmd-wg_psion-info = { $entity } · Level { $rank } · { $primary } { $primaryDepth } / { $secondary } { $secondaryDepth } · Focus { $holds }/{ $capacity } · Debt { $debt } · Field { $field } · { $quiet } · Attention { $attention } · XP { $experience }/{ $needed } · Powers { $powers }
cmd-wg_psion-hint-player = Player
cmd-wg_psion-hint-rank = Power level, 0 (latent) to 6
cmd-wg_psion-hint-discipline = Discipline
cmd-wg_psion-hint-holds = Focus
cmd-wg_psion-hint-debt = Borrowed Focus
cmd-wg_psion-hint-burn = Resonance burn, 0 (none) to 3, or burnt out
cmd-wg_psion-hint-keystone = Keystone
cmd-wg_psion-hint-experience = Experience to add
cmd-wg_psion-hint-attention = Attention, 0 and up
cmd-wg_psion-hint-deep = Seconds in the Deep (up to 300). Omit to recall.

cmd-wg_esper_lab-desc = Build a separate Esper test lab.
cmd-wg_esper_lab-help = Usage: {$command} [Esper's player name] [other players...]. The first player is made a level 6 Esper with both Celestial Keystones and everyone named is brought to the lab.
cmd-wg_esper_lab-done = Esper lab built as grid {$grid}.
wg-esper-lab-room-name = Esper Lab

cmd-wg_floor-desc = Make the lab's sensor floor nearest you do something.
cmd-wg_floor-help = Usage: {$command} write <words> | visit | burn
    write: spells a word in Silence code, one letter to a cell, if a row is long enough.
    visit: lights a trail across the floor by itself.
    burn: burns out the cell you're standing on.
cmd-wg_floor-hint = write, visit or burn
cmd-wg_floor-no-floor = There's no sensor floor within 14 tiles of you.
cmd-wg_floor-no-room = No row of cells is long enough for that.
cmd-wg_floor-no-cell = You're not standing on a cell that can burn.
cmd-wg_floor-done = Done.

cmd-wg_psion_flash-desc = Preview the Overdraw flash on your screen.
cmd-wg_psion_flash-help = Usage: {$command} [times slower, 1 to 40]

cmd-wg_awakening-desc = Plays the awakening for you alone. Nothing about your character changes.
cmd-wg_awakening-help = Usage: {$command} [all | ask <question> | sky | second | own | alone]
cmd-wg_awakening-no = Can't close your eyes right now. You need a body, and your own view of the game.
cmd-wg_awakening-hint-ask = Which question, from 1
cmd-wg_psion-astral-on = { $name } is Astral.
cmd-wg_psion-astral-off = { $name } is no longer Astral.
cmd-wg_psion-coherency = Coherency between { $one } and { $other } · { $strength }/100
cmd-wg_psion-coherency-failed = Both need to have spawned as saved characters, and a moment for their records to load.
cmd-wg_psion-hint-coherency = Strength from 0 to 100

cmd-wg_certificate-desc = Opens an Esper's certificate for you alone, to look at its words. It signs nothing.
cmd-wg_certificate-help = Usage: {$command} [spark | luminary | radiant | astral] [withdrawn | write]
cmd-wg_certificate-name = Nobody Yet
cmd-wg_certificate-handler = Ada Marsh
cmd-wg_certificate-envoy = Rowan Hale
cmd-wg_certificate-entry = Steady hands. Ask before you touch their shoulder.

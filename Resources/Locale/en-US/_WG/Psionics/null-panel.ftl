cmd-wg_nullpanel-desc = Open Null's panel for Espers, announcements and settings.
cmd-wg_nullpanel-help = Usage: {$command}

wg-null-panel-title = Null
wg-null-panel-button = Null (Espers)
wg-null-panel-tab-psions = Espers
wg-null-panel-tab-voice = Her Voice
wg-null-panel-tab-numbers = Settings

wg-null-panel-done = Done.
wg-null-panel-sent = Sent.
wg-null-panel-unknown = Unknown choice.
wg-null-panel-gone = They've gone.
wg-null-panel-not-psion = They aren't an Esper.
wg-null-panel-no-offer = Already an Esper, synthetic, or no player present.
wg-null-panel-synthetic = They're synthetic, so they can't be an Esper. Their character has to be Organic.

# The list and the selected player
wg-null-panel-psions-only = Espers Only
wg-null-panel-row-psion = { $name } · level { $rank } · { $holds }/{ $capacity } · attention { $attention }
wg-null-panel-row-plain = { $name } · company { $company }
wg-null-panel-nobody = [color=#8fa3b8]Pick someone from the list.[/color]
wg-null-panel-none = None
wg-null-panel-yes = yes
wg-null-panel-no = no
wg-null-panel-detail-title = [bold]{ $name }[/bold] [color=#8fa3b8]({ $player })[/color]
wg-null-panel-detail = Level { $rank } · { $primary } / { $secondary }
    Focus [bold]{ $holds }[/bold]/{ $capacity } · Debt { $debt } · Field { $field } · { $quiet } · Interference { $interference }/100
    Attention [bold]{ $attention }[/bold] · Stage { $rung }/6 · Recently borrowed { $blood } · Stilled { $stilled } s
    XP { $experience }/{ $needed } · Trial ready { $trial } · Company { $company }
    Powered implants { $chrome } · Keystones { $keystones }
wg-null-panel-detail-plain = No abilities · Company { $company } · Powered implants { $chrome } · Eligible for offer { $fits }
wg-null-panel-quiet-silent = silent
wg-null-panel-quiet-quiet = quiet
wg-null-panel-quiet-murmur = a murmur
wg-null-panel-quiet-loud = loud
wg-null-panel-quiet-dampened = dampened

wg-null-panel-heading-psion = Character
wg-null-panel-rank = Level
wg-null-panel-rank-0 = 0 · Latent
wg-null-panel-rank-1 = 1 · Primary 1
wg-null-panel-rank-2 = 2 · Primary 2
wg-null-panel-rank-3 = 3 · Secondary 1
wg-null-panel-rank-4 = 4 · Primary 3
wg-null-panel-rank-5 = 5 · Secondary 2
wg-null-panel-rank-6 = 6 · Primary 4
wg-null-panel-set = Set
wg-null-panel-give = Give
wg-null-panel-grant = Grant
wg-null-panel-revoke = Revoke
wg-null-panel-remove = Unmake
wg-null-panel-offer = Offer Latency
wg-null-panel-offer-tooltip = Invite them to become a latent Esper. They can decline.
wg-null-panel-primary = Primary
wg-null-panel-secondary = Secondary
wg-null-panel-holds = Focus
wg-null-panel-attention = Attention
wg-null-panel-experience = Experience
wg-null-panel-keystone = Keystone
wg-null-panel-astral = Astral
wg-null-panel-astral-tooltip = Appoints them Astral. They see it on their HUD. It gives no power.
wg-null-panel-bar = No Undercurrent
wg-null-panel-bar-tooltip = Hides this Esper's Undercurrent page.

wg-null-panel-heading-answers = Null's Attention
wg-null-panel-words-placeholder = Optional line for Whisper or Her eyes. Leave blank for Null's own words.
wg-null-panel-headache = Headache
wg-null-panel-nosebleed = Nosebleed
wg-null-panel-whisper = Whisper
wg-null-panel-eyes = Her Eyes
wg-null-panel-silence = Be Silent
wg-null-panel-minutes = Minutes
wg-null-panel-still = The Stilling
wg-null-panel-release = End Stilling
wg-null-panel-look-through = Let Her Look Through Them
wg-null-panel-look-through-tooltip = Full Focus and black eyes for one minute, then twice the usual Stilling.

# Her voice
wg-null-panel-heading-announce = Announcement
wg-null-panel-mode = Written
wg-null-panel-mode-words = In words
wg-null-panel-mode-code = Silence code
wg-null-panel-mode-sealed = Sealed
wg-null-panel-mode-words-hint = Everyone reads it.
wg-null-panel-mode-code-hint =
    Everyone sees the shapes. Espers also see the words.
    The shapes are consistent. A patient reader might learn them.
wg-null-panel-mode-sealed-hint =
    Everyone sees shapes only.
    Letters are shuffled. The final shapes will differ from this preview.
wg-null-panel-sender = From
wg-null-panel-title-placeholder = Optional title
wg-null-panel-body-placeholder = What she says
wg-null-panel-preview = Esper preview
wg-null-panel-chip = Show a Banner Too
wg-null-panel-announce = Speak
wg-null-panel-heading-presence = Her Presence
wg-null-panel-presence-hint = Briefly mute the sound and cool the screen edges for everyone.
wg-null-panel-presence-doubt = A doubt
wg-null-panel-presence-hush = A hush
wg-null-panel-presence-weight = A weight
wg-null-panel-presence-placeholder = Optional line for everyone
wg-null-panel-presence-send = Send to Everyone
wg-null-panel-heading-floor = Sensor Floor
wg-null-panel-floor-hint = The nearest sensor floor within 14 tiles. The words appear in Silence code.
wg-null-panel-floor-still = STILL
wg-null-panel-floor-see = I SEE YOU
wg-null-panel-floor-enough = THAT WAS ENOUGH
wg-null-panel-floor-visit = Send a Visitor

wg-null-panel-heading-scout = The Fleet's Scout
wg-null-panel-scout-hint =
    Only Espers see the scout. The field is stronger near it.
    It avoids ADS patrols unless held in place. Controls affect this map.
wg-null-panel-scout-nowhere = You're off the map.
wg-null-panel-scout-none = No scout on this map.
wg-null-panel-scout-at = { $x }, { $y } · { $distance } tiles away · { $held ->
        [true] holding position
       *[false] wandering
    }.
wg-null-panel-scout-no-shrine = No shrine on this map.
wg-null-panel-scout-summon = Bring It Here
wg-null-panel-scout-under = Under a Shrine
wg-null-panel-scout-under-tooltip = It passes beneath the shrine nearest you, then wanders. Takes about half a minute.
wg-null-panel-scout-release = Let It Wander
wg-null-panel-scout-dismiss = Send It Away

# Switches, Keystones and numbers
wg-null-panel-heading-switches = Switches
wg-null-panel-switch-enabled = Enable psionics
wg-null-panel-switch-enabled-tooltip = Off stops all drawing and casting.
wg-null-panel-switch-autonomy = Automatic responses (opt in)
wg-null-panel-switch-autonomy-tooltip = Null responds to attention, from a headache through to the Stilling. Turn off for manual control.
wg-null-panel-switch-shipscale = Ship-scale powers
wg-null-panel-switch-shipscale-tooltip = Turn off to replace Dead Ship and Gate with Dead Calm and Recall.
wg-null-panel-switch-undercurrent = The Undercurrent
wg-null-panel-switch-undercurrent-tooltip = Turn off to hide the roleplay page for everyone.
wg-null-panel-switch-progression = Earn experience
wg-null-panel-switch-progression-tooltip = Stillness, careful use and company earn XP. Turn off for manual grants only.
wg-null-panel-switch-offers = Automatic offers (opt in)
wg-null-panel-switch-offers-tooltip = Requires automatic responses. Offers can be declined.
wg-null-panel-heading-keystones = Keystones
wg-null-panel-keystones-hint = Turn a Keystone off to block its use without revoking it.
wg-null-panel-keystone-allowed = Allow { $keystone }
wg-null-panel-heading-numbers = Tuning
wg-null-panel-standard = default { $value }

wg-null-var-wg-psionics-draw-seconds = Seconds per Focus in quiet
wg-null-var-wg-psionics-draw-ceiling = Noise level that stops drawing
wg-null-var-wg-psionics-draw-sunk = Draw multiplier in Stillwater or while sunk
wg-null-var-wg-psionics-slip-seconds = Seconds per Focus lost at peak noise
wg-null-var-wg-psionics-slip-floor = Noise level that starts draining Focus
wg-null-var-wg-psionics-slip-dampened = Seconds per Focus lost to dampening
wg-null-var-wg-psionics-overdraw-max = Maximum Focus borrowed
wg-null-var-wg-psionics-overdraw-blackout = Blackout duration at the borrowing limit (s)
wg-null-var-wg-psionics-overdraw-brain-chance = Brain injury chance at full strain (0–1)
wg-null-var-wg-psionics-overdraw-brain = Brain damage per borrowed Focus on injury
wg-null-var-wg-psionics-overdraw-stamina = Stamina lost per borrowed Focus
wg-null-var-wg-psionics-field-band-falloff = Field loss per band from Central
wg-null-var-wg-psionics-field-anchor-floor = Field fraction with all anchors down
wg-null-var-wg-psionics-field-floor = Minimum field strength
wg-null-var-wg-psionics-field-scout-bonus = Field bonus beside the scout
wg-null-var-wg-psionics-field-scout-range = Scout influence range on the sector map
wg-null-var-wg-psionics-defcon-noise = Added noise per DEFCON step below 5
wg-null-var-wg-psionics-chrome-factor = Hostile effect duration multiplier with powered implants
wg-null-var-wg-psionics-null-attention-decay = Attention lost per quiet minute
wg-null-var-wg-psionics-null-attention-hold = Attention per Focus spent
wg-null-var-wg-psionics-null-attention-debt = Attention per Focus borrowed
wg-null-var-wg-psionics-null-stilling-minutes = Stilling duration (min)
wg-null-var-wg-psionics-null-silence-seconds = Forced silence duration (s)
wg-null-var-wg-psionics-null-look-through-seconds = Time looking through an Esper (s)
wg-null-var-wg-psionics-null-offer-company = Company required for an offer
wg-null-var-wg-psionics-null-offer-chance = Offer chance per eligible player per minute
wg-null-var-wg-psionics-null-offer-limit = Automatic offers (opt in) per round
wg-null-var-wg-psionics-rank-experience = Level 1 XP and increase per level
wg-null-var-wg-psionics-experience-stillness-cap = Stillness XP cap per round
wg-null-var-wg-psionics-experience-use-cap = Careful use XP cap per round
wg-null-var-wg-psionics-experience-company-cap = Company XP cap per round
wg-null-var-wg-psionics-experience-affinity-bonus = Extra XP on the path they lean towards (don't tell them)
wg-null-var-wg-psionics-practice-uses = Uses before a new power stops burning (0 = never burns)
wg-null-var-wg-psionics-practice-rest-seconds = Wait before the same new power teaches again (s)
wg-null-var-wg-psionics-practice-burn = Highest strain a new power can cause (0–2)
wg-null-var-wg-psionics-scan-rest-seconds = Wait between an Esper's own scans (s)
wg-null-var-wg-psionics-scan-handler-seconds = Wait before a Handler can start another (s)
wg-null-var-wg-psionics-tremor-seconds = Shaking hands after a power in noise (s, twice that where it's loud)
wg-null-var-wg-psionics-tremor-slip-chance = Chance something slips from shaking hands (0–1)
wg-null-var-wg-psionics-ringing-seconds = Ringing ears after a capstone (s)
wg-null-var-wg-psionics-last-chance = Chance of one more rescue in a burnout (0–1)
wg-null-var-wg-psionics-trade-level = Power level needed to give a life for a life
wg-null-var-wg-psionics-coherency-care = Coherency from finished care
wg-null-var-wg-psionics-coherency-work = Coherency from shared work
wg-null-var-wg-psionics-coherency-cap = Coherency cap per pair per round
wg-null-var-wg-psionics-coherency-rest-seconds = Wait before the same pair can gain again (s)
wg-null-var-wg-psionics-coherency-bonus = Bonus at full Coherency (0–1)
wg-null-var-wg-psionics-coherency-range = How near a partner helps recovery (tiles)
wg-null-var-wg-psionics-shrine-scout-chance = Chance the scout passes under a shrine, each visit (0–1)

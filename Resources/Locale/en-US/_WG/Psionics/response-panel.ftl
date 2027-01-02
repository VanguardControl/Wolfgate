cmd-wg_esperpanel-desc = Open the Esper panel, announcements and settings.
cmd-wg_esperpanel-help = Usage: {$command}

wg-response-panel-title = Esper Panel
wg-response-panel-button = Esper Panel
wg-response-panel-tab-psions = Espers
wg-response-panel-tab-broadcasts = Broadcasts
wg-response-panel-tab-numbers = Settings

wg-response-panel-done = Done.
wg-response-panel-sent = Sent.
wg-response-panel-unknown = Unknown choice.
wg-response-panel-gone = They've gone.
wg-response-panel-not-psion = They aren't an Esper.
wg-response-panel-no-offer = Already an Esper, synthetic, or no player present.
wg-response-panel-synthetic = They're synthetic, so they can't be an Esper. Their character has to be Organic.

# The list and the selected player
wg-response-panel-psions-only = Espers Only
wg-response-panel-row-psion = { $name } · level { $rank } · { $holds }/{ $capacity } · attention { $attention }
wg-response-panel-row-plain = { $name } · company { $company }
wg-response-panel-nobody = [color=#8fa3b8]Pick someone from the list.[/color]
wg-response-panel-none = None
wg-response-panel-yes = yes
wg-response-panel-no = no
wg-response-panel-detail-title = [bold]{ $name }[/bold] [color=#8fa3b8]({ $player })[/color]
wg-response-panel-detail = Level { $rank } · { $primary } / { $secondary }
    Focus [bold]{ $holds }[/bold]/{ $capacity } · Debt { $debt } · Field { $field } · { $quiet } · Interference { $interference }/100
    Attention [bold]{ $attention }[/bold] · Stage { $rung }/6 · Recently borrowed { $blood } · Stilled { $stilled } s
    XP { $experience }/{ $needed } · Trial ready { $trial } · Company { $company }
    Dormant augments { $chrome } · Keystones { $keystones }
wg-response-panel-detail-plain = No abilities · Company { $company } · Augments { $chrome } · Eligible for offer { $fits }
wg-response-panel-quiet-silent = silent
wg-response-panel-quiet-quiet = quiet
wg-response-panel-quiet-murmur = a murmur
wg-response-panel-quiet-loud = loud
wg-response-panel-quiet-dampened = dampened

wg-response-panel-heading-psion = Character
wg-response-panel-rank = Level
wg-response-panel-rank-0 = 0 · Latent
wg-response-panel-rank-1 = 1 · Primary 1
wg-response-panel-rank-2 = 2 · Primary 2
wg-response-panel-rank-3 = 3 · Secondary 1
wg-response-panel-rank-4 = 4 · Primary 3
wg-response-panel-rank-5 = 5 · Secondary 2
wg-response-panel-rank-6 = 6 · Primary 4
wg-response-panel-set = Set
wg-response-panel-give = Give
wg-response-panel-grant = Grant
wg-response-panel-revoke = Revoke
wg-response-panel-remove = Unmake
wg-response-panel-remove-warning = Everything they have grown into is deleted for good.
wg-response-panel-offer = Offer Latency
wg-response-panel-offer-tooltip = Invite them to become a latent Esper. They can decline.
wg-response-panel-primary = Primary
wg-response-panel-secondary = Secondary
wg-response-panel-holds = Focus
wg-response-panel-attention = Attention
wg-response-panel-experience = Experience
wg-response-panel-keystone = Keystone
wg-response-panel-astral = Astral
wg-response-panel-astral-tooltip = Appoints them Astral. They see it on their HUD. It gives no power.
wg-response-panel-bar = No Undercurrent
wg-response-panel-bar-tooltip = Hides this Esper's Undercurrent page.

wg-response-panel-heading-answers = Field Responses
wg-response-panel-words-placeholder = Leave blank for a random whisper or a wordless vision.
wg-response-panel-headache = Headache
wg-response-panel-nosebleed = Nosebleed
wg-response-panel-whisper = Whisper
wg-response-panel-eyes = Vision
wg-response-panel-silence = Be Silent
wg-response-panel-minutes = Minutes
wg-response-panel-still = The Stilling
wg-response-panel-release = End Stilling
wg-response-panel-boost = Grant Field Boost
wg-response-panel-boost-tooltip = Full Focus and black eyes for one minute, then twice the usual Stilling.

# Broadcasts
wg-response-panel-heading-announce = Announcement
wg-response-panel-mode = Written
wg-response-panel-mode-words = In Words
wg-response-panel-mode-code = Silence Code
wg-response-panel-mode-sealed = Sealed
wg-response-panel-mode-words-hint = Everyone reads it.
wg-response-panel-mode-code-hint =
    Everyone sees the shapes. Espers also see the words.
    The shapes are consistent. A patient reader might learn them.
wg-response-panel-mode-sealed-hint =
    Everyone sees shapes only.
    Letters are shuffled. The final shapes will differ from this preview.
wg-response-panel-sender = From
wg-response-panel-title-placeholder = Optional title
wg-response-panel-body-placeholder = Message
wg-response-panel-preview = Esper Preview
wg-response-panel-chip = Show a Banner Too
wg-response-panel-announce = Send
wg-response-panel-heading-presence = Atmosphere
wg-response-panel-presence-hint = Briefly mute the sound and cool the screen edges for everyone.
wg-response-panel-presence-doubt = A Doubt
wg-response-panel-presence-hush = A Hush
wg-response-panel-presence-weight = A Weight
wg-response-panel-presence-placeholder = Optional line for everyone
wg-response-panel-presence-send = Send to Everyone
wg-response-panel-heading-floor = Sensor Floor
wg-response-panel-floor-hint = The nearest sensor floor within 14 tiles. The words appear in Silence code.
wg-response-panel-floor-still = STILL
wg-response-panel-floor-listen = LISTEN
wg-response-panel-floor-enough = ENOUGH
wg-response-panel-floor-visit = Stray Light

wg-response-panel-heading-anomaly = Field Anomaly
wg-response-panel-anomaly-hint =
    Only Espers see the anomaly. The field is stronger near it.
    It keeps clear of fights unless held in place. Controls affect this map.
wg-response-panel-anomaly-nowhere = You're off the map.
wg-response-panel-anomaly-none = No anomaly on this map.
wg-response-panel-anomaly-at = { $x }, { $y } · { $distance } tiles away · { $held ->
        [true] holding position
       *[false] wandering
    }.
wg-response-panel-anomaly-no-shrine = No shrine on this map.
wg-response-panel-anomaly-summon = Bring It Here
wg-response-panel-anomaly-under = Under a Shrine
wg-response-panel-anomaly-under-tooltip = It passes beneath the shrine nearest you, then wanders. Takes about half a minute.
wg-response-panel-anomaly-release = Let It Wander
wg-response-panel-anomaly-dismiss = Send It Away

# Switches, Keystones and numbers
wg-response-panel-heading-switches = Switches
wg-response-panel-switch-enabled = Enable Psionics
wg-response-panel-switch-enabled-tooltip = Off stops all drawing and casting.
wg-response-panel-switch-autonomy = Automatic Responses (Opt In)
wg-response-panel-switch-autonomy-tooltip = Apply effects automatically as attention builds. Turn off for manual control.
wg-response-panel-switch-shipscale = Ship-Scale Powers
wg-response-panel-switch-shipscale-tooltip = Turn off to replace Dead Ship and Gate with Dead Calm and Recall.
wg-response-panel-switch-undercurrent = The Undercurrent
wg-response-panel-switch-undercurrent-tooltip = Turn off to hide the roleplay page for everyone.
wg-response-panel-switch-progression = Earn Experience
wg-response-panel-switch-progression-tooltip = Stillness, careful use and company earn XP. Turn off for manual grants only.
wg-response-panel-switch-offers = Automatic Offers (Opt In)
wg-response-panel-switch-offers-tooltip = Requires automatic responses. Offers can be declined.
wg-response-panel-heading-keystones = Keystones
wg-response-panel-keystones-hint = Turn a Keystone off to block its use without revoking it.
wg-response-panel-keystone-allowed = Allow { $keystone }
wg-response-panel-heading-numbers = Tuning
wg-response-panel-standard = default { $value }

wg-response-var-wg-psionics-draw-seconds = Seconds per Focus in Quiet
wg-response-var-wg-psionics-draw-ceiling = Noise Level That Stops Drawing
wg-response-var-wg-psionics-draw-sunk = Draw Multiplier in Stillwater or While Sunk
wg-response-var-wg-psionics-slip-seconds = Seconds per Focus Lost at Peak Noise
wg-response-var-wg-psionics-slip-floor = Noise Level That Starts Draining Focus
wg-response-var-wg-psionics-slip-dampened = Seconds per Focus Lost to Dampening
wg-response-var-wg-psionics-overdraw-max = Maximum Focus Borrowed
wg-response-var-wg-psionics-overdraw-blackout = Blackout Duration at the Borrowing Limit (s)
wg-response-var-wg-psionics-overdraw-brain-chance = Brain Injury Chance at Full Strain (0–1)
wg-response-var-wg-psionics-overdraw-brain = Brain Damage per Borrowed Focus on Injury
wg-response-var-wg-psionics-overdraw-stamina = Stamina Lost per Borrowed Focus
wg-response-var-wg-psionics-field-band-falloff = Field Loss per Band from Central
wg-response-var-wg-psionics-field-anchor-floor = Field Fraction with All Anchors Down
wg-response-var-wg-psionics-field-floor = Minimum Field Strength
wg-response-var-wg-psionics-field-anomaly-bonus = Field Bonus Beside the Anomaly
wg-response-var-wg-psionics-field-anomaly-range = Anomaly Influence Range on the Sector Map
wg-response-var-wg-psionics-defcon-noise = Added Noise per DEFCON Step Below 5
wg-response-var-wg-psionics-chrome-factor = Hostile Effect Duration Multiplier with Working Augments
wg-response-var-wg-psionics-response-attention-decay = Attention Lost per Quiet Minute
wg-response-var-wg-psionics-response-attention-hold = Attention per Focus Spent
wg-response-var-wg-psionics-response-attention-debt = Attention per Focus Borrowed
wg-response-var-wg-psionics-response-stilling-minutes = Stilling Duration (min)
wg-response-var-wg-psionics-response-silence-seconds = Forced Silence Duration (s)
wg-response-var-wg-psionics-response-boost-seconds = Field Boost Duration (s)
wg-response-var-wg-psionics-response-offer-company = Company Required for an Offer
wg-response-var-wg-psionics-response-offer-chance = Offer Chance per Eligible Player per Minute
wg-response-var-wg-psionics-response-offer-limit = Automatic Offers (Opt In) per Round
wg-response-var-wg-psionics-rank-experience = Level 1 XP and Increase per Level
wg-response-var-wg-psionics-experience-stillness-cap = Stillness XP Cap per Round
wg-response-var-wg-psionics-experience-use-cap = Careful Use XP Cap per Round
wg-response-var-wg-psionics-experience-company-cap = Company XP Cap per Round
wg-response-var-wg-psionics-experience-affinity-bonus = Extra XP on the Path They Lean Towards (don't tell them)
wg-response-var-wg-psionics-practice-uses = Uses Before a New Power Stops Burning (0 = never burns)
wg-response-var-wg-psionics-practice-rest-seconds = Wait Before the Same New Power Teaches Again (s)
wg-response-var-wg-psionics-practice-burn = Highest Strain a New Power Can Cause (0–2)
wg-response-var-wg-psionics-scan-rest-seconds = Wait Between an Esper's Own Scans (s)
wg-response-var-wg-psionics-scan-handler-seconds = Wait Before a Handler Can Start Another (s)
wg-response-var-wg-psionics-tremor-seconds = Shaking Hands After a Power in Noise (s, twice that where it's loud)
wg-response-var-wg-psionics-tremor-slip-chance = Chance Something Slips from Shaking Hands (0–1)
wg-response-var-wg-psionics-ringing-seconds = Ringing Ears After a Capstone (s)
wg-response-var-wg-psionics-last-chance = Chance of One More Rescue in a Burnout (0–1)
wg-response-var-wg-psionics-trade-level = Power Level Needed to Give a Life for a Life
wg-response-var-wg-psionics-coherency-care = Coherency from Finished Care
wg-response-var-wg-psionics-coherency-work = Coherency from Shared Work
wg-response-var-wg-psionics-coherency-cap = Coherency Cap per Pair per Round
wg-response-var-wg-psionics-coherency-rest-seconds = Wait Before the Same Pair Can Gain Again (s)
wg-response-var-wg-psionics-coherency-bonus = Bonus at Full Coherency (0–1)
wg-response-var-wg-psionics-coherency-range = How Near a Partner Helps Recovery (tiles)
wg-response-var-wg-psionics-shrine-anomaly-chance = Chance the Anomaly Passes Under a Shrine, Each Visit (0–1)

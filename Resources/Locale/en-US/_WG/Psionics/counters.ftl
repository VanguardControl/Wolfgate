# The ESP disruptor grenade (Kiki, 2026-12-24)
ent-WGPsionicNoiseGrenade = ESP disruptor grenade
    .desc = Twenty seconds of screaming. Harmless. Mostly just very, very loud.

# Damping restraints
ent-WGPsionicDampingCuffs = damping cuffs
    .desc = A low hum. More than enough to keep an Esper from drawing or casting.
wg-psionics-refuse-restrained = You can feel the hum in your teeth. No drawing or casting.

# The white-noise generator
ent-WGPsionicWhiteNoiseGenerator = white-noise generator
    .desc = A faint hiss across the entire hull. Stops Espers drawing, and keeps interference at 60 or more. Rather hungry for power.

# Forced out of the Undertow
wg-psionics-forced-up = The scream drags you back up.

# The dulling drug
wg-reagent-name-hebetine = hebetine
wg-reagent-desc-hebetine = A grey sedative. Stops an Esper drawing fresh Focus.
wg-psionics-dulled = Your thoughts go fuzzy. You can't draw.
wg-psionics-dulled-end = Your head clears. You can draw again.
wg-reagent-effect-guidebook-psionic-dull =
    { $chance ->
        [1] Stops
        *[other] stop
    } an Esper from drawing Focus for { NATURALFIXED($time, 0) } seconds

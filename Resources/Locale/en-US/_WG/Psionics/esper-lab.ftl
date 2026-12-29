# The Esper lab: furniture, instruments, room kit and their messages.

ent-WGEsperThermalBench = reservoir bench
    .desc = An insulated drum with a temperature gauge. Plenty of heat to spare.

ent-WGEsperHeatSink = heat cell
    .desc = An insulated flask with a temperature strip. Mind how hot it gets.

ent-WGEsperRelayPad = relay pad
    .desc = Pair two, then use one in hand to send a pulse. Watch which way the other one spins.

ent-WGFieldCalibrationCoil = calibration coil
    .desc = A brass coil. Gives off a steady magnetic field while powered.

ent-WGEsperSuperpositionCradle = superposition cradle
    .desc = Two glass bells. Put something in one and keep the room quiet. No peeking~

ent-WGEsperLabTerminal = trace terminal
    .desc = Plots what the instruments pick up. And occasionally what you didn't.

ent-WGEsperCalibrationPuck = calibration puck
    .desc = A weighted disc for practising Grip.

ent-WGEsperLabStrip = strip light
    .desc = A soft strip of light along the foot of the wall.

ent-WGMeditationChamber = isolation chamber
    .desc = A bed for one, with straps and a canopy. Shuts out the pull of the field. Give it power and it'll shut out the noise too.

ent-WGEsperMindScanner = neural scanning chair
    .desc = A rather well worn chair. Sit still a minute and let it listen.

ent-WGEsperScanRecord = neural baseline record
    .desc = A sealed scan from the chair. Feed it to a research server.

ent-WGEsperKineticBalance = kinetic balance
    .desc = Go on then, give the gyroscope a spin. No hands~

ent-WGEsperSurveyFork = noise survey fork
    .desc = Strike it to check the room for noise and interference.

ent-WGEsperMantle = handler mantle
    .desc = A split coat with a splash of colour at the clasp. Your choice.

ent-WGEsperTempleBand = temple band
    .desc = Ceramic contacts at each temple. Take your pick of colours.

wg-esper-fork-reading = A clear note. The room reads { $band }.
wg-esper-fork-reading-interference = The note falls flat. Interference · { $level }. Room noise · { $band }.
wg-esper-fork-last = Last reading · { $band }.
wg-esper-fork-last-interference = Interference · { $level }. Last noise reading · { $band }.
wg-esper-fork-unstruck = Strike it in hand to check the room.
wg-esper-fork-silent = silent
wg-esper-fork-quiet = quiet
wg-esper-fork-murmur = murmuring
wg-esper-fork-loud = loud

wg-esper-chamber-refuse = The lining swallows it.
wg-esper-chamber-powered = Dock light on. The canopy shuts out the noise and the pull.
wg-esper-chamber-unpowered = Dock light off. The canopy shuts out the pull. You'll still hear the room.
wg-esper-chamber-open-empty = The canopy's up and the straps are loose.
wg-esper-chamber-open-held = The canopy's up. { $name } is strapped in.
wg-esper-chamber-closed-empty = The canopy's down. Nobody's in there.
wg-esper-chamber-closed-held = The canopy's down over { $name }. It lifts by hand from either side.
wg-esper-chamber-cracked = The shell's cracked. It isn't keeping anything out.
wg-esper-chamber-verb-open = Lift the Canopy
wg-esper-chamber-verb-close = Close the Canopy
wg-esper-chamber-shut = The canopy's down. Lift it first.
wg-esper-chamber-lifts = The canopy lifts. The straps are still done up.
wg-esper-chamber-hands = Somebody's still working on them.

wg-esper-scanner-ready = The halo's warm. Sit still for about a minute.
wg-esper-scanner-unpowered = The halo's dark.
wg-esper-scanner-seated = The halo settles over your head. Hold still a moment..
wg-esper-scanner-interrupted = Lost you. Starting over.
wg-esper-scanner-recent = You've just had a scan. Try again in about { $minutes } { $minutes ->
        [one] minute
       *[other] minutes
    }.
wg-esper-scanner-done = A click. Out comes your scan.
wg-esper-scanner-rest = Leave { $minutes } { $minutes ->
        [one] minute
       *[other] minutes
    } between scans. A Handler can start another after { $seconds } seconds, but it burns them.
wg-esper-scanner-verb-again = Start Another Scan
wg-esper-scanner-verb-again-message = Sooner than they should. Each one adds a grade of resonance burn.
wg-esper-scanner-handler-only = Only a Handler can start one this soon.
wg-esper-scanner-warm = It's ready when they are. They only have to be Still.
wg-esper-scanner-cooling = Still cooling. About { $seconds } { $seconds ->
        [one] second
       *[other] seconds
    }.
wg-esper-scanner-enough = It won't start. They've burnt enough for now.
wg-esper-scanner-again = Another one, already? This will burn.
wg-esper-scanner-again-handler = The halo warms up again. Watch them.

wg-esper-cradle-unpaired = Anchor a second cradle nearby. They'll find each other.
wg-esper-cradle-paired = Paired with a cradle { $tiles } { $tiles ->
        [one] tile
       *[other] tiles
    } away.
wg-esper-cradle-superposed = The light under the glass can't quite make up its mind.
wg-esper-cradle-tally = Found here · { $here }    In its twin · { $there }
wg-esper-cradle-observed = Ah. Here it is.
wg-esper-cradle-decohered = The light under the glass goes out.

# What happens to the sensor floor
ent-WGEsperLabCellBurnt = burnt out sensor cell
    .desc = The glass has gone to mirror. Nothing answers here any more. A bar of gold would carry the charge again.
ent-WGEsperLabCellMended = mended sensor cell
    .desc = Somebody filled the breaks with gold. It's the brightest cell in the floor.

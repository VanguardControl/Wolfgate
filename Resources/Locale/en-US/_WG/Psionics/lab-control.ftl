# The lab control console and the machines it runs
ent-WGEsperLabControl = ASF lab control
    .desc = Anyone can read the console or run a trial. You'll need ASF access to fiddle with the room.
ent-WGEsperInterference = service panel
    .desc = Just a service panel. They all look like that.
ent-WGEsperTestPlate = detector plate
    .desc = Amber while it waits, cyan while it records. Red if something interrupted you.
ent-WGEsperLabBlastDoor = lab blast door
    .desc = Operated from Lab Control.
ent-WGEsperLabBlastDoorClosed = { ent-WGEsperLabBlastDoor }
    .desc = { ent-WGEsperLabBlastDoor.desc }
ent-WGEsperLabLamp = lab strip light
    .desc = Wired to Lab Control.

wg-esper-interference-off = The pressure behind your eyes eases.
wg-esper-interference-felt-dampen = A whine behind your eyes. Everything takes more out of you.
wg-esper-interference-felt-suppress = The pitch climbs. You can barely reach.
wg-esper-interference-felt-silence = The whine peaks. Then.. nothing.
wg-esper-interference-suppress = You can't reach that far through the noise.
wg-esper-interference-silence = Just that awful whine.

# The window
wg-esper-control-title = ASF / LAB CONTROL
wg-esper-plan-heading = 01 / ROOM PLAN
wg-esper-control-heading = 02 / ENVIRONMENT
wg-esper-plan-hint = Hover for details.
wg-esper-plan-key-console = Lab Control
wg-esper-plan-key-plate = Detector plate ×{ $count }
wg-esper-plan-key-generator = Interference vent ×{ $count }
wg-esper-plan-key-door = Blast door ×{ $count }
wg-esper-plan-key-lamp = Strip light ×{ $count }
wg-esper-plan-key-coil = Calibration coil ×{ $count }
wg-esper-plan-key-subject = Selected subject
wg-esper-plan-name-console = Lab control
wg-esper-plan-name-plate = Detector plate { $number }
wg-esper-plan-name-generator = Interference vent
wg-esper-plan-name-door = Blast door
wg-esper-plan-name-lamp = Strip light
wg-esper-plan-name-coil = Calibration coil
wg-esper-plan-name-subject = Subject · { $name }
wg-esper-plan-plate-idle = Idle
wg-esper-plan-plate-armed = Waiting for someone
wg-esper-plan-plate-recording = Recording
wg-esper-plan-plate-interrupted = Interrupted
wg-esper-plan-generator-off = Off
wg-esper-plan-generator-dampen = Dampen
wg-esper-plan-generator-suppress = Suppress
wg-esper-plan-generator-silence = Silence
wg-esper-plan-door-shut = Shut
wg-esper-plan-door-open = Open
wg-esper-plan-lamp-normal = Normal
wg-esper-plan-lamp-low = Low
wg-esper-plan-lamp-emergency = Emergency
wg-esper-plan-lamp-off = Off
wg-esper-plan-coil-on = Running
wg-esper-plan-coil-off = No power
wg-esper-plan-use-console = You're here. Range 14 tiles.
wg-esper-plan-use-plate = Reads whoever's standing on it.
wg-esper-plan-use-generator = Affects Espers in sight of the vent.
wg-esper-plan-use-door = Operated from this console.
wg-esper-plan-use-lamp = Follows the room lights.
wg-esper-plan-use-coil = A steady signal. Try Magnetic.
wg-esper-plan-use-subject = Selected in Trials.
wg-esper-control-tab-room = Room
wg-esper-control-tab-trials = Trials
wg-esper-control-tab-subject = Subject
wg-esper-control-tab-log = Log
wg-esper-control-not-cleared = You'll need ASF access for that.
wg-esper-control-interference = Interference
wg-esper-control-interference-count = { $live } / { $all } powered
wg-esper-control-interference-none = No generators nearby
wg-esper-interference-name-off = Off
wg-esper-interference-name-dampen = Dampen
wg-esper-interference-name-suppress = Suppress
wg-esper-interference-name-silence = Silence
wg-esper-interference-off-tip = No interference.
wg-esper-interference-dampen-tip = Powers that cost Focus take one extra. Draw at half speed.
wg-esper-interference-suppress-tip = Depth 1 or less. No Keystones or Overdraw. Draw at half speed.
wg-esper-interference-silence-tip = No powers in sight of a generator.
wg-esper-control-lights = Lights
wg-esper-control-lights-normal = Normal
wg-esper-control-lights-low = Low
wg-esper-control-lights-emergency = Emergency
wg-esper-control-lights-off = Off
wg-esper-control-doors = Blast doors
wg-esper-control-doors-count = { $shut } of { $all } shut
wg-esper-control-doors-none = No doors nearby
wg-esper-control-doors-open = Open
wg-esper-control-doors-shut = Shut
wg-esper-control-coil = Coils
wg-esper-control-coil-none = No coils nearby
wg-esper-control-floor = Sensor floor
wg-esper-control-floor-none = No sensor floor nearby
wg-esper-control-floor-quiet = Nobody on it
wg-esper-control-floor-feels = { $count ->
        [one] Feels someone
       *[other] Feels { $count }
    }
wg-esper-control-floor-tip = The sensor floor lights under an Esper, in their own colour. It feels them from two tiles away and keeps count. It runs on them, so there's nothing to plug in.
wg-esper-control-on = On
wg-esper-control-off = Off
wg-esper-control-noise = Room Noise
wg-esper-control-band-0 = Silent
wg-esper-control-band-1 = Quiet
wg-esper-control-band-2 = Murmur
wg-esper-control-band-3 = Loud
wg-esper-control-contain = Containment
wg-esper-control-contain-sure = Confirm Containment
wg-esper-control-contain-lift = Lift containment
wg-esper-control-contain-tip = Shuts the doors, sets emergency lights and switches every generator to Silence. Lift to restore previous settings.
wg-esper-control-subject = Subject
wg-esper-control-subject-none = Select a subject
wg-esper-control-difficulty = Level
wg-esper-control-plates = { $count ->
        [0] No plate in reach
        [one] 1 plate in reach
       *[other] { $count } plates in reach
    }
wg-esper-control-start = Start
wg-esper-control-stop = Stop trial
wg-esper-control-no-trial = No active trial.
wg-esper-control-running = { $trial } · { $name }
wg-esper-control-round = Round { $round }/{ $rounds } · { $hits } correct
wg-esper-control-print = Print report
wg-esper-control-pick = Select a subject in Trials first.
wg-esper-control-log-empty = Nothing to report.

# Trials
wg-esper-trial-stillness = Stillness
wg-esper-trial-stillness-desc = Stay put on any plate for 20, 40 or 60 seconds.
wg-esper-trial-stillness-brief = Pick a plate and stay put.
wg-esper-trial-stillness-held = Held for { $goal } seconds.
wg-esper-trial-stillness-moved = Moved after { $seconds } s. Goal { $goal } s.
wg-esper-trial-blind = Blind plate
wg-esper-trial-blind-desc = Five rounds. Stand on the live plate for 1.5 seconds. At levels 2 and 3, Be Still to feel it. Or take a guess~
wg-esper-trial-blind-brief = One's live. Which one?
wg-esper-trial-blind-score = { $hits } of { $rounds } correct. { $odds ->
        [one] Even a guess would do.
       *[other] Chance of guessing this well is about 1 in { $odds }.
    }
wg-esper-trial-cast = Controlled cast
wg-esper-trial-cast-desc = Three rounds of 40, 25 or 15 seconds. Spend your own Focus on or over the lit plate, or cast from it.
wg-esper-trial-cast-brief = Cast on or from the lit plate. No borrowing.
wg-esper-trial-score = { $hits } of { $rounds } correct.
wg-esper-trial-result = { $trial } · Level { $level } · { $result }
wg-esper-trial-no-subject = Select a subject first.
wg-esper-trial-no-plates = That needs { $count ->
        [one] a detector plate
       *[other] { $count } detector plates
    } in reach of the desk.
wg-esper-trial-contained = Lift containment first.
wg-esper-trial-stopped = Trial stopped.
wg-esper-trial-lost = Trial ended. Check the subject, plates and power.

wg-esper-step-plate = Waiting for someone to step on a plate.
wg-esper-step-still = Recording. Hold still.
wg-esper-step-choose = Waiting for a choice.
wg-esper-step-off = Waiting for the plates to clear.
wg-esper-step-ready = Next plate in a moment..
wg-esper-step-cast = Waiting for a cast on plate { $plate }.

# Log
wg-esper-log-line = { $time }  { $text }
wg-esper-log-interference = Interference · { $level }
wg-esper-log-doors-shut = Lab doors shut.
wg-esper-log-doors-open = Lab doors opened.
wg-esper-log-coil-on = Calibration coil on.
wg-esper-log-coil-off = Calibration coil off.
wg-esper-log-floor-on = Sensor floor on.
wg-esper-log-floor-off = Sensor floor off.
wg-esper-log-contained = CONTAINMENT ACTIVE
wg-esper-log-lifted = Containment lifted.
wg-esper-log-power = Plate { $plate } · { $name } · { $power } · { $cost } Focus
wg-esper-log-power-borrowed = Plate { $plate } · { $name } · { $power } · { $cost } Focus (Overdraw)
wg-esper-log-trial = { $name } · { $trial } started · Level { $level }
wg-esper-log-hit = Round { $round }/{ $rounds } · Correct
wg-esper-log-miss = Round { $round }/{ $rounds } · Missed
wg-esper-log-result = { $name } · { $result }
wg-esper-contained-popup = The lab seals shut!

# Report
wg-esper-report-title = Lab report · { $name }
wg-esper-report-no-reading = No reading. Have them stand on a plate.
wg-esper-report-ordinary = Plate { $plate } · No response to the field.
wg-esper-report-esper = Plate { $plate } · Field response · Power level { $rank }
wg-esper-report-interference = Interference · { $level }
wg-esper-report-chrome = Powered implants detected. Unable to draw.
wg-esper-report-strain = Resonance burn · grade { $grade }/3
wg-esper-report-burnout = Burnout · { $seconds }s of rest left
wg-esper-report-holds = Focus { $holds }/{ $capacity }{ $debt ->
        [0] {""}
       *[other] {" · "}{ $debt } owed
    }
wg-esper-report-drawing = Drawing roughly one Focus every { $seconds } s.
wg-esper-report-still = Be Still active. No Focus gained.
wg-esper-report-moving = Not drawing.
wg-esper-report-growth = Towards level { $rank } · { $percent }%
wg-esper-report-pace = At this rate, allow { $rounds ->
        [one] another shift
       *[other] { $rounds } more shifts
    }.
wg-esper-report-ready = Ready for the level { $rank } shrine trial.
wg-esper-report-last-rank = At the highest level.
wg-esper-report-trial = { $result }
wg-esper-report-cat = Subject declined to comment. Subject is a cat.
wg-esper-report-cat-both = Two readings. One cat. We've counted twice.

# Perhaps
ent-WGEsperLabCat = Perhaps
    .desc = Black on one side, white on the other. Very fond of a quiet lab and, apparently, both ends of it.
ent-WGEsperLabCatEcho = { ent-WGEsperLabCat }
    .desc = { ent-WGEsperLabCat.desc }
wg-esper-cat-here = She was here all along. Obviously.
wg-esper-cat-elsewhere = You pet a perfectly good patch of air. She's over there.
wg-esper-cat-observed = A little tug.. there she is~
wg-esper-log-hunt-started = Echo Hunt started.
wg-esper-log-hunt-ended = Echo Hunt ended.

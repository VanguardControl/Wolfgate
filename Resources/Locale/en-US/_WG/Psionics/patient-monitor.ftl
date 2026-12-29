# The patient monitor beside an isolation chamber.
ent-WGEsperPatientMonitor = patient monitor
    .desc = Watches one isolation chamber. The green line's a heartbeat. The seven-sided bit is a guess.

wg-patient-title = Patient Monitor
wg-patient-mind = Which Way They Lean
wg-patient-body = Vital Signs
wg-patient-bed = Bed

wg-patient-unlinked = No bed linked.
wg-patient-linked = Watching the chamber { $steps } { $steps ->
    [one] tile
   *[other] tiles
} { $way }.
wg-patient-bed-at = Chamber { $steps } { $steps ->
    [one] tile
   *[other] tiles
} { $way }
wg-patient-way-north = north
wg-patient-way-northeast = northeast
wg-patient-way-east = east
wg-patient-way-southeast = southeast
wg-patient-way-south = south
wg-patient-way-southwest = southwest
wg-patient-way-west = west
wg-patient-way-northwest = northwest
wg-patient-way-invalid = away
wg-patient-link = Next Bed
wg-patient-no-bed = No free chamber close enough.
wg-patient-same-bed = That's the only one in reach.

wg-patient-empty = Nobody's in the bed.
wg-patient-no-signs = No vital signs it can read.
wg-patient-missing = no reading
wg-patient-blood = Blood: { $value }
wg-patient-fluid = Fluid: { $value }
wg-patient-warmth = Temperature: { $value }
wg-patient-percent = { $n }%
wg-patient-degrees = { $n } °C

wg-patient-shell-sealed = Canopy down, shell humming.
wg-patient-shell-dark = Canopy down, shell dark.
wg-patient-shell-open = Canopy up.
wg-patient-canopy-open = Lift Canopy
wg-patient-canopy-close = Close Canopy

wg-patient-scan-empty = Waiting for somebody.
wg-patient-scan-none = Needs them sealed in a powered bed.
wg-patient-scan-settling = Listening...
wg-patient-scan-flat = Nothing stands out. Could be anyone.
wg-patient-scan-read = Roughly this. Clearer when Still.

wg-patient-guide = Talk Them Through It
wg-patient-guide-hint = For somebody who carries a path, to choose one or let one go. With you there they keep their level. You'll need ASF access.
wg-patient-guided = You talk. The rest is up to them.

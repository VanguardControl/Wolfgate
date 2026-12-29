# AiStations

An AI can't work anything on another side's station. It still sees, speaks, moves its eye, calls over holopads and
leaves its core there; windows, verbs, clicks, the door menu, helms and announcements are refused, for the AI in its
core and for one out in a cyborg. A station is every point of interest and the main station, never a player's ship.

It answers to an AI whose company is of its faction, taken from the company on its grid and the jobs it offers, to one
that was mapped there, to one whose player holds one of those jobs that has a faction (or the Station AI job), and to
admins. A station with no faction answers only to the last three.

`WGAiStationSystem` marks the grids once a second with a networked `WGAiStationLockComponent`, and
`SharedStationAiSystem.WGStationRefuses` is the check.

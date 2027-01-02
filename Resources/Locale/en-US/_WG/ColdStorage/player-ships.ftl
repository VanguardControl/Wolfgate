wg-player-ship-asleep = { $ship } has gone to sleep, as nobody has been near it for { $minutes ->
        [one] { $minutes } minute
       *[other] { $minutes } minutes
    }. Its machines and lathe queues wait until someone comes near.

wg-dial-group-player-ships = Empty Player Ships

wg-dial-wg-stasis-player-ships = Empty Player Ships Sleep
wg-dial-wg-stasis-player-ships-help = Whether a player's ship goes to sleep once nobody has been aboard or near it for a while, with its power on or off. Nothing on it is lost. Machines, lathe queues and generators wait. Plants and rot catch up when someone comes, unless wg.stasis.catch_up is off. A ship with an NPC crew stays awake, and so does one with research, a crypto farm or a disk printer running.
wg-dial-wg-stasis-player-range = Player Ships Stay Awake Within
wg-dial-wg-stasis-player-range-help = Metres from a player's ship within which anyone keeps it awake, or wakes it.
wg-dial-wg-stasis-berthed-range = Player Ships at a Station Stay Awake Within
wg-dial-wg-stasis-berthed-range-help = The same for a ship docked at a station, where people walk past all the time. It never counts as more than "Player Ships Stay Awake Within".
wg-dial-wg-stasis-player-idle = Player Ships Sleep After
wg-dial-wg-stasis-player-idle-help = Seconds nobody must have been that near before a ship goes to sleep. Its owner is told in chat, at most once an hour for each ship.

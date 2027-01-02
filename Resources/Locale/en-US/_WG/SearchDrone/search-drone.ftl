ent-WGComputerSearchDrone = search drone console
    .desc = Sells search drones to the Viper Group and keeps track of the ones in flight.
ent-WGSearchDroneComputerCircuitboard = search drone console board
    .desc = A computer printed circuit board for a search drone console.

ent-WGSearchDroneTier1 = Garter search drone
    .desc = A small solar drone that hunts for one ship or one person. Too big to carry. Drag it into open space and activate it to launch. It won't come back.
ent-WGSearchDroneTier2 = Krait search drone
    .desc = A solar drone that hunts for one ship or one person. Too big to carry. Drag it into open space and activate it to launch. It won't come back.
ent-WGSearchDroneTier3 = Taipan search drone
    .desc = A fast twin-engine solar drone that hunts for one ship or one person. Too big to carry. Drag it into open space and activate it to launch. It won't come back.

ent-WGSearchDroneTier1Flying = Garter search drone
    .desc = Its red lens is looking for somebody.
ent-WGSearchDroneTier2Flying = Krait search drone
    .desc = Its red lens is looking for somebody.
ent-WGSearchDroneTier3Flying = Taipan search drone
    .desc = Its red lens is looking for somebody.

wg-search-drone-tech = Viper Group Search Drones

# Refusals, shown as a popup to the one who pressed.
wg-search-drone-error-not-viper = Only a Viper can use this.
wg-search-drone-error-unavailable = That drone isn't for sale here.
wg-search-drone-error-full = The Group already has {$max} drones. Destroy one first.
wg-search-drone-error-no-target = That target is no longer on the list.
wg-search-drone-error-no-room = Clear a tile beside the console.
wg-search-drone-error-no-funds = You can't afford that drone.
wg-search-drone-error-not-set = This drone has no target. Buy one at a console.
wg-search-drone-error-not-space = Drag it into open space to launch it.
wg-search-drone-error-too-far = The drone won't fly this far out.

wg-search-drone-launched = The drone sets off after {$target}.

# What a drone says on the Viper channel when Radio Call is on. The coordinates are the radar's.
wg-search-drone-found-ship = Found {$target} at {$x}, {$y}.
wg-search-drone-found-person = Found {$target} aboard {$ship} at {$x}, {$y}.
wg-search-drone-lost = Lost contact with the {$drone} looking for {$target}.
wg-search-drone-lost-at = Lost contact with the {$drone} at {$x}, {$y}. It was looking for {$target}.

# The console's window.
wg-search-drone-places = Drones: {$count} of {$max}
wg-search-drone-balance = Balance: {$balance}
wg-search-drone-no-account = No bank account
wg-search-drone-buy-heading = Buy a Drone
wg-search-drone-kind-ship = Ship
wg-search-drone-kind-person = Person
wg-search-drone-pick = Pick a target
wg-search-drone-no-ships = No ships to look for.
wg-search-drone-no-people = Nobody to look for.
wg-search-drone-target-lit = Its IFF is on. The sector map shows it now.
wg-search-drone-offer = {$speed} m/s, sensors at {$sensors}%
wg-search-drone-offer-tooltip = At 100%, its sensors reach as far as a ship's own. It notices any ship within 1 km.
wg-search-drone-buy = Buy
wg-search-drone-owned-heading = The Group's Drones
wg-search-drone-none = No drones yet.
wg-search-drone-row = {$drone}: {$target}
wg-search-drone-renamed = {$old}, now {$new}
wg-search-drone-status-waiting = not launched
wg-search-drone-status-flying = searching
wg-search-drone-status-paused = paused
wg-search-drone-status-gone = target gone
wg-search-drone-camera = Camera
wg-search-drone-camera-tooltip = Shows what is around the drone and where it is, once it is launched. Scroll over the view to zoom.
wg-search-drone-camera-at = At {$x}, {$y}. Showing {$reach} m around it.
wg-search-drone-destroy = Destroy
wg-search-drone-destroy-warning = The drone is gone for good and nothing is refunded.
wg-search-drone-sightings-heading = Latest Sightings
wg-search-drone-no-sightings = Nothing found yet.
wg-search-drone-sighting-ship = {$target}
wg-search-drone-sighting-person = {$target}, aboard {$ship}
wg-search-drone-sighting-lost = Drone lost, looking for {$target}
wg-search-drone-sighting-where = {$time} at {$x}, {$y} by {$drone}

wg-search-drone-group-search = Search
wg-search-drone-group-find = After a Find
wg-search-drone-option-pause = Pause
wg-search-drone-option-pause-tooltip = Stops the drone where it is. It keeps its place.
wg-search-drone-option-staycentral = Stay Central
wg-search-drone-option-staycentral-tooltip = Searches only within 25 km of the sector's centre.
wg-search-drone-option-quietflight = Quiet Flight
wg-search-drone-option-quietflight-tooltip = Flies at half speed and shows on radar from 500 m instead of 1 km.
wg-search-drone-option-shadow = Shadow
wg-search-drone-option-shadow-tooltip = Stays with the target for 5 minutes and reports every minute.
wg-search-drone-option-retireonfind = Retire on Find
wg-search-drone-option-retireonfind-tooltip = Destroys itself after the first find and frees its place.
wg-search-drone-option-radiocall = Radio Call
wg-search-drone-option-radiocall-tooltip = Calls each sighting on the Viper channel, and when it is lost.

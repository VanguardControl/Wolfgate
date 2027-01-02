## The R&D console's window

wg-blueprint-tier = { $tier ->
    [0] Known to All
    [1] Recovered
    [2] Lost
   *[other] Forgotten
}
wg-codex-tab = Codex
wg-relics-tab = Relics
wg-codex-status = {$server}: {$status}
wg-blueprint-locator-status-unlinked = No research server linked. Pick one under Server List.
wg-blueprint-locator-status-ready = Ready to locate.
wg-blueprint-locator-status-hunting = Hunt in progress.
wg-blueprint-locator-status-cooldown = Recalibrating, ready in {$minutes} min.
wg-codex-points = Research points: [bold]{$points}[/bold]. { $usable ->
    [true] They buy technology, and pay for hunts before your bank does.
   *[false] You can't spend them here, so you can't buy anything and your bank pays for hunts.
}
wg-codex-arrays = { $arrays ->
    [0] No decoding array linked. Each one narrows the search and reads shards faster.
    [one] 1 decoding array: {$squares} of 16 squares ruled out, decoding takes {$percent}% as long.
   *[other] {$arrays} decoding arrays: {$squares} of 16 squares ruled out, decoding takes {$percent}% as long.
}
wg-codex-legend-known = Known
wg-codex-legend-for-sale = Can Be Bought
wg-codex-legend-huntable = Can Be Hunted
wg-codex-legend-hunting = Being Hunted
wg-codex-legend-locked = Needs Prerequisites
wg-codex-discipline = {$known}/{$total}
wg-codex-tier-line = {$discipline}, {$tier}
wg-codex-tier-for-sale = Bought With Points

wg-blueprint-locator-search = Search technologies and relics
wg-blueprint-locator-tier-all = All
wg-blueprint-locator-hide-known = Hide Known
wg-blueprint-locator-count = {$known}/{$total} known
wg-blueprint-locator-matches = { $count ->
    [0] No match in either tab
   *[other] {$codex} in the Codex, {$relics} in Relics
}
wg-blueprint-locator-none-shown = No relic matches. Clear the search or show all tiers.
wg-blueprint-locator-tree-empty = No research server is linked, so there is no technology to show.
    Pick one under Server List above.
wg-blueprint-locator-pick-one = Pick a technology or relic to see what it unlocks.
    Use a shard on this console to decode it, then its Construct to unlock it.
wg-blueprint-locator-prints = Prints
wg-blueprint-locator-add = Add to Request
wg-blueprint-locator-remove = Remove from Request
wg-blueprint-locator-request = Request
wg-blueprint-locator-where = Where:
wg-blueprint-locator-where-world = On a World
wg-blueprint-locator-where-space = In Space
wg-blueprint-locator-where-world-info = { $tier ->
    [1] Verda or Merak
    [2] Fervidus or Thrascias
   *[other] Aerumna or Carcinoma
}. Your ship has to land.
wg-blueprint-locator-where-space-info = A derelict { $tier ->
    [1] 10 to 28 km
    [2] 36 to 60 km
   *[other] 68 to 76 km
} from the middle of the sector.
wg-blueprint-locator-chip-tooltip = Remove {$name} from the request
wg-blueprint-locator-pick = Pick up to {$max} patterns of one kind. The fee is the same for one as for {$max}.
wg-blueprint-locator-locate = Locate ({$fee})
wg-blueprint-locator-locate-warning = The hunt costs {$fee}. The fee isn't paid back if you give up or run out of time.
wg-blueprint-locator-fee = { $points ->
    [0] {$bankText} from your bank
   *[other] { $bank ->
        [0] {$pointsText} research points
       *[other] {$pointsText} research points and {$bankText} from your bank
    }
}

wg-blueprint-locator-fee-full = (full fee {$fee})

wg-blueprint-locator-hunt-header = Active Hunt
wg-blueprint-locator-hunt = [bold]{$site}[/bold], {$world}, at X {$x}, Y {$y}. {$tier}, paid for by {$payer}.
wg-blueprint-locator-hunt-patterns = {$patterns}. Shards still out: {$remaining}.
wg-blueprint-locator-hunt-travel = Be there within {$minutes} min.
wg-blueprint-locator-hunt-search = {$minutes} min left to search.
wg-blueprint-locator-hunt-late = Time is up.
wg-blueprint-locator-hunt-found = Every shard has left the site. Decode them to finish the hunt, or it ends in {$minutes} min. The shards stay good.
wg-blueprint-locator-hunt-hidden = A [bold]{$tier}[/bold] hunt is running from this research server. Where it goes is only shown aboard the hunters' ship.
wg-blueprint-locator-hunt-hidden-patterns = It is after {$patterns}.
wg-blueprint-locator-hunt-hidden-time = It ends in {$minutes} min at the latest, or later once its crew has arrived.
wg-blueprint-locator-hunt-hidden-ends = It ends in {$minutes} min at the latest.
wg-blueprint-locator-hunt-signal = The whole sector is told where it is in {$minutes} min.
wg-blueprint-locator-hunt-signalled = The whole sector { $minutes ->
    [0] has just been told
   *[other] was told {$minutes} min ago
} where it is.
wg-blueprint-locator-hunt-map-tooltip = The site in 16 squares. Decoding arrays rule out the crossed ones: no shard was hidden there.
wg-blueprint-locator-hunt-map-range = X {$left} to {$right}, Y {$bottom} to {$top}
wg-blueprint-locator-hunt-map-hull = The hull, as its yard drew it
wg-blueprint-locator-hunt-map-unknown = The map shows once your ship is near the derelict.
wg-blueprint-locator-abandon = Abandon
wg-blueprint-locator-abandon-warning = Shards still at the site are gone, the fee isn't paid back and the locator has to recalibrate.

wg-codex-inherited-desc = Common knowledge every lathe in the sector still holds.
wg-blueprint-tech-desc = A piece of {$discipline} research. Its Construct unlocks the whole node.
wg-codex-state-known = This server knows it.
wg-codex-state-picked = In the request.
wg-codex-state-hunting = Its shards are out there now. Bring them home and decode them here.
wg-codex-state-locked = Get {$prerequisites} first, or use a Construct of this one from another crew.
wg-codex-state-for-sale = Your research points buy it now.
wg-codex-state-sale-locked = Get {$prerequisites} first. Then research points buy it.
wg-codex-state-too-dear = The server is {$missing} research points short.
wg-codex-state-together = Add it to a request and {$prerequisites} comes with it, as the server needs that too.
wg-codex-state-huntable = Add it to a request to locate its shards.
wg-codex-state-foreign = This server can't use it.
wg-codex-for-sale-desc = A piece of {$discipline} research that points buy. The whole node is unlocked at once.
wg-codex-price = Price: [bold]{$price}[/bold] research points{ $cut ->
    [true] , down from {$list}. Point here to see why.
   *[false] .
}
wg-codex-cut-round = It is late in the round, so technology is cheaper for everybody.
wg-codex-cut-buyers = { $count ->
    [one] 1 other ship or station has bought it.
   *[other] {$count} other ships or stations have bought it.
}
wg-codex-cut-crew = Your faction is short of hands: at most {$count} of its members were online lately.
wg-codex-buy = Buy ({$price} Points)
wg-codex-buy-warning = {$technology} costs the server {$price} research points. They don't come back.
wg-codex-generic-unlock = • {$text}

# Shown for a technology in guides, with its discipline.
wg-codex-recovered-by = [color={$color}]{$discipline}[/color]: { $tier ->
    [0] every research server knows it from the start.
    [1] a [color=#6fbf73]Recovered[/color] pattern hunt.
    [2] a [color=#e0b040]Lost[/color] pattern hunt.
   *[other] a [color=#d070ff]Forgotten[/color] pattern hunt.
}
wg-codex-bought-for = [color={$color}]{$discipline}[/color]: bought for {$amount} research points or fewer.
wg-codex-shelved = [color={$color}]{$discipline}[/color]: out of use while patterns are hunted, as a data farm you build earns nothing then.
lathe-category-wg-patterns = Relics

## What the console says

wg-blueprint-locator-off = Pattern hunts are switched off.
wg-blueprint-locator-busy = This server already has a hunt running. Finish or abandon it first.
wg-blueprint-locator-busy-aboard = Another research server here has a hunt running. Finish or abandon that one first.
wg-blueprint-locator-not-yours = Only whoever paid for this hunt, their ship's crew or someone with this console's access can abandon it.
wg-blueprint-locator-cooldown = The locator is still recalibrating. Try again in {$minutes} min.
wg-blueprint-locator-unlinked = No research server is linked. Pick one under Server List.
wg-blueprint-locator-unpowered = The console has no power to run the locator.
wg-blueprint-locator-invalid = Pick up to {$max} unknown patterns of one kind.
wg-blueprint-locator-prerequisites = The server needs the technology's prerequisites first. A request can hold one with them if all are of one kind.
wg-codex-bought = {$technology} unlocked. Print it at a linked lathe.
wg-codex-buy-prerequisites = The server needs the technology's prerequisites first.
wg-codex-buy-no-access = This console can't spend the server's points. It has to be aboard the server's own ship or have access set.
wg-codex-buy-no-faction = This research server belongs to a faction, and you don't have its access.
wg-codex-buy-no-points = The server doesn't have enough research points.
wg-codex-buy-invalid = Points can't buy that here.
wg-codex-buy-dearer = The price has gone up. Look at it again before you buy.
wg-blueprint-locator-no-funds = You can't cover the fee. Your bank account has to pay what research points don't.
wg-blueprint-locator-forming = The worlds are still forming, so there is nowhere to search yet. Try again in a few minutes.
wg-blueprint-locator-no-site = No free { $tier ->
    [1] Recovered
    [2] Lost
   *[other] Forgotten
} site on a world: other hunts, expeditions and contracts hold them, or they were searched in the last {$recovery} min. Nothing was paid. Try again in a few minutes, or choose space.
wg-blueprint-locator-no-clear-space = The locator found no clear space for a derelict that far out. Nothing was paid. Try again, or choose a world.
wg-blueprint-locator-no-space = No room for another derelict: at most {$sites} are out there for hunts at once. Nothing was paid. Try again in a few minutes, or choose a world.
wg-blueprint-locator-started = Shards located at {$site}, {$world}.
wg-blueprint-locator-abandoned = Hunt abandoned.
wg-blueprint-ledger-note = Pattern hunt

wg-blueprint-decode-unpowered = The console has no power.
wg-blueprint-decode-start = The console starts reading the shard.
wg-blueprint-decode-done = The {$pattern} pattern is sealed into a Construct.
wg-blueprint-construct-owned = This ship's server already knows that pattern.
wg-blueprint-construct-foreign = This server can't learn that technology. Try one of the faction it belongs to.
wg-blueprint-construct-unlocked = {$pattern} unlocked. Print it at a linked lathe.

## The hunt

wg-blueprint-hunt-space = open space
wg-blueprint-hunt-waypoint = Pattern Hunt
wg-blueprint-derelict-recovered = Derelict {$designation}
wg-blueprint-derelict-lost = Lost Hulk {$designation}
wg-blueprint-derelict-forgotten = Forgotten Hulk {$designation}
wg-blueprint-hunt-private = Your hunt goes to {$site}, {$world}, at X {$x}, Y {$y}. { $waypoint ->
    [true] It is marked on your ship's radar. Others at this console can't see where it goes.
   *[false] Note it down: this console doesn't show it, as others use it too.
}
wg-blueprint-hunt-arrived = You have reached {$site}. The locator can hold the trail for {$minutes} more minutes.
wg-blueprint-hunt-warn-arrive = {$minutes} minutes left to reach {$site} before the trail goes cold.
wg-blueprint-hunt-warn-end = {$minutes} minutes left to find the shards at {$site}.
wg-blueprint-hunt-ended = { $reason ->
    [Recovered] The last hunt is finished.
    [Abandoned] The last hunt was abandoned.
    [NeverArrived] Nobody reached {$site} in time, and the trail went cold.
    [OutOfTime] Time ran out at {$site}, and the trail went cold.
    [TimeUp] The last hunt is closed, and the server is free. Shards that are still out stay good.
    [SiteLost] {$site} is gone, with the shards that were still there. Any you carry stay good.
    [Destroyed] {$site} was destroyed with shards still aboard. Any you carry stay good.
    [ServerLost] The research server was taken apart.
   *[other] Pattern hunts were switched off.
}{ $refund ->
    [0] {""}
   *[other] {" "}The fee for the shards that went with it has been paid back.
}
wg-blueprint-hunt-ended-shared = The last hunt from this research server is over.
wg-blueprint-signal-sender = Long-Range Survey
wg-blueprint-signal-world = A crew has traced a Forgotten pattern to {$site} on {$world}. Its glyphs can be read across the sector now.
wg-blueprint-signal-space = A crew has traced a Forgotten pattern to a hulk in the Deep, near X {$x}, Y {$y}. Its glyphs can be read across the sector now.
wg-blueprint-anomaly-spent = This anomaly has taught all it can. It gives no more research points.
wg-blueprint-artifact-shard = The last lock gives way, and a sliver of glyph-etched crystal drops out!

## Items

wg-blueprint-shard-name = pattern shard ({$pattern})
wg-blueprint-shard-examine = It holds part of the [color=#d070ff]{$pattern}[/color] pattern, a { $tier ->
    [1] Recovered
    [2] Lost
   *[other] Forgotten
} design.
wg-blueprint-construct-name = blueprint construct ({$pattern})
wg-blueprint-construct-examine = It holds the [color=#d070ff]{$pattern}[/color] pattern.
wg-relic-print-examine = It was printed from a [color=#d070ff]relic pattern[/color] and won't last past this shift. No deposit box takes it.
wg-relic-print-no-deposit = The box won't take it. What a relic pattern prints doesn't last past this shift.

ent-WGBlueprintShard = pattern shard
    .desc = A sliver of glyph-etched crystal holding part of an old design. Any R&D console can decode it.
ent-WGBlueprintConstruct = blueprint construct
    .desc = A sealed pattern case. Use it on an R&D console to teach its research server the pattern, whatever that server knows already.
ent-WGDecodingArray = decoding array
    .desc = A rack of processors that reads pattern glyphs. Every powered one linked to a research server rules out part of the site its crew is searching, and decodes shards faster.
ent-WGDecodingArrayCircuitboard = decoding array circuitboard

## Research data farms (Mono prototypes). While hunts are on only a faction station's earns points, so the texts fit both.

ent-DataFarmResearchCircuitboard = research data farm circuitboard
ent-DatafarmResearch = research data farm
    .desc = A power-hungry rack of processors for a research server. It earns research points where research runs on them, and works as a decoding array where patterns are hunted.
ent-DatafarmResearchFaction = bolted research data farm
    .desc = A power-hungry rack of processors for a faction's research server. It earns 35 research points a second on the faction's station, and works as a decoding array where patterns are hunted. It's bolted to the floor.
    .suffix = Faction
ent-DatafarmResearchFaction200 = bolted research data farm
    .desc = A power-hungry rack of processors for a research server. It earns research points where research runs on them, and works as a decoding array where patterns are hunted. It's bolted to the floor.
    .suffix = Outpost

guide-entry-wg-pattern-hunting = Pattern Hunting

## Relics

wg-pattern-hand-teleporter = Hand Teleporter
wg-pattern-hand-teleporter-desc = Opens a linked pair of portals. Builder work, older than the anchors.
wg-pattern-admin-glasses = Administration Glasses
wg-pattern-admin-glasses-desc = Sunglasses with flash immunity that also show everyone's job icon.
wg-pattern-knockback-stick = Knockback Stick
wg-pattern-knockback-stick-desc = Barely hurts, but sends whoever you hit flying. Good for clearing a doorway.
wg-pattern-clockwork-shield = Clockwork Shield
wg-pattern-clockwork-shield-desc = A brass shield that blocks brute damage better than a riot shield, but burns easily.
wg-pattern-rad-barrier = Radiation Barrier Projector
wg-pattern-rad-barrier-desc = Projects holo barriers that block radiation. Buys time during a reactor meltdown.
wg-pattern-radio-mic = Radio Microphone
wg-pattern-radio-mic-desc = Talk into it and your voice goes out on the radio show channel to every radio tuned in.
wg-pattern-thungerst-goggles = Thungerst Goggles
wg-pattern-thungerst-goggles-desc = Shows how hungry and thirsty everyone around you is. A cook's best friend.
wg-pattern-multiversal-hud = Multiversal HUD
wg-pattern-multiversal-hud-desc = Security, medical and syndicate icons in one HUD, with health bars for organics and synths.
wg-pattern-ironclad = Ironclad II Armor
wg-pattern-ironclad-desc = Old pod wars plate and helmet. Halves most damage and stops you tripping mines.
wg-pattern-pirate-captain-hardsuit = Pirate Captain's Hardsuit
wg-pattern-pirate-captain-hardsuit-desc = A heavy armored hardsuit with strong heat and blast protection. Slow, but hard to kill.
wg-pattern-mirror-shield = Mirror Shield
wg-pattern-mirror-shield-desc = Reflects almost every laser shot back. Brittle against everything else.
wg-pattern-laser-lmg = EL-20 Laser LMG
wg-pattern-laser-lmg-desc = A full-auto laser machine gun fed from a backpack battery. Print spare batteries too.
wg-pattern-covert-armor = Covert Armor
wg-pattern-covert-armor-desc = Armor vest that is invisible when worn. Halves damage and soaks most of a blast.
wg-pattern-experimental-rcd = Experimental RCD
wg-pattern-experimental-rcd-desc = An RCD that makes its own compressed matter. Build and tear down without ever refilling.
wg-pattern-minigun = Minigun
wg-pattern-minigun-desc = A thousand rounds at fifteen shots a second. Nothing else in the sector puts out this much lead.
wg-pattern-healing-staff = Staff of Healing
wg-pattern-healing-staff-desc = Each bolt fully heals whoever it hits. Recharges on its own.
wg-pattern-burst-pistol = Galactica Burst Pistol
wg-pattern-burst-pistol-desc = A 9mm sidearm that fires two-round bursts and takes a grip and a barrel attachment.
wg-pattern-emp-ward = Advanced EMP Shield Module
wg-pattern-emp-ward-desc = A MODsuit module that shields the suit, your implants and the gear you wear from electromagnetic pulses.
wg-pattern-cell-revolver = Cell Laser Revolver
wg-pattern-cell-revolver-desc = A compact laser sidearm that runs on swappable power cells. Prints the gun and one cell.
wg-pattern-century-tacsuit = Century Tacsuit
wg-pattern-century-tacsuit-desc = Combat hardsuit with a spall liner that stops bullet fragments lodging in the wearer.
wg-pattern-cell-smg = Cell Laser SMG
wg-pattern-cell-smg-desc = A rapid-fire laser SMG that runs on swappable power cells. Prints the gun and one cell.
wg-pattern-cell-sniper = Cell Laser Sniper
wg-pattern-cell-sniper-desc = A burst-fire laser sniper rifle that runs on swappable power cells. Prints the gun and one cell.
wg-pattern-ashstorm-mg = Ashstorm Laser MG
wg-pattern-ashstorm-mg-desc = A wielded laser machine gun for sustained suppressive fire. Comes with its own cell.
wg-pattern-overcharged-cells = Overclocked Laser Cells
wg-pattern-overcharged-cells-desc = Cells that make the cell lasers hit harder and burn out faster. One each for revolver, SMG and sniper.
wg-pattern-centurion-tacsuit = Centurion Tacsuit
wg-pattern-centurion-tacsuit-desc = Commander's hardsuit with bone plating and a blast liner. Tougher than the Century.
wg-pattern-director-suit = Director Hardsuit
wg-pattern-director-suit-desc = Heavy hardsuit with ricochet plating. Light rounds glance off and radiation can't get in.
wg-pattern-elite-pirate-suit = Elite Pirate Hardsuit
wg-pattern-elite-pirate-suit-desc = Heavy pirate hardsuit with a limb lock that keeps its arms and legs working through wounds.
wg-pattern-emp-ammo = EMP Ammo Boxes
wg-pattern-emp-ammo-desc = Ammo that fires small EMP bursts. Good against synthetics and ship electronics. 4.6mm, .45 and 5.7mm boxes.
wg-pattern-rapid-hypo = Rapid Hypospray
wg-pattern-rapid-hypo-desc = A bluespace hypospray that injects almost instantly, so a medic can dose a patient mid-fight.
wg-pattern-xray-cells = X-ray Laser Cells
wg-pattern-xray-cells-desc = Cells that make the cell lasers fire x-rays. One each for revolver, SMG and sniper.
wg-pattern-pulse-cells = Pulse Laser Cells
wg-pattern-pulse-cells-desc = Cells that make the cell lasers fire pulse beams. One each for revolver, SMG and sniper.

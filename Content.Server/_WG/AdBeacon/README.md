# AdBeacon

The ad beacon, a cash-fed machine that plays an advert for a ship or a station's shop to helms and PDAs that come into
range.

`WGAdBeaconSystem` checks every 2 seconds. A recipient gets the advert once per visit, and coming back inside the
15-minute cooldown plays nothing. A beacon runs while it is switched on, anchored, powered, has text and stands on a
grid. Visits and cooldowns are kept by advertiser and recipient, followed even while the beacon is off, and dropped when
the advertiser is deleted or the round restarts. A beacon paused by grid stasis still runs, since its range is far
longer than the distance that keeps a grid awake.

On a ship the advertiser is the ship, and people aboard are skipped. One beacon can be anchored, and a loose one is always
off, so one can be on. On a station, as `WGPlayerShipSystem.IsStation` has it, each beacon is its own advertiser: any
number run, and they reach people on the station. Replacing a station's beacon starts its cooldowns again.

Players buy `WGAdBeaconFlatpack` from either flatpack vendor or the flatpack trader for 2,000 thalers, or print its board
at a circuit imprinter. The guidebook page is Ad Beacon, under Economy, and the machine's help icon opens it.

Nothing on it checks access: whoever reaches it can rewrite the advert, switch it, or take the cash, boarders included.
Each change of text is admin logged with its author. Selling the ship clears the advert and switches the beacon off
before the used lot copies the ship. The cash stays in the machine.

The shared `WGAdBeaconCashSystem` adds deposits together, up to `wg.ad_beacon.max_cash`. A beacon can't be switched on
empty. The price depends on how far away the recipient is, up to the price at the set range. A beacon with less cash than
that top price stays on and shows it is out of funds. It sends nothing until there is enough, then carries on by itself.

Ships can be reached from 500 to 3,000 m and people from 100 to 200 m. The least range is also the distance up to which
the price stays at its lowest. The window lets a lower number be typed, and the server raises it on saving.

The screen shows whether the beacon is off, on, out of funds or without power, and waves leave the aerial for about two
seconds after an advert goes out. `WGAdBeaconSystem.Visuals.cs` picks what it shows. The
sprite is by Mal (vinylspiders on GitHub), under CC-BY-SA-3.0.

`WGHelmBroadcastSystem` delivers to ships. Every powered helm being flown gets the advert in its
`WGHelmBroadcastsComponent`, for one charge, with a soft chime to those pilots. A helm on a ship with Block Ads on gets
nothing. The hail key, strip and window show the advert (see the Hailing README). The component goes to every client
near the console, so an advert that withholds its ship never puts the ship's entity, name or position in it.

`WGPdaAdvertSystem` delivers to people as a PDA notification. Dead players get none. The PDA has to be worn or held,
with its notifications on, or be a cyborg's own. One in a bag rings without showing any text, so it doesn't count.
Somebody carrying several PDAs gets one notification.

A broadcast also counts as received by every pilot it reached, so their PDA doesn't repeat it. A ship is skipped for free
while all its pilots have had this advertiser's advert within the cooldown, or anyone's within the last minute. The skip
isn't held against the ship, so a pilot who hasn't seen the advert can still get it.

Both head an advert with the ship's or station's name and a position, which on a station is the beacon's own. When the
ship is withheld they give neither, and head it "Ad".

There are two Block Ads switches, and each turns itself off after two hours. The one in the hail window belongs to the
ship the console stands on: `WGShipBlockAdsComponent` on its grid, lost when the ship is stored. The one in the PDA's
settings belongs to the player: a client setting covering every PDA they carry, which the client `WGBlockAdsSystem`
ends by the real clock, offline time included.

Entry points:

- `WGAdBeaconSystem.ShipChannel` and `PeopleChannel` take an `IWGAdChannel`, which says which players would see
  the advert and shows it once it is paid for. The system has already left out ships and players with Block Ads on,
  cloaked ships and anyone aboard them, and anyone aboard the advertising ship. An audience without a channel is never
  charged.
- `WGAdBeaconSystem.GetAdvertiser` gives the ship or station beacon an advert comes from.
- `WGAdBeaconSystem.TrySetEnabled` switches a beacon, and refuses to switch on an empty or loose one.
- `WGAdBeaconSystem.NamesShip` says whether an advert may carry its ship's name. A ship hiding its label never does,
  whatever the box says.
- `WGAdBeaconSystem.GetAdPilots` lists the players flying ships from helms without Block Ads on.
- The client `WGHelmBroadcastSystem` gives the broadcasts this player may see, and the one to show on the key and strip.
- `WGAdBeaconSystem.BlocksAds` reads a player's Block Ads setting for their PDA.
- `WGAdPricing.Price` with `WGAdRates.ForShips` or `ForPeople` gives the price at a distance, on the server
  and the client.

Tuning is in `WGAdBeaconCVars` (`wg.ad_beacon.*`).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/AdBeacon/IWGAdChannel.cs`](IWGAdChannel.cs)
- [`Content.Server/_WG/AdBeacon/WGAdBeaconSystem.cs`](WGAdBeaconSystem.cs)
- [`Content.Server/_WG/AdBeacon/WGAdBeaconSystem.Limit.cs`](WGAdBeaconSystem.Limit.cs)
- [`Content.Server/_WG/AdBeacon/WGAdBeaconSystem.Machine.cs`](WGAdBeaconSystem.Machine.cs)
- [`Content.Server/_WG/AdBeacon/WGAdBeaconSystem.Visuals.cs`](WGAdBeaconSystem.Visuals.cs)
- [`Content.Server/_WG/AdBeacon/WGAdVisits.cs`](WGAdVisits.cs)
- [`Content.Server/_WG/AdBeacon/WGHelmBroadcastSystem.cs`](WGHelmBroadcastSystem.cs)
- [`Content.Server/_WG/AdBeacon/WGPdaAdvertSystem.cs`](WGPdaAdvertSystem.cs)

### Shared

- [`Content.Shared/_WG/AdBeacon/WGAdBeaconCashSystem.cs`](../../../Content.Shared/_WG/AdBeacon/WGAdBeaconCashSystem.cs)
- [`Content.Shared/_WG/AdBeacon/WGAdBeaconComponent.cs`](../../../Content.Shared/_WG/AdBeacon/WGAdBeaconComponent.cs)
- [`Content.Shared/_WG/AdBeacon/WGAdBeaconCVars.cs`](../../../Content.Shared/_WG/AdBeacon/WGAdBeaconCVars.cs)
- [`Content.Shared/_WG/AdBeacon/WGAdBeaconUi.cs`](../../../Content.Shared/_WG/AdBeacon/WGAdBeaconUi.cs)
- [`Content.Shared/_WG/AdBeacon/WGAdBeaconVisuals.cs`](../../../Content.Shared/_WG/AdBeacon/WGAdBeaconVisuals.cs)
- [`Content.Shared/_WG/AdBeacon/WGAdPricing.cs`](../../../Content.Shared/_WG/AdBeacon/WGAdPricing.cs)
- [`Content.Shared/_WG/AdBeacon/WGHelmBroadcastsComponent.cs`](../../../Content.Shared/_WG/AdBeacon/WGHelmBroadcastsComponent.cs)
- [`Content.Shared/_WG/AdBeacon/WGShipBlockAdsComponent.cs`](../../../Content.Shared/_WG/AdBeacon/WGShipBlockAdsComponent.cs)

### Client

- [`Content.Client/_WG/AdBeacon/WGAdBeaconBoundUserInterface.cs`](../../../Content.Client/_WG/AdBeacon/WGAdBeaconBoundUserInterface.cs)
- [`Content.Client/_WG/AdBeacon/WGAdBeaconWindow.xaml`](../../../Content.Client/_WG/AdBeacon/WGAdBeaconWindow.xaml)
- [`Content.Client/_WG/AdBeacon/WGAdBeaconWindow.xaml.cs`](../../../Content.Client/_WG/AdBeacon/WGAdBeaconWindow.xaml.cs)
- [`Content.Client/_WG/AdBeacon/WGBlockAdsSystem.cs`](../../../Content.Client/_WG/AdBeacon/WGBlockAdsSystem.cs)
- [`Content.Client/_WG/AdBeacon/WGBroadcastEntry.xaml`](../../../Content.Client/_WG/AdBeacon/WGBroadcastEntry.xaml)
- [`Content.Client/_WG/AdBeacon/WGBroadcastEntry.xaml.cs`](../../../Content.Client/_WG/AdBeacon/WGBroadcastEntry.xaml.cs)
- [`Content.Client/_WG/AdBeacon/WGBroadcastList.xaml`](../../../Content.Client/_WG/AdBeacon/WGBroadcastList.xaml)
- [`Content.Client/_WG/AdBeacon/WGBroadcastList.xaml.cs`](../../../Content.Client/_WG/AdBeacon/WGBroadcastList.xaml.cs)
- [`Content.Client/_WG/AdBeacon/WGHelmBroadcastSystem.cs`](../../../Content.Client/_WG/AdBeacon/WGHelmBroadcastSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconMachineTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconMachineTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Helm.cs`](../../../Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Helm.cs)
- [`Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Pda.cs`](../../../Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Pda.cs)
- [`Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Pilots.cs`](../../../Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Pilots.cs)
- [`Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Station.cs`](../../../Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Station.cs)
- [`Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Visuals.cs`](../../../Content.IntegrationTests/Tests/_WG/AdBeacon/WGAdBeaconTest.Visuals.cs)

### Unit tests

- [`Content.Tests/_WG/AdBeacon/WGAdPricingTest.cs`](../../../Content.Tests/_WG/AdBeacon/WGAdPricingTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/AdBeacon/ad_beacon.yml`](../../../Resources/Prototypes/_WG/AdBeacon/ad_beacon.yml)
- [`Resources/Prototypes/_WG/AdBeacon/guidebook.yml`](../../../Resources/Prototypes/_WG/AdBeacon/guidebook.yml)

### Localization

- [`Resources/Locale/en-US/_WG/AdBeacon/ad_beacon.ftl`](../../../Resources/Locale/en-US/_WG/AdBeacon/ad_beacon.ftl)

### Textures

- [`Resources/Textures/_WG/AdBeacon/ad_beacon.rsi/`](../../../Resources/Textures/_WG/AdBeacon/ad_beacon.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/AdBeacon/Guidebook/AdBeacon.md`](../../../Resources/ServerInfo/_WG/AdBeacon/Guidebook/AdBeacon.md)

## Non-modular edits

- [`Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml`](../../../Resources/Prototypes/_Mono/Catalogs/VendingMachines/Inventories/flatpackvendpremium.yml): ad beacons are an off-the-shelf fitting
- [`Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml`](../../../Resources/Prototypes/_NF/Catalog/VendingMachines/Inventories/flatpackvend.yml): ad beacons are an off-the-shelf fitting
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): ad beacon board

<!-- WOLFGATE-GENERATED END -->

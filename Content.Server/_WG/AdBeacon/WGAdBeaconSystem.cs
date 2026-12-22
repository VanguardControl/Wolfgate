using System.Numerics;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Server._WG.Encounters.Systems;
using Content.Shared._Mono.Economy;
using Content.Shared._WG.AdBeacon;
using Content.Shared.GameTicking;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.AdBeacon;

/// <summary>Decides who gets a beacon's advert, when and for how much, and hands it to a delivery channel.</summary>
public sealed partial class WGAdBeaconSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedCreditReceiverSystem _cash = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleConsoleSystem _consoles = default!;
    [Dependency] private WGPlayerShipSystem _playerShips = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    private readonly Dictionary<EntityUid, WGAdvertiserState> _advertisers = new();
    private readonly Dictionary<WGAdRecipient, TimeSpan> _lastReceived = new();

    private readonly Dictionary<EntityUid, Entity<WGAdBeaconComponent>> _running = new();
    private readonly HashSet<EntityUid> _flownShips = new();
    private readonly HashSet<ICommonSession> _reached = new();
    private TimeSpan _nextCheck;
    private TimeSpan _cooldown;
    private TimeSpan _recipientGap;

    /// <summary>Delivers to ships. Without one, no ship is charged.</summary>
    public IWGAdChannel<EntityUid>? ShipChannel;

    /// <summary>Delivers to people. Without one, nobody is charged.</summary>
    public IWGAdChannel<ICommonSession>? PeopleChannel;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        Subs.CVar(_cfg, WGAdBeaconCVars.Cooldown, value => _cooldown = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_cfg, WGAdBeaconCVars.RecipientGap, value => _recipientGap = TimeSpan.FromSeconds(value), true);
        InitializeMachine();
        InitializeLimit();
        InitializeVisuals();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        CheckMovedBeacons();

        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        Check();
        UpdateScreens();
        UpdateOpenWindows();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _advertisers.Clear();
        _lastReceived.Clear();
    }

    /// <summary>Switches a beacon on or off. Refuses to switch on an empty or loose one.</summary>
    public bool TrySetEnabled(Entity<WGAdBeaconComponent> beacon, bool enabled)
    {
        if (enabled && !beacon.Comp.Enabled && (!HasCash(beacon) || !Transform(beacon).Anchored))
            return false;

        beacon.Comp.Enabled = enabled;
        UpdateScreen(beacon);
        return true;
    }

    private bool HasCash(EntityUid beacon)
    {
        return _cash.GetCashBalance(beacon) > 0;
    }

    /// <summary>Who an advert counts as coming from: the ship, or on a station the beacon itself.</summary>
    public EntityUid GetAdvertiser(EntityUid grid, EntityUid beacon)
    {
        return _playerShips.IsStation(grid) ? beacon : grid;
    }

    /// <summary>Whether a player has Block Ads on for their PDA.</summary>
    public bool BlocksAds(ICommonSession session)
    {
        return _netCfg.GetClientCVar(session.Channel, WGAdBeaconCVars.BlockAds);
    }

    private void Check()
    {
        var now = _timing.CurTime;

        FindRunningBeacons();
        UpdateVisits(now);
        ForgetOldDeliveries(now);

        if (_running.Count == 0)
            return;

        FindFlownShips();
        foreach (var (advertiser, beacon) in _running)
        {
            if ((beacon.Comp.Audience & WGAdAudience.Ships) != 0)
                PlayToShips(advertiser, beacon, now);

            if ((beacon.Comp.Audience & WGAdAudience.People) != 0)
                PlayToPeople(advertiser, beacon, now);
        }
    }

    private void FindRunningBeacons()
    {
        _running.Clear();

        // Grid stasis pauses a beacon nobody is near, but ships far off are still in its range.
        var query = AllEntityQuery<WGAdBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beacon, out var xform))
        {
            if (!beacon.Enabled ||
                !xform.Anchored ||
                xform.GridUid is not { } grid ||
                string.IsNullOrWhiteSpace(beacon.Text) ||
                !this.IsPowered(uid, EntityManager))
            {
                continue;
            }

            var advertiser = GetAdvertiser(grid, uid);
            if (!_running.TryAdd(advertiser, (uid, beacon)))
                continue;

            var state = _advertisers.GetOrNew(advertiser);
            state.BeaconPosition = xform.Coordinates;
            state.ShipRange = ClampShipRange(beacon.ShipRange);
            state.PeopleRange = ClampPeopleRange(beacon.PeopleRange);
        }
    }

    /// <summary>Follows known recipients in and out of range, even while the beacon is off.</summary>
    private void UpdateVisits(TimeSpan now)
    {
        var leaveMultiplier = _cfg.GetCVar(WGAdBeaconCVars.LeaveMultiplier);

        foreach (var (advertiser, state) in _advertisers)
        {
            if (TerminatingOrDeleted(advertiser))
            {
                _advertisers.Remove(advertiser);
                continue;
            }

            foreach (var (recipient, visit) in state.Visits)
            {
                var range = recipient.IsShip ? state.ShipRange : state.PeopleRange;
                var distance = GetDistance(advertiser, state, recipient);

                if (visit.InRange && !(distance <= range * leaveMultiplier))
                    visit.Leave();
                else if (!visit.InRange && distance <= range)
                    visit.Return(now, _cooldown);

                if (!visit.InRange && !visit.OnCooldown(now, _cooldown))
                    state.Visits.Remove(recipient);
            }

            if (state.Visits.Count == 0 && !_running.ContainsKey(advertiser))
                _advertisers.Remove(advertiser);
        }
    }

    private void ForgetOldDeliveries(TimeSpan now)
    {
        foreach (var recipient in _lastReceived.Keys)
        {
            if (!ReceivedRecently(recipient, now))
                _lastReceived.Remove(recipient);
        }
    }

    private void FindFlownShips()
    {
        _flownShips.Clear();

        foreach (var pilot in GetAdPilots())
        {
            _flownShips.Add(pilot.Ship);
        }
    }

    /// <summary>Every player flying a ship from a helm whose own ship doesn't have Block Ads on.</summary>
    public IEnumerable<WGAdPilot> GetAdPilots()
    {
        var query = EntityQueryEnumerator<PilotComponent, ActorComponent>();
        while (query.MoveNext(out _, out var pilot, out var actor))
        {
            if (pilot.Console is not { } helm ||
                TerminatingOrDeleted(helm) ||
                _consoles.GetDroneConsole(helm) is not { } console ||
                Transform(console).GridUid is not { } ship ||
                HasComp<WGShipBlockAdsComponent>(Transform(helm).GridUid))
            {
                continue;
            }

            yield return new WGAdPilot(actor.PlayerSession, helm, ship);
        }
    }

    /// <summary>Whether an advert may carry its ship's name and coordinates. A ship hiding its label never does.</summary>
    public bool NamesShip(WGAdvert advert)
    {
        const IFFFlags hidden = IFFFlags.Hide | IFFFlags.HideLabel | IFFFlags.HideLabelAlways;
        return advert.ShowShip && !(TryComp<IFFComponent>(advert.Ship, out var iff) && (iff.Flags & hidden) != 0);
    }

    /// <summary>Where an advert says it comes from: the ship, or on a station the beacon.</summary>
    public Vector2 GetPosition(WGAdvert advert)
    {
        return _transform.GetWorldPosition(GetAdvertiser(advert.Ship, advert.Beacon));
    }

    private void PlayToShips(EntityUid advertiser, Entity<WGAdBeaconComponent> beacon, TimeSpan now)
    {
        if (ShipChannel is not { } channel)
            return;

        var state = _advertisers[advertiser];
        var rates = WGAdRates.ForShips(_cfg);
        var ownGrid = Transform(beacon).GridUid;

        foreach (var target in _flownShips)
        {
            if (target == ownGrid || IsCloaked(target))
                continue;

            if (!TryPlay(advertiser, state, beacon, WGAdRecipient.ForShip(target), target, channel, rates, now))
                return;
        }
    }

    private void PlayToPeople(EntityUid advertiser, Entity<WGAdBeaconComponent> beacon, TimeSpan now)
    {
        if (PeopleChannel is not { } channel)
            return;

        var state = _advertisers[advertiser];
        var rates = WGAdRates.ForPeople(_cfg);
        var ownShip = Transform(beacon).GridUid is { } own && !_playerShips.IsStation(own) ? own : (EntityUid?) null;

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } body || TerminatingOrDeleted(body))
                continue;

            // Paying for someone aboard a cloaked ship would give the ship away too.
            var grid = Transform(body).GridUid;
            if (grid != null && grid == ownShip || grid is { } aboard && IsCloaked(aboard) || BlocksAds(session))
                continue;

            if (!TryPlay(advertiser, state, beacon, WGAdRecipient.ForPlayer(session.UserId), session, channel, rates, now))
                return;
        }
    }

    /// <summary>Plays the advert to one recipient if it is due and paid for. False once the beacon can't pay.</summary>
    private bool TryPlay<TRecipient>(
        EntityUid advertiser,
        WGAdvertiserState state,
        Entity<WGAdBeaconComponent> beacon,
        WGAdRecipient recipient,
        TRecipient target,
        IWGAdChannel<TRecipient> channel,
        WGAdRates rates,
        TimeSpan now)
    {
        if (!CanAfford(beacon))
            return false;

        var range = recipient.IsShip ? state.ShipRange : state.PeopleRange;
        if (GetDistance(advertiser, state, recipient) is not { } distance)
            return true;

        if (!state.Visits.TryGetValue(recipient, out var visit))
        {
            if (!(distance <= range))
                return true;

            visit = new WGAdVisit();
            state.Visits.Add(recipient, visit);
        }

        if (!visit.IsDue || ReceivedRecently(recipient, now))
            return true;

        if (Transform(beacon).GridUid is not { } grid)
            return true;

        var advert = new WGAdvert(grid, beacon, beacon.Comp.Text, beacon.Comp.ShowShip);
        _reached.Clear();
        channel.GetReached(advert, target, _reached);
        if (!AnyoneDue(state, now))
            return true;

        // A visit lasts a little past the range, but nobody costs more than the price at the range.
        var price = WGAdPricing.Price(beacon.Comp.Text, Math.Min(distance, range), rates);
        if (price > 0 && !_cash.TryCashPayment(beacon, price, out _))
            return false;

        Record(state, recipient, now);
        foreach (var player in _reached)
        {
            Record(state, WGAdRecipient.ForPlayer(player.UserId), now);
        }

        _sending.Add(beacon);
        channel.Deliver(advert, target);
        return true;
    }

    /// <summary>Whether any player the advert would reach hasn't just had one, at a helm or on their PDA.</summary>
    private bool AnyoneDue(WGAdvertiserState state, TimeSpan now)
    {
        foreach (var player in _reached)
        {
            var recipient = WGAdRecipient.ForPlayer(player.UserId);
            var onCooldown = state.Visits.TryGetValue(recipient, out var visit) && visit.OnCooldown(now, _cooldown);
            if (!onCooldown && !ReceivedRecently(recipient, now))
                return true;
        }

        return false;
    }

    private void Record(WGAdvertiserState state, WGAdRecipient recipient, TimeSpan now)
    {
        state.Visits.GetOrNew(recipient).Play(now);
        _lastReceived[recipient] = now;
    }

    /// <summary>Whether the cash covers the most this beacon can charge for one recipient.</summary>
    private bool CanAfford(Entity<WGAdBeaconComponent> beacon)
    {
        return _cash.GetCashBalance(beacon) >= GetTopPrice(beacon);
    }

    private int GetTopPrice(WGAdBeaconComponent beacon)
    {
        var ships = (beacon.Audience & WGAdAudience.Ships) != 0
            ? WGAdPricing.Price(beacon.Text, beacon.ShipRange, WGAdRates.ForShips(_cfg))
            : 0;
        var people = (beacon.Audience & WGAdAudience.People) != 0
            ? WGAdPricing.Price(beacon.Text, beacon.PeopleRange, WGAdRates.ForPeople(_cfg))
            : 0;

        return Math.Max(ships, people);
    }

    private bool ReceivedRecently(WGAdRecipient recipient, TimeSpan now)
    {
        return _lastReceived.TryGetValue(recipient, out var last) && now - last < _recipientGap;
    }

    private bool IsCloaked(EntityUid grid)
    {
        return TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & IFFFlags.Hide) != 0;
    }

    /// <summary>Metres from an advertiser to a ship, or from its beacon to a person. Null if on another map or gone.</summary>
    private float? GetDistance(EntityUid advertiser, WGAdvertiserState state, WGAdRecipient recipient)
    {
        EntityUid target;
        if (recipient.IsShip)
            target = recipient.Ship;
        else if (_players.TryGetSessionById(recipient.Player, out var session) && session.AttachedEntity is { } body)
            target = body;
        else
            return null;

        if (TerminatingOrDeleted(target))
            return null;

        var map = Transform(advertiser).MapID;
        if (map == MapId.Nullspace || Transform(target).MapID != map)
            return null;

        return recipient.IsShip
            ? Vector2.Distance(GetCentre(advertiser), GetCentre(target))
            : Vector2.Distance(_transform.ToMapCoordinates(state.BeaconPosition).Position, _transform.GetWorldPosition(target));
    }

    /// <summary>A grid's middle, or where anything else is.</summary>
    private Vector2 GetCentre(EntityUid uid)
    {
        var local = TryComp<MapGridComponent>(uid, out var comp) ? comp.LocalAABB.Center : Vector2.Zero;
        return Vector2.Transform(local, _transform.GetWorldMatrix(uid));
    }
}

/// <summary>A player flying a ship. The helm is the console they use, which can be aboard another ship.</summary>
public readonly record struct WGAdPilot(ICommonSession Session, EntityUid Helm, EntityUid Ship);

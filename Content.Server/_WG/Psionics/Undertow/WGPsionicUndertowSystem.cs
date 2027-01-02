using System.Numerics;
using Content.Server._WG.Noise;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Server.Atmos.Components;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Actions;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Undertow;

/// <summary>
/// The Undertow on the server: Look and Sink, the layer only psion eyes see, and noise as weather for those looking.
/// </summary>
public sealed partial class WGPsionicUndertowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private Perception.WGFieldPerceptionSystem _fields = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private VisibilitySystem _visibility = default!;
    [Dependency] private EyeSystem _eye = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    public const string Look = "WGPsionicLook";
    public const string Sink = "WGPsionicSink";

    private const ushort Normal = 1;
    private const ushort Layer = WGPsionics.UndertowLayer;
    private const int MaxRipples = 128;

    /// <summary>The layers shots, beams and blades look for, taken off the sunk.</summary>
    private const int Struck = (int) (CollisionGroup.Opaque | CollisionGroup.BulletImpassable | CollisionGroup.LaserImpassable);
    private static readonly TimeSpan SightPeriod = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan CheckPeriod = TimeSpan.FromSeconds(0.2);

    private static readonly Vector2i[] Around =
    [
        new(0, 1), new(0, -1), new(1, 0), new(-1, 0),
        new(1, 1), new(-1, 1), new(1, -1), new(-1, -1),
    ];

    private readonly List<Ripple> _ripples = new();
    private readonly List<EntityUid> _ending = new();
    private readonly List<(EntityUid Uid, bool Stun)> _forced = new();
    private TimeSpan _nextSight;
    private TimeSpan _nextCheck;

    private readonly record struct Ripple(MapCoordinates At, float Strength, WGUndertowRippleKind Kind, TimeSpan When);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicSunkComponent, ComponentStartup>(OnSunkStartup);
        SubscribeLocalEvent<WGPsionicSunkComponent, ComponentShutdown>(OnSunkShutdown);
        SubscribeLocalEvent<WGPsionicSunkComponent, StunnedEvent>(OnSunkStunned);
        SubscribeLocalEvent<WGPsionicSunkComponent, KnockedDownEvent>(OnSunkKnocked);
        SubscribeLocalEvent<WGPsionicLookingComponent, ComponentStartup>(OnLookStartup);
        SubscribeLocalEvent<WGPsionicLookingComponent, ComponentShutdown>(OnLookShutdown);
        SubscribeLocalEvent<WGPsionicLookingComponent, StunnedEvent>(OnLookStunned);
        SubscribeLocalEvent<WGPsionicLookingComponent, KnockedDownEvent>(OnLookKnocked);
        SubscribeLocalEvent<WGPsionicUndertowSightComponent, ComponentStartup>(OnSightStartup);
        SubscribeLocalEvent<WGPsionicUndertowSightComponent, GetVisMaskEvent>(OnGetVisMask);
        SubscribeLocalEvent<WGPsionicCastAttemptEvent>(OnCastAttempt);
        SubscribeLocalEvent<WGPsionicListenEvent>(OnListen);
        SubscribeLocalEvent<WGNoiseEvent>(OnNoise);
        SubscribeLocalEvent<WGPsionicForcedUpEvent>(OnForcedUp);
        SubscribeLocalEvent<WGPsionRemovedEvent>(OnPsionRemoved);
        SubscribeLocalEvent<WGPsionicLetGoEvent>(OnLetGo);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _ripples.Clear());
    }

    // Public pieces for the rest of the module.

    /// <summary>Whether someone is looking into the Undertow right now.</summary>
    public bool IsLooking(EntityUid uid)
    {
        return HasComp<WGPsionicLookingComponent>(uid);
    }

    /// <summary>Whether someone is sunk in the Undertow.</summary>
    public bool IsSunk(EntityUid uid)
    {
        return HasComp<WGPsionicSunkComponent>(uid);
    }

    /// <summary>Whether only psion eyes are sent something now: somebody sunk, an Angler that hasn't struck, a shrine.</summary>
    public bool IsHidden(EntityUid uid)
    {
        return TryComp<VisibilityComponent>(uid, out var vis) && (vis.Layer & Normal) == 0 && (vis.Layer & Layer) != 0;
    }

    /// <summary>
    /// Puts anything on the Undertow's layer, where only psion eyes see it, or takes it off again. A thing that is
    /// not there is never sent to anyone else's client.
    /// </summary>
    public void SetInUndertow(EntityUid uid, bool under)
    {
        if (TerminatingOrDeleted(uid))
            return;

        var vis = EnsureComp<VisibilityComponent>(uid);
        if (under)
        {
            _visibility.AddLayer((uid, vis), Layer, false);
            _visibility.RemoveLayer((uid, vis), Normal, false);
        }
        else
        {
            _visibility.AddLayer((uid, vis), Normal, false);
            _visibility.RemoveLayer((uid, vis), Layer, false);
        }

        _visibility.RefreshVisibility(uid, vis);
    }

    /// <summary>Turns Look on or off. False if they are in no state to look.</summary>
    public bool ToggleLook(EntityUid uid)
    {
        if (RemComp<WGPsionicLookingComponent>(uid))
            return true;

        if (_bodies.CannotAct(uid))
            return false;

        AddComp<WGPsionicLookingComponent>(uid);
        return true;
    }

    /// <summary>Sinks someone into the Undertow. False, with a reason, if the noise around them won't let them.</summary>
    public bool TrySink(EntityUid uid, out string? refusal)
    {
        refusal = null;
        if (IsSunk(uid))
            return false;

        if (_psionics.Listen(uid).Dampened)
        {
            refusal = Loc.GetString("wg-psionics-undertow-refuse-noise");
            return false;
        }

        if (Transform(uid).MapID == MapId.Nullspace)
            return false;

        AddComp<WGPsionicSunkComponent>(uid);
        _popup.PopupEntity(Loc.GetString("wg-psionics-undertow-sink"), uid, uid, PopupType.Small);
        return true;
    }

    /// <summary>Starts the half-second rise to the surface.</summary>
    public void BeginRise(Entity<WGPsionicSunkComponent> ent)
    {
        if (ent.Comp.RiseAt != null)
            return;

        ent.Comp.RiseAt = _timing.CurTime + TimeSpan.FromSeconds(_cfg.GetCVar(WGPsionicUndertowCVars.RiseSeconds));
    }

    /// <summary>Brings someone up at once, stunned for this long if at all.</summary>
    public void ForceUp(EntityUid uid, TimeSpan stun = default)
    {
        if (!RemComp<WGPsionicSunkComponent>(uid))
            return;

        _popup.PopupEntity(Loc.GetString("wg-psionics-undertow-thrown-up"), uid, uid, PopupType.MediumCaution);
        if (stun > TimeSpan.Zero)
            _stun.TryParalyze(uid, stun, true);
    }

    // Sink.

    private void OnSunkStartup(Entity<WGPsionicSunkComponent> ent, ref ComponentStartup args)
    {
        var uid = ent.Owner;
        if (TryComp<WGPsionComponent>(uid, out var psion))
        {
            ent.Comp.Colour = psion.Colour;
            Dirty(ent);
        }

        var vis = EnsureComp<VisibilityComponent>(uid);
        ent.Comp.HadNormal ??= (vis.Layer & Normal) != 0;
        _visibility.AddLayer((uid, vis), Layer, false);
        _visibility.RemoveLayer((uid, vis), Normal, false);
        _visibility.RefreshVisibility(uid, vis);

        // Nothing aimed hits them: not bullets, not beams.
        if (TryComp<FixturesComponent>(uid, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
            {
                var strip = fixture.CollisionLayer & Struck;
                if (strip == 0)
                    continue;

                ent.Comp.Stripped[id] = strip;
                _physics.SetCollisionLayer(uid, id, fixture, fixture.CollisionLayer & ~strip, fixtures);
            }
        }

        if (!HasComp<PressureImmunityComponent>(uid))
        {
            AddComp<PressureImmunityComponent>(uid);
            ent.Comp.AddedPressureImmunity = true;
        }

        if (TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(uid, pullable);
        if (TryComp<PullerComponent>(uid, out var puller) && puller.Pulling is { } pulled && TryComp<PullableComponent>(pulled, out var theirs))
            _pulling.TryStopPull(pulled, theirs);

        var xform = Transform(uid);
        ent.Comp.LastMap = xform.MapUid;
        ent.Comp.LastPosition = _transform.GetWorldPosition(xform);
        SetToggled(uid, Sink, true);
    }

    private void OnSunkShutdown(Entity<WGPsionicSunkComponent> ent, ref ComponentShutdown args)
    {
        var uid = ent.Owner;
        if (TerminatingOrDeleted(uid))
            return;

        if (TryComp<VisibilityComponent>(uid, out var vis))
        {
            if (ent.Comp.HadNormal != false)
                _visibility.AddLayer((uid, vis), Normal, false);
            _visibility.RemoveLayer((uid, vis), Layer, false);
            _visibility.RefreshVisibility(uid, vis);
        }

        if (TryComp<FixturesComponent>(uid, out var fixtures))
        {
            foreach (var (id, strip) in ent.Comp.Stripped)
            {
                if (fixtures.Fixtures.TryGetValue(id, out var fixture))
                    _physics.SetCollisionLayer(uid, id, fixture, fixture.CollisionLayer | strip, fixtures);
            }
        }

        ent.Comp.Stripped.Clear();
        if (ent.Comp.AddedPressureImmunity)
            RemComp<PressureImmunityComponent>(uid);

        SlideToFreeTile(uid);
        SetToggled(uid, Sink, false);

        var colour = ent.Comp.Colour;
        var at = _transform.GetMapCoordinates(uid);
        _psionics.Tell(at, _cfg.GetCVar(WGPsionicsCVars.TellRadius), 0.4f, colour, WGPsionicTellKind.Spend);
        _psionics.Shimmer(Transform(uid).Coordinates, colour);
    }

    private void OnSunkStunned(Entity<WGPsionicSunkComponent> ent, ref StunnedEvent args)
    {
        ForceUp(ent);
    }

    private void OnSunkKnocked(Entity<WGPsionicSunkComponent> ent, ref KnockedDownEvent args)
    {
        ForceUp(ent);
    }

    /// <summary>If something solid stands where they come up, they come up beside it. Inside something, they stay in it.</summary>
    private void SlideToFreeTile(EntityUid uid)
    {
        var xform = Transform(uid);
        if (_container.IsEntityInContainer(uid) || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        if (!_turf.IsTileBlocked(gridUid, here, CollisionGroup.MobMask, grid))
            return;

        var start = _random.Next(Around.Length);
        for (var pass = 0; pass < 2; pass++)
        {
            var mask = pass == 0 ? CollisionGroup.MobMask : CollisionGroup.Impassable;
            for (var i = 0; i < Around.Length; i++)
            {
                var tile = here + Around[(start + i) % Around.Length];
                if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef)
                    || tileRef.Tile.IsEmpty
                    || _turf.IsTileBlocked(gridUid, tile, mask, grid))
                    continue;

                _transform.SetCoordinates(uid, _map.GridTileToLocal(gridUid, grid, tile));
                return;
            }
        }
    }

    private void OnForcedUp(ref WGPsionicForcedUpEvent args)
    {
        if (!IsSunk(args.Psion))
            return;

        // The grenade stuns them itself.
        ForceUp(args.Psion);
        args.Handled = true;
    }

    /// <summary>Sunk, a psion hears nothing of the world and draws faster than anywhere.</summary>
    private void OnListen(ref WGPsionicListenEvent args)
    {
        if (!IsSunk(args.Psion))
            return;

        args.Loudness = 0f;
        if (args.Multiplier > 0f)
            args.Multiplier = Math.Max(args.Multiplier, _cfg.GetCVar(WGPsionicsCVars.DrawSunk));
    }

    /// <summary>Sunk, only what is meant for the Undertow can be used; pressing Sink again starts the rise.</summary>
    private void OnCastAttempt(ref WGPsionicCastAttemptEvent args)
    {
        if (args.Cancelled || !TryComp<WGPsionicSunkComponent>(args.Psion, out var sunk))
            return;

        if (args.Power.ID == Sink)
        {
            BeginRise((args.Psion, sunk));
            args.Cancel("wg-psionics-undertow-rising");
            return;
        }

        if (args.Power.WhileSunk || args.Power.ID == WGPsionics.BeStill || args.Power.ID == WGPsionics.Overdraw)
            return;

        args.Cancel("wg-psionics-undertow-refuse-sunk");
    }

    // Look.

    private void OnLookStartup(Entity<WGPsionicLookingComponent> ent, ref ComponentStartup args)
    {
        SetToggled(ent, Look, true);
        if (!TryComp<ActorComponent>(ent, out var actor))
            return;

        var at = _transform.GetMapCoordinates(ent);
        var range = _cfg.GetCVar(WGPsionicUndertowCVars.WeatherRange);
        var now = _timing.CurTime;
        var list = new List<WGUndertowRipple>();
        foreach (var ripple in _ripples)
        {
            if (Near(ripple.At, at, range) && ToNet(ripple, now) is { } net)
                list.Add(net);
        }

        if (list.Count > 0)
            RaiseNetworkEvent(new WGPsionicUndertowRippleEvent(list), actor.PlayerSession);
    }

    private void OnLookShutdown(Entity<WGPsionicLookingComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            SetToggled(ent, Look, false);
    }

    private void OnLookStunned(Entity<WGPsionicLookingComponent> ent, ref StunnedEvent args)
    {
        RemCompDeferred<WGPsionicLookingComponent>(ent);
    }

    private void OnLookKnocked(Entity<WGPsionicLookingComponent> ent, ref KnockedDownEvent args)
    {
        RemCompDeferred<WGPsionicLookingComponent>(ent);
    }

    // Psion eyes.

    private void OnSightStartup(Entity<WGPsionicUndertowSightComponent> ent, ref ComponentStartup args)
    {
        _eye.RefreshVisibilityMask(ent.Owner);
    }

    private void OnGetVisMask(Entity<WGPsionicUndertowSightComponent> ent, ref GetVisMaskEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running
            && TryComp<WGPsionComponent>(ent, out var psion)
            && psion.LifeStage <= ComponentLifeStage.Running)
            args.VisibilityMask |= Layer;
    }

    private void OnPsionRemoved(ref WGPsionRemovedEvent args)
    {
        var uid = args.Psion;
        if (TerminatingOrDeleted(uid))
            return;

        RemCompDeferred<WGPsionicLookingComponent>(uid);
        RemCompDeferred<WGPsionicSunkComponent>(uid);
        RemCompDeferred<WGPsionicUndertowSightComponent>(uid);
        _eye.RefreshVisibilityMask(uid);
    }

    private void OnLetGo(ref WGPsionicLetGoEvent args)
    {
        RemComp<WGPsionicLookingComponent>(args.Psion);
        RemComp<WGPsionicSunkComponent>(args.Psion);
    }

    // Noise as weather.

    private void OnNoise(ref WGNoiseEvent args)
    {
        if (args.At.MapId == MapId.Nullspace)
            return;

        var kind = args.Kind.HasFlag(WGNoiseKind.Blast) ? WGUndertowRippleKind.Blast
            : args.Kind.HasFlag(WGNoiseKind.Gunfire) ? WGUndertowRippleKind.Gunfire
            : WGUndertowRippleKind.Other;

        if (args.Kind != WGNoiseKind.Machine)
            AddRipple(new Ripple(args.At, args.Strength, kind, _timing.CurTime));

        if (kind == WGUndertowRippleKind.Other)
            return;

        // Noise pulls the sunk up; a blast throws them out.
        var reach = _cfg.GetCVar(kind == WGUndertowRippleKind.Blast ? WGPsionicUndertowCVars.BlastRange : WGPsionicUndertowCVars.GunRange);
        var stun = kind == WGUndertowRippleKind.Blast ? TimeSpan.FromSeconds(_cfg.GetCVar(WGPsionicUndertowCVars.BlastStun)) : TimeSpan.Zero;
        _forced.Clear();
        var query = EntityQueryEnumerator<WGPsionicSunkComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == args.At.MapId && Near(_transform.GetMapCoordinates(uid, xform), args.At, reach))
                _forced.Add((uid, stun > TimeSpan.Zero));
        }

        foreach (var (uid, stunned) in _forced)
            ForceUp(uid, stunned ? stun : TimeSpan.Zero);
    }

    /// <summary>Where someone died, their shape stands in the water for a while.</summary>
    private void OnMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || TerminatingOrDeleted(args.Target))
            return;

        var at = _transform.GetMapCoordinates(args.Target);
        if (at.MapId != MapId.Nullspace)
            AddRipple(new Ripple(at, 1f, WGUndertowRippleKind.Death, _timing.CurTime));
    }

    private void AddRipple(Ripple ripple)
    {
        if (_ripples.Count >= MaxRipples)
            _ripples.RemoveAt(0);
        _ripples.Add(ripple);

        // Those looking nearby see it as it happens.
        var range = _cfg.GetCVar(WGPsionicUndertowCVars.WeatherRange);
        var query = EntityQueryEnumerator<WGPsionicLookingComponent, ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var actor, out var xform))
        {
            if (xform.MapID != ripple.At.MapId
                || !Near(_transform.GetMapCoordinates(uid, xform), ripple.At, range)
                || ToNet(ripple, ripple.When) is not { } net)
                continue;

            RaiseNetworkEvent(new WGPsionicUndertowRippleEvent(new List<WGUndertowRipple> { net }), actor.PlayerSession);
        }
    }

    private WGUndertowRipple? ToNet(Ripple ripple, TimeSpan now)
    {
        var map = _map.GetMapOrInvalid(ripple.At.MapId);
        if (!map.IsValid())
            return null;

        return new WGUndertowRipple(GetNetEntity(map), ripple.At.Position, ripple.Strength, ripple.Kind, (float) (now - ripple.When).TotalSeconds);
    }

    private static bool Near(MapCoordinates a, MapCoordinates b, float range)
    {
        return a.MapId == b.MapId && (a.Position - b.Position).LengthSquared() <= range * range;
    }

    private void SetToggled(EntityUid uid, string power, bool on)
    {
        if (TryComp<WGPsionComponent>(uid, out var psion) && psion.Actions.TryGetValue(power, out var action))
            _actions.SetToggled(action, on);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Every psion's eye sees the layer, looking or not.
        var psions = EntityQueryEnumerator<WGPsionComponent>();
        while (psions.MoveNext(out var uid, out _))
        {
            if (!HasComp<WGPsionicUndertowSightComponent>(uid))
                AddComp<WGPsionicUndertowSightComponent>(uid);
        }

        var now = _timing.CurTime;
        if (now >= _nextCheck)
        {
            _nextCheck = now + CheckPeriod;
            CheckSunk(now);
            CheckLooking(now);
        }

        if (now >= _nextSight)
        {
            _nextSight = now + SightPeriod;
            SendSight();
            var echo = TimeSpan.FromSeconds(_cfg.GetCVar(WGPsionicUndertowCVars.EchoSeconds));
            _ripples.RemoveAll(r => now - r.When > echo);
        }
    }

    /// <summary>Rising, moving, and whatever else ends being sunk.</summary>
    private void CheckSunk(TimeSpan now)
    {
        _ending.Clear();
        _forced.Clear();
        var perHold = Math.Max(1f, _cfg.GetCVar(WGPsionicUndertowCVars.MoveTiles));
        var query = EntityQueryEnumerator<WGPsionicSunkComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sunk, out var xform))
        {
            if (sunk.RiseAt is { } rise && now >= rise)
            {
                _ending.Add(uid);
                continue;
            }

            if (_bodies.IsCarried(uid))
            {
                _ending.Add(uid);
                continue;
            }

            if (_bodies.CannotAct(uid))
            {
                _forced.Add((uid, false));
                continue;
            }

            var position = _transform.GetWorldPosition(xform);
            if (xform.MapUid == sunk.LastMap)
            {
                var step = (position - sunk.LastPosition).Length();
                // A teleport isn't walking.
                if (step < 5f)
                    sunk.Moved += step;
            }

            sunk.LastMap = xform.MapUid;
            sunk.LastPosition = position;
            if (sunk.Moved < perHold || !TryComp<WGPsionComponent>(uid, out var psion))
                continue;

            sunk.Moved -= perHold;
            if (psion.Holds > 0)
            {
                _psionics.SetHolds((uid, psion), psion.Holds - 1, psion.Debt);
                continue;
            }

            _popup.PopupEntity(Loc.GetString("wg-psionics-undertow-spent"), uid, uid, PopupType.MediumCaution);
            _ending.Add(uid);
        }

        foreach (var uid in _ending)
            RemComp<WGPsionicSunkComponent>(uid);

        foreach (var (uid, _) in _forced)
            ForceUp(uid);
    }

    private void CheckLooking(TimeSpan now)
    {
        _ending.Clear();
        var query = EntityQueryEnumerator<WGPsionicLookingComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!TryComp<WGPsionComponent>(uid, out var psion)
                || _bodies.CannotAct(uid)
                || WGPsionicsSystem.Stilled(psion, now))
                _ending.Add(uid);
        }

        foreach (var uid in _ending)
            RemComp<WGPsionicLookingComponent>(uid);
    }

    /// <summary>Tells each looking psion where the other psions in their sight are, and in what colour.</summary>
    private void SendSight()
    {
        var range = _cfg.GetCVar(WGPsionicUndertowCVars.SightRange);
        var lookers = EntityQueryEnumerator<WGPsionicLookingComponent, ActorComponent, TransformComponent>();
        while (lookers.MoveNext(out var looker, out var look, out var actor, out var lookerXform))
        {
            var from = _transform.GetMapCoordinates(looker, lookerXform);
            var mapUid = lookerXform.MapUid;
            if (mapUid == null)
                continue;

            var glows = new List<WGUndertowGlow>();
            var psions = EntityQueryEnumerator<WGPsionComponent, TransformComponent>();
            while (psions.MoveNext(out var other, out var psion, out var xform))
            {
                if (other == looker || xform.MapUid != mapUid)
                    continue;

                var at = _transform.GetMapCoordinates(other, xform);
                if (!Near(at, from, range) || !_examine.InRangeUnOccluded(looker, other, range))
                    continue;

                glows.Add(new WGUndertowGlow(GetNetEntity(other), GetNetEntity(mapUid.Value), at.Position, psion.Colour, IsSunk(other)));
            }

            RaiseNetworkEvent(new WGPsionicUndertowSightEvent(glows,
                _fields.Read(looker, mapUid.Value, from, look)), actor.PlayerSession);
        }
    }
}

/// <summary>Marks a psion whose eye has been given the Undertow's layer.</summary>
[RegisterComponent]
public sealed partial class WGPsionicUndertowSightComponent : Component;

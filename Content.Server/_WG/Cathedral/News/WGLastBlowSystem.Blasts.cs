using System.Linq;
using Content.Server._WG.BalanceStats;
using Content.Server._WG.Cathedral.World;
using Content.Server.Explosion.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Server.NPC.Components;
using Content.Shared._WG.RMCCore.Explosion;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Explosion.Components;
using Content.Shared.Projectiles;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.News;

/// <summary>On whatever something throws about that goes off on the Shard. What it hits is hurt by nobody.</summary>
[RegisterComponent, Access(typeof(WGLastBlowSystem))]
public sealed partial class WGBlastPieceComponent : Component
{
    [ViewVariables]
    public EntityUid From;
}

/// <summary>Whose a blast on the Shard is, and who answers for a gun or a vehicle. A blast does its damage when what went off is gone already.</summary>
public sealed partial class WGLastBlowSystem
{
    /// <summary>For how long it is remembered whose something was that has gone off.</summary>
    private static readonly TimeSpan Remembers = TimeSpan.FromSeconds(30);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGFightStatsSystem _fights = default!;

    private readonly Dictionary<EntityUid, (EntityUid By, TimeSpan Until)> _blasts = new();

    /// <summary>What the blast came from that is doing its damage now. The same for a piece, and whom that hits.</summary>
    private EntityUid? _from, _piece, _hit;

    private void InitializeBlasts()
    {
        SubscribeLocalEvent<ActiveTimerTriggerComponent, ActiveTimerTriggerEvent>(OnPrimed);
        SubscribeLocalEvent<ProjectileGrenadeComponent, CMClusterSpawnedEvent>(OnPieces);
        SubscribeLocalEvent<WGBlastPieceComponent, ProjectileHitEvent>((ent, ref args) => (_piece, _hit) = (ent.Comp.From, args.Target));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // Damage is done in the tick in which it begins.
        (_from, _piece, _hit) = (null, null, null);
    }

    /// <summary>What falls out of a grenade that opens is whoever's that was.</summary>
    private void OnPrimed(Entity<ActiveTimerTriggerComponent> ent, ref ActiveTimerTriggerEvent args)
    {
        if (args.User is { } from && _blasts.TryGetValue(from, out var blast))
            _blasts[ent] = blast;
    }

    private void OnPieces(Entity<ProjectileGrenadeComponent> ent, ref CMClusterSpawnedEvent args)
    {
        if (!_world.OnWorld(Transform(ent).MapUid))
            return;

        foreach (var piece in args.Spawned)
        {
            EnsureComp<WGBlastPieceComponent>(piece).From = ent;
        }
    }

    /// <summary>What it comes from that something is hurt now by nobody.</summary>
    private EntityUid? From(EntityUid hurt) => hurt == _hit ? _piece : _from;

    /// <summary>Notes whose something is that goes off, while it is still there to ask. What a blast sets off is whoever's that blast is.</summary>
    public void GoesOff(EntityUid uid, EntityUid? user)
    {
        if (!_world.OnWorld(Transform(uid).MapUid))
            return;

        var now = _timing.CurTime;
        foreach (var (old, blast) in _blasts)
        {
            if (now >= blast.Until)
                _blasts.Remove(old);
        }

        if ((_fights.WhoseBlast(uid, user) ?? WhoseBlast(uid) ?? WhoseBlast(From(uid))) is { } by)
            _blasts[uid] = (by, now + Remembers);
    }

    /// <summary>What a blast came from that does damage from here on. Null once it is done.</summary>
    public void Deals(EntityUid? from) => _from = from;

    /// <summary>Whose the blast was that came from something. Null if it was nobody's.</summary>
    public EntityUid? WhoseBlast(EntityUid? from)
    {
        return from is { } uid && _blasts.TryGetValue(uid, out var blast) ? _numob.Attacker(blast.By) : null;
    }

    /// <summary>Whose doing it is that somebody is flashed. A lamp names nobody, and this whoever holds it.</summary>
    public EntityUid? WhoseFlash(EntityUid? user, EntityUid? used)
    {
        if (used is not { } lamp || TerminatingOrDeleted(lamp))
            return user;

        return _fights.WhoseBlast(lamp, user) ?? WhoseBlast(lamp) ?? (user == null ? _numob.Attacker(lamp) : null);
    }

    /// <summary>Everybody against whom it is held what somebody does: for a vehicle all who are in it, and else whoever answers for them.</summary>
    public List<EntityUid> Blamed(EntityUid by)
    {
        return TryComp<VehicleInteriorComponent>(by, out var vehicle) ? vehicle.Passengers.ToList() : Answers(by);
    }

    /// <summary>Who answers for what somebody does: for a gun that stands by itself those who set it up, for a vehicle its driver, and anybody else for themselves.</summary>
    public List<EntityUid> Answers(EntityUid by)
    {
        if (!HasComp<ActorComponent>(by) && TryComp<NPCImprintingOnSpawnBehaviourComponent>(by, out var imprint))
            return imprint.Friends.Where(friend => !TerminatingOrDeleted(friend)).ToList();

        if (TryComp<RMCVehicleComponent>(by, out var vehicle))
            return vehicle.Operator is { } driver && !TerminatingOrDeleted(driver) ? new List<EntityUid> { driver } : new List<EntityUid>();

        return new List<EntityUid> { by };
    }
}

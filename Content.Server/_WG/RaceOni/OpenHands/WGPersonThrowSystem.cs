using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Tiles;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.RaceOni.Ring;
using Content.Shared.Buckle.Components;
using Content.Shared.Chasm;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.IdentityManagement;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.OpenHands;

/// <summary>
/// The throw at the end of a heavy blow with empty hands. Where someone lands is settled before they leave the ground:
/// at most the mode's distance, short of anything solid, and never off a deck, into a chasm or onto lava. The wait before
/// the next throw is on the one thrown.
/// </summary>
public sealed partial class WGPersonThrowSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGOniRingRulesSystem _ring = default!;
    [Dependency] private WGOpenHandsSystem _open = default!;

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <summary>Half the width of the lane that has to be clear, and how far short of a wall a body stops, in tiles.</summary>
    private const float LaneWidth = 0.3f;
    private const float WallGap = 0.45f;

    /// <summary>The steps in which the floor along the way is looked at, in tiles.</summary>
    private const float Step = 0.25f;

    /// <summary>A flight shorter than this just puts them down where they are.</summary>
    private const float Shortest = 0.3f;

    /// <summary>Throws waiting for the blow that starts them to finish.</summary>
    private readonly List<(EntityUid Thrower, EntityUid Target, float Distance)> _waiting = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateComponent, WGMeleeLandedEvent>(OnLanded);
        SubscribeLocalEvent<WGThrownDownComponent, RejuvenateEvent>(OnRejuvenate);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_waiting.Count > 0)
        {
            foreach (var (thrower, target, distance) in _waiting.ToArray())
            {
                if (!TerminatingOrDeleted(thrower) && !TerminatingOrDeleted(target) && TryComp<WGOpenHandsComponent>(thrower, out var hands))
                    TryThrow((thrower, hands), target, distance);
            }

            _waiting.Clear();
        }

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGThrownDownComponent>();
        while (query.MoveNext(out var uid, out var thrown))
        {
            if (thrown.From != null && (now >= thrown.Lands || !HasComp<ThrownItemComponent>(uid)))
                Land((uid, thrown));

            if (thrown.From == null && now >= thrown.Until)
                RemCompDeferred<WGThrownDownComponent>(uid);
        }
    }

    private void OnLanded(Entity<MobStateComponent> ent, ref WGMeleeLandedEvent args)
    {
        // Bare hands only: the mode comes with the fists, so the weapon is the thrower.
        if (args.ThrowDistance > 0f && args.Weapon == args.Attacker && CanThrow(args.Attacker, ent))
            _waiting.Add((args.Attacker, ent.Owner, args.ThrowDistance));
    }

    /// <summary>Whether someone's empty hands can throw this body now: it is open or in their grip, and wasn't thrown just now.</summary>
    public bool CanThrow(EntityUid thrower, EntityUid target)
    {
        if (!TryComp<WGOpenHandsComponent>(thrower, out var hands) || !_open.HasEmptyHands(thrower))
            return false;

        if (!_melee.IsExposed(target) && CompOrNull<PullerComponent>(thrower)?.Pulling != target)
            return false;

        if (TryComp<WGThrownDownComponent>(target, out var thrown) && _timing.CurTime < thrown.Until)
            return false;

        return !Transform(target).Anchored && !(TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled)
               && !_gravity.IsWeightless(target) && !_gravity.IsWeightless(thrower)
               && TryComp<PhysicsComponent>(thrower, out var own) && TryComp<PhysicsComponent>(target, out var body)
               && body.BodyType is BodyType.Dynamic or BodyType.KinematicController && body.Mass <= own.Mass * hands.MaxMass;
    }

    /// <summary>Throws someone away from the thrower, as far as there is room.</summary>
    public bool TryThrow(Entity<WGOpenHandsComponent> ent, EntityUid target, float distance)
    {
        if (!CanThrow(ent, target))
            return false;

        var here = _transform.GetMapCoordinates(target);
        var way = here.Position - _transform.GetWorldPosition(ent);
        if (way.LengthSquared() < 0.0001f)
            way = _transform.GetWorldRotation(ent).ToWorldVec();

        way = Vector2.Normalize(way);
        var length = Room(target, here, way, distance, out var wall);

        if (TryComp<PullableComponent>(target, out var pullable) && pullable.Puller != null)
            _pulling.TryStopPull(target, pullable);

        var now = _timing.CurTime;
        var thrown = EnsureComp<WGThrownDownComponent>(target);
        thrown.Until = now + ent.Comp.Mercy;
        thrown.Thrower = ent;
        thrown.WallDamage = wall && !_ring.AreOpponents(ent, target) ? ent.Comp.WallDamage : 0f;
        thrown.From = _transform.GetMoverCoordinates(target);
        thrown.Spot = _transform.ToCoordinates(thrown.From.Value.EntityId, new MapCoordinates(here.Position + way * length, here.MapId));
        thrown.Lands = now + TimeSpan.FromSeconds(length / ent.Comp.Speed + 0.1f);

        // On their back, but no longer open: they can guard from the floor.
        _stun.TryKnockdown(target, ent.Comp.DownTime, true);
        _melee.EndExposure(target);
        _popup.PopupEntity(Loc.GetString("wg-oni-throw", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(target, EntityManager))),
            target, PopupType.MediumCaution);
        _adminLog.Add(LogType.Throw, LogImpact.Low, $"{ToPrettyString(ent.Owner):player} threw {ToPrettyString(target):target} with their hands");

        if (length < Shortest)
        {
            thrown.Spot = thrown.From.Value;
            Land((target, thrown));
            return true;
        }

        _throwing.TryThrow(target, way * length, ent.Comp.Speed, ent, pushbackRatio: 0f, recoil: false, doSpin: false);
        return true;
    }

    /// <summary>
    /// How far a body can fly from here before something solid, a drop or a burning floor, and whether it was something
    /// solid that stops it.
    /// </summary>
    private float Room(EntityUid target, MapCoordinates from, Vector2 way, float distance, out bool wall)
    {
        wall = false;
        var room = distance;
        var side = new Vector2(-way.Y, way.X) * LaneWidth;
        foreach (var offset in new[] { Vector2.Zero, side, -side })
        {
            var ray = new CollisionRay(from.Position + offset, way, (int) CollisionGroup.MobMask);
            // Asked for one hit, the engine gives the first it comes across, not the nearest. So all of them are looked at.
            foreach (var hit in _physics.IntersectRay(from.MapId, ray, distance + WallGap, target, returnOnFirstHit: false))
            {
                var free = MathF.Max(0f, hit.Distance - WallGap);
                if (free >= room)
                    continue;

                room = free;
                wall = true;
            }
        }

        if (Transform(target).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var tiles))
            return room;

        for (var at = Step; at < room + Step; at += Step)
        {
            var reach = MathF.Min(at, room);
            if (IsFloor((grid, tiles), new MapCoordinates(from.Position + way * reach, from.MapId)))
                continue;

            wall = false;
            return MathF.Max(0f, reach - Step - WallGap);
        }

        return room;
    }

    /// <summary>Whether a spot is floor to land on: a tile that isn't open to space, with no chasm and nothing that burns.</summary>
    private bool IsFloor(Entity<MapGridComponent> grid, MapCoordinates spot)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, spot.Position, out var tile) || tile.Tile.IsEmpty || _turf.IsSpace(tile))
            return false;

        foreach (var uid in _map.GetAnchoredEntities(grid, tile.GridIndices))
        {
            if (HasComp<ChasmComponent>(uid) || HasComp<TileEntityEffectComponent>(uid))
                return false;
        }

        return true;
    }

    /// <summary>Ends a flight: whoever slid past their spot is put back on it, and a wall hurts.</summary>
    private void Land(Entity<WGThrownDownComponent> ent)
    {
        if (ent.Comp.From is not { } from)
            return;

        ent.Comp.From = null;
        if (TerminatingOrDeleted(ent) || !ent.Comp.Spot.IsValid(EntityManager))
            return;

        var spot = _transform.ToMapCoordinates(ent.Comp.Spot);
        var start = _transform.ToMapCoordinates(from);
        var here = _transform.GetMapCoordinates(ent);
        _physics.SetLinearVelocity(ent, Vector2.Zero);
        // Only ever back to a spot whose way was clear, and never forward past whoever they ran into.
        if (here.MapId == spot.MapId && (here.Position - start.Position).Length() > (spot.Position - start.Position).Length())
            _transform.SetCoordinates(ent, ent.Comp.Spot);

        if (ent.Comp.WallDamage <= 0f)
            return;

        var hurt = new DamageSpecifier(_proto.Index(Blunt), FixedPoint2.New(ent.Comp.WallDamage));
        _damage.TryChangeDamage(ent.Owner, hurt, origin: Exists(ent.Comp.Thrower) ? ent.Comp.Thrower : null);
        _popup.PopupEntity(Loc.GetString("wg-oni-throw-wall", ("target", Identity.Entity(ent, EntityManager))), ent, PopupType.MediumCaution);
    }

    private void OnRejuvenate(Entity<WGThrownDownComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Until = TimeSpan.Zero;
    }
}

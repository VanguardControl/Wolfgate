using System.Numerics;
using Content.Server.Afk;
using Content.Server.Destructible;
using Content.Server.Power.EntitySystems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Shuttles.Components;
using Content.Shared.Tag;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BoardingTube;

// Where a boarding tube may latch on, and to whom.
public sealed partial class WGBoardingTubeSystem
{
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    /// <summary>Distance between two points looked at along the gap, in tiles.</summary>
    private const float ProbeStep = 0.05f;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    private readonly HashSet<EntityUid> _alongside = new();
    private List<Entity<MapGridComponent>> _hit = new();

    /// <summary>A place on another hull to cut.</summary>
    private readonly record struct Spot(EntityUid Grid, EntityUid Wall, Vector2i Tile, Vector2i Outside, float Health);

    /// <summary>Why this ship can't latch on to anything now, or null.</summary>
    private string? OwnRefusal(EntityUid tube, EntityUid own)
    {
        if (!_enabled)
            return Loc.GetString("wg-boarding-tube-refuse-off");

        if (!this.IsPowered(tube, EntityManager))
            return Loc.GetString("wg-docking-tube-refuse-power");

        // A ship tied to a station would hold the other one to it.
        if (!_disruption.IsTackleable(own))
            return Loc.GetString("wg-boarding-tube-refuse-berthed");

        return TryComp<IFFComponent>(own, out var iff) && (iff.Flags & IFFFlags.Hide) != 0
            ? Loc.GetString("wg-boarding-tube-refuse-hidden")
            : null;
    }

    /// <summary>Why another ship can't be latched on to now, or null. Says whether that is for want of anyone awake aboard.</summary>
    private string? TargetRefusal(WGBoardingTubeComponent comp, EntityUid own, EntityUid target, out bool away)
    {
        away = false;
        if (!_disruption.IsTackleable(target))
            return Loc.GetString("wg-boarding-tube-refuse-protected");

        _alongside.Clear();
        _disruption.GetDockedShips(own, _alongside);
        if (_alongside.Contains(target))
            return Loc.GetString("wg-boarding-tube-refuse-docked");

        if (HasComp<ShipShieldedComponent>(target))
            return Loc.GetString("wg-boarding-tube-refuse-shields");

        if (TryComp<WGBoardingRestComponent>(target, out var rest))
        {
            var left = rest.Until - _timing.CurTime;
            if (left > TimeSpan.Zero)
                return Loc.GetString("wg-boarding-tube-refuse-rest", ("minutes", (int) Math.Ceiling(left.TotalMinutes)));

            RemComp<WGBoardingRestComponent>(target);
        }

        var others = EntityQueryEnumerator<WGBoardingTubeActiveComponent, WGBoardingTubeComponent>();
        while (others.MoveNext(out _, out _, out var other))
        {
            if (other.Target == target)
                return Loc.GetString("wg-boarding-tube-refuse-taken");
        }

        var speed = (_physics.GetMapLinearVelocity(own) - _physics.GetMapLinearVelocity(target)).Length();
        var spin = Math.Abs(MathHelper.RadiansToDegrees(_physics.GetMapAngularVelocity(own) - _physics.GetMapAngularVelocity(target)));
        if (speed > comp.MostSpeed || spin > comp.MostSpin)
            return Loc.GetString("wg-boarding-tube-refuse-moving");

        if (!NeedsCrew(target) || HasPlayer(target, own, true))
            return null;

        away = true;
        return Loc.GetString("wg-boarding-tube-refuse-away");
    }

    /// <summary>Whether a ship is somebody's own, and so is only boarded with somebody there. Wrecks and NPC ships aren't.</summary>
    private bool NeedsCrew(EntityUid ship)
    {
        return HasComp<ShipOwnershipComponent>(ship) || HasComp<ShuttleDeedComponent>(ship);
    }

    /// <summary>
    /// Whether a player who isn't one of the boarders is aboard a ship. To latch on, they have to be up and about; to go on
    /// cutting, connected is enough.
    /// </summary>
    private bool HasPlayer(EntityUid ship, EntityUid boarder, bool awake)
    {
        var from = Transform(boarder).GridUid ?? boarder;
        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } body || Transform(body).GridUid != ship
                || HasComp<GhostComponent>(body) || !HasComp<MobStateComponent>(body) || _access.CanManage(body, from))
                continue;

            if (awake && (!_mobs.IsAlive(body) || _afk.IsAfk(session)))
                continue;

            return true;
        }

        return false;
    }

    /// <summary>Finds the wall straight in front of the end of a passage. Returns why there is none to cut, or null.</summary>
    private string? FindSpot(WGBoardingTubeComponent comp, EntityUid own, EntityUid head, out Spot spot)
    {
        spot = default;
        var xform = Transform(head);
        var (at, turn) = _transform.GetWorldPositionRotation(xform);
        var way = turn.ToWorldVec();
        var face = at + way / 2f;
        for (var gap = ProbeStep; gap <= comp.Gap; gap += ProbeStep)
        {
            var point = face + way * gap;
            _hit.Clear();
            _maps.FindGridsIntersecting(xform.MapID, Box2.CenteredAround(point, new Vector2(0.02f, 0.02f)), ref _hit, approx: false, includeMap: false);
            foreach (var hull in _hit)
            {
                if (hull.Owner == own)
                    continue;

                // A hull counts as hit from a little way off.
                var local = Vector2.Transform(point, _transform.GetInvWorldMatrix(hull));
                var tile = new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y));
                if (!_maps.TryGetTile(hull.Comp, tile, out var floor) || floor.IsEmpty)
                    continue;

                return Inspect(comp, hull, tile, (-_transform.GetWorldRotation(hull)).RotateVec(-way), out spot);
            }
        }

        return Loc.GetString("wg-boarding-tube-refuse-nothing");
    }

    /// <summary>Looks at a tile of another hull that the end of a passage faces.</summary>
    private string? Inspect(WGBoardingTubeComponent comp, Entity<MapGridComponent> hull, Vector2i tile, Vector2 towards, out Spot spot)
    {
        spot = default;
        var outside = towards.ToWorldAngle().GetCardinalDir().ToIntVec();
        var skew = MathHelper.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector2.Dot(towards, outside), -1f, 1f)));
        if (skew > comp.Skew)
            return Loc.GetString("wg-boarding-tube-refuse-askew");

        var parts = FindWall(hull, tile, out var health, out var refusal);
        if (refusal != null)
            return refusal;

        if (parts.Count == 0)
            return Loc.GetString("wg-boarding-tube-refuse-no-wall");

        if (!_maps.TryGetTile(hull.Comp, tile - outside, out var behind) || behind.IsEmpty || IsWalled(hull, tile - outside))
            return Loc.GetString("wg-boarding-tube-refuse-thick");

        spot = new Spot(hull, parts[0], tile, outside, health);
        return null;
    }

    /// <summary>
    /// The wall or window on a tile with what else stands solid in it, such as a grille, or why it can't be cut. Doors are
    /// left alone, and so is what can't be destroyed.
    /// </summary>
    private List<EntityUid> FindWall(Entity<MapGridComponent> hull, Vector2i tile, out float health, out string? refusal)
    {
        var parts = new List<EntityUid>();
        health = 0f;
        refusal = null;
        var walled = false;
        foreach (var uid in _maps.GetAnchoredEntities(hull.Owner, hull.Comp, tile))
        {
            if (HasComp<DoorComponent>(uid))
            {
                refusal = Loc.GetString("wg-boarding-tube-refuse-door");
                return new List<EntityUid>();
            }

            if (!TryComp<PhysicsComponent>(uid, out var body) || body is not { CanCollide: true, Hard: true })
                continue;

            if (!_destructible.TryGetDestroyedAt(uid, out var destroyed) || destroyed == FixedPoint2.MaxValue)
            {
                refusal = Loc.GetString("wg-boarding-tube-refuse-hard");
                return new List<EntityUid>();
            }

            health += destroyed.Value.Float();
            if (_tags.HasTag(uid, WallTag) || _tags.HasTag(uid, WindowTag))
            {
                walled = true;
                parts.Insert(0, uid);
            }
            else
            {
                parts.Add(uid);
            }
        }

        return walled ? parts : new List<EntityUid>();
    }

    /// <summary>Whether something nobody gets past stands on a tile: a wall, a window or a machine, but not a door or a table.</summary>
    private bool IsWalled(Entity<MapGridComponent> hull, Vector2i tile)
    {
        foreach (var uid in _maps.GetAnchoredEntities(hull.Owner, hull.Comp, tile))
        {
            if (TryComp<PhysicsComponent>(uid, out var body) && body is { CanCollide: true, Hard: true }
                && (body.CollisionLayer & (int) (CollisionGroup.Impassable | CollisionGroup.LowImpassable)) != 0)
                return true;
        }

        return false;
    }
}

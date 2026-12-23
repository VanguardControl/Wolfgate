using System.Numerics;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Whitelist;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._WG.RaceResomi.FlutterHop;

/// <summary>
/// The flutter hop: two tiles the way the body faces, over furniture marked with <see cref="WGHopOverComponent"/> and
/// small gaps. The way is looked over before take-off and everything else stays solid in the air, so a hop reaches no
/// place that couldn't be walked or climbed to. It stays on the grid it began on. Predicted, and the server has the last
/// word on the landing.
/// </summary>
public sealed partial class WGFlutterHopSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBroadphaseSystem _broadphase = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    /// <summary>How closely the way is looked over, in tiles.</summary>
    private const float Step = 0.1f;

    /// <summary>Steps in a row that have to be free before a body can land on the last of them.</summary>
    private const int Footing = 2;

    /// <summary>How much of a body may brush along a wall without flying into it, in tiles.</summary>
    private const float Slack = 0.06f;

    /// <summary>How much shorter than planned a flight is when something moved into its way, in tiles.</summary>
    private const float Shortfall = 0.4f;

    private readonly HashSet<Entity<FixturesComponent>> _near = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFlutterHopComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGFlutterHopComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGFlutterHopComponent, WGFlutterHopActionEvent>(OnAction);
        SubscribeLocalEvent<WGHoppingComponent, PreventCollideEvent>(OnCollide);
        SubscribeLocalEvent<WGHoppingComponent, StopThrowEvent>(OnLanded);
        SubscribeLocalEvent<WGHoppingComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnMapInit(Entity<WGFlutterHopComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGFlutterHopComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGFlutterHopComponent> ent, ref WGFlutterHopActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryHop(ent);
    }

    /// <summary>Hops the way the body faces, or tells it why it can't.</summary>
    public bool TryHop(Entity<WGFlutterHopComponent> ent)
    {
        if (HasComp<ThrownItemComponent>(ent) || HasComp<WGHoppingComponent>(ent))
            return false;

        var refusal = WhyNot(ent);
        var plan = default(HopPlan);
        if (refusal == null)
        {
            plan = Survey(ent);
            refusal = plan.Refusal;
        }

        if (refusal != null)
        {
            _popup.PopupClient(Loc.GetString(refusal), ent, ent);
            return false;
        }

        _stamina.TakeStaminaDamage(ent, ent.Comp.Stamina, source: ent, visual: false,
            damageLimit: CompOrNull<StaminaComponent>(ent)?.CritThreshold - 1f);
        _audio.PlayPredicted(ent.Comp.Sound, ent, ent);

        var hop = EnsureComp<WGHoppingComponent>(ent);
        hop.Start = Transform(ent).Coordinates;
        hop.Grid = plan.Grid;
        hop.Distance = plan.Distance;
        hop.Clips = plan.Clips;
        Dirty(ent, hop);

        if (plan.Distance >= Step)
        {
            Refilter(ent);
            // A running start would carry it past the spot that was looked over.
            _physics.SetLinearVelocity(ent, Vector2.Zero);
            _throwing.TryThrow(ent, plan.Heading * plan.Distance, ent.Comp.Speed, pushbackRatio: 0f, recoil: false, playSound: false, doSpin: false);
        }

        if (!HasComp<ThrownItemComponent>(ent))
            Land((ent, hop));

        return true;
    }

    /// <summary>What keeps a body from hopping at all, or null.</summary>
    public string? WhyNot(Entity<WGFlutterHopComponent> ent)
    {
        if (!_mobState.IsAlive(ent) || !_blocker.CanConsciouslyPerformAction(ent) || HasComp<StunnedComponent>(ent))
            return "wg-resomi-hop-out";

        if (_standing.IsDown(ent) || HasComp<KnockedDownComponent>(ent))
            return "wg-resomi-hop-down";

        if (TryComp<CuffableComponent>(ent, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-resomi-hop-cuffed";

        if (TryComp<PullableComponent>(ent, out var pullable) && pullable.BeingPulled)
            return "wg-resomi-hop-grabbed";

        if (_buckle.IsBuckled(ent) || _containers.IsEntityInContainer(ent) || !_blocker.CanMove(ent))
            return "wg-resomi-hop-stuck";

        if (_gravity.IsWeightless(ent.Owner))
            return "wg-resomi-hop-weightless";

        // Someone carried, something dragged and a wielded weapon all fill a hand with a virtual item.
        foreach (var held in _hands.EnumerateHeld(ent))
        {
            if (HasComp<VirtualItemComponent>(held) || HasComp<WieldableComponent>(held))
                return "wg-resomi-hop-hands";
        }

        if (_inventory.TryGetSlotEntity(ent, "outerClothing", out var outer) && _whitelist.IsWhitelistPass(ent.Comp.Bulky, outer.Value))
            return "wg-resomi-hop-suit";

        return TryComp<StaminaComponent>(ent, out var stamina)
               && (stamina.Critical || _stamina.GetStaminaDamage(ent, stamina) + ent.Comp.Stamina >= stamina.CritThreshold)
            ? "wg-resomi-hop-winded"
            : null;
    }

    /// <summary>What lies ahead: how far to go, on which grid, and whether the end of it is a wall.</summary>
    private record struct HopPlan(EntityUid Grid, Vector2 Heading, float Distance, bool Clips, string? Refusal);

    private enum Ground : byte
    {
        Clear,
        Low,
        Solid,
    }

    /// <summary>
    /// Looks along the way for the farthest spot to land on. The first solid thing ends it, and so does another grid. Low
    /// furniture and missing floor can be crossed but not landed on.
    /// </summary>
    private HopPlan Survey(Entity<WGFlutterHopComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp)
            || !TryComp<PhysicsComponent>(ent, out var body) || !TryComp<FixturesComponent>(ent, out var fixtures))
            return new HopPlan(default, default, 0f, false, "wg-resomi-hop-nowhere");

        var from = _transform.GetMapCoordinates(ent, xform);
        var heading = _transform.GetWorldRotation(xform).ToWorldVec();
        var best = 0f;
        var free = 0;
        var clips = false;
        var steps = (int) MathF.Round(ent.Comp.Distance / Step);
        for (var step = 1; step <= steps; step++)
        {
            var spot = new MapCoordinates(from.Position + heading * (step * Step), from.MapId);
            if (_map.TryFindGridAt(spot, out var other, out _) && other != grid)
                break;

            var ground = Look(ent, body, fixtures, spot);
            if (ground == Ground.Solid)
            {
                clips = true;
                break;
            }

            if (ground == Ground.Low || !HasFloor((grid, gridComp), spot))
            {
                free = 0;
                continue;
            }

            if (++free >= Footing)
                best = step * Step;
        }

        return new HopPlan(grid, heading, best, clips, clips || best >= ent.Comp.MinDistance ? null : "wg-resomi-hop-nowhere");
    }

    private bool HasFloor(Entity<MapGridComponent> grid, MapCoordinates spot)
    {
        return _map.TryGetTileRef(grid, grid.Comp, spot.Position, out var tile) && !tile.Tile.IsEmpty;
    }

    /// <summary>The worst thing a body would touch at a spot.</summary>
    private Ground Look(EntityUid uid, PhysicsComponent body, FixturesComponent fixtures, MapCoordinates spot)
    {
        var radius = 0f;
        var mask = 0;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            // Without a mask it is only there to be shot at, and may be wider than the body moves in.
            if (!fixture.Hard || fixture.CollisionMask == 0)
                continue;

            radius = MathF.Max(radius, fixture.Shape.Radius);
            mask |= fixture.CollisionMask;
        }

        // A climb takes these off the body for as long as it lasts.
        mask |= (int) CollisionGroup.MobMask;

        _near.Clear();
        _lookup.GetEntitiesInRange(spot, MathF.Max(radius - Slack, Slack), _near, LookupFlags.Dynamic | LookupFlags.Static);
        var worst = Ground.Clear;
        foreach (var other in _near)
        {
            if (other.Owner == uid || !TryComp<PhysicsComponent>(other, out var otherBody) || !otherBody.CanCollide
                || otherBody.BodyType == BodyType.KinematicController || !Blocks(other, mask, body.CollisionLayer))
                continue;

            if (!HasComp<WGHopOverComponent>(other))
                return Ground.Solid;

            worst = Ground.Low;
        }

        return worst;
    }

    private static bool Blocks(FixturesComponent other, int mask, int layer)
    {
        foreach (var fixture in other.Fixtures.Values)
        {
            if (fixture.Hard && ((fixture.CollisionLayer & mask) != 0 || (fixture.CollisionMask & layer) != 0))
                return true;
        }

        return false;
    }

    /// <summary>Only low furniture lets a hopping body by. A climb keeps feeling the table it is on, through a fixture that isn't hard.</summary>
    private void OnCollide(Entity<WGHoppingComponent> ent, ref PreventCollideEvent args)
    {
        if (args.OurFixture.Hard && HasComp<WGHopOverComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnState(Entity<WGHoppingComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Refilter(ent);
    }

    private void OnLanded(Entity<WGHoppingComponent> ent, ref StopThrowEvent args)
    {
        Land(ent);
    }

    /// <summary>Makes everything solid again, slows the body to a run, and trips it if it flew into something.</summary>
    private void Land(Entity<WGHoppingComponent> ent)
    {
        var hop = ent.Comp;
        var clips = hop.Clips;
        RemComp<WGHoppingComponent>(ent);
        Refilter(ent);

        if (!TryComp<WGFlutterHopComponent>(ent, out var wings) || !TryComp<PhysicsComponent>(ent, out var body))
            return;

        var speed = body.LinearVelocity.Length();
        if (clips)
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
        else if (speed > wings.LandingSpeed)
            _physics.SetLinearVelocity(ent, body.LinearVelocity * (wings.LandingSpeed / speed), body: body);

        if (_net.IsClient)
            return;

        // Something can close, roll or be built in the way of a body in the air.
        if (!clips && _transform.IsValid(hop.Start)
            && hop.Start.TryDistance(EntityManager, _transform, Transform(ent).Coordinates, out var flown) && flown < hop.Distance - Shortfall)
            clips = true;

        if (!CanStay(ent, body, hop.Grid) && _transform.IsValid(hop.Start))
            _transform.SetCoordinates(ent, hop.Start);

        if (!clips)
            return;

        _stun.TryKnockdown(ent, wings.TumbleTime, true);
        _popup.PopupEntity(Loc.GetString("wg-resomi-hop-clip"), ent, ent, PopupType.MediumCaution);
    }

    private bool CanStay(EntityUid uid, PhysicsComponent body, EntityUid grid)
    {
        var spot = _transform.GetMapCoordinates(uid);
        return TryComp<MapGridComponent>(grid, out var gridComp) && HasFloor((grid, gridComp), spot)
               && TryComp<FixturesComponent>(uid, out var fixtures) && Look(uid, body, fixtures, spot) == Ground.Clear;
    }

    /// <summary>Has the physics ask again what this body collides with.</summary>
    private void Refilter(EntityUid uid)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide || !TryComp<FixturesComponent>(uid, out var fixtures))
            return;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            _broadphase.Refilter(uid, fixture);
        }
    }
}

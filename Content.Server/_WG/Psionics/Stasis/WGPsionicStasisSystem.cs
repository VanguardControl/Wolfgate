using System.Numerics;
using Content.Server._WG.Weapons.Projectiles;
using Content.Server.Body.Systems;
using Content.Server.Damage.Components;
using Content.Server.Projectiles;
using Content.Shared._RMC14.Weapons.Ranged.Prediction;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Explosion;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Hitscan.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using PhysicsTransform = Robust.Shared.Physics.Transform;

namespace Content.Server._WG.Psionics.Stasis;

/// <summary>
/// Stasis on the server: catches rounds and thrown things as they cross into a field, once a tick before the
/// projectile sweep moves them, holds them still, soaks the Barrier, and lets go or throws back when a field ends.
/// </summary>
public sealed partial class WGPsionicStasisSystem : SharedWGPsionicStasisSystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedProjectileSystem _projectile = default!;
    [Dependency] private ThrownItemSystem _thrown = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    /// <summary>The power whose action shows Barrier's toggled look.</summary>
    private const string BarrierPower = "WGPsionicBarrier";

    /// <summary>How long a dropped round lies on the floor.</summary>
    private const float DropSeconds = 3f;

    private readonly List<WGPsionicStasisField> _fields = new();
    private readonly List<(EntityUid Uid, WGPsionicStasisField Field, MapCoordinates At, Vector2 Velocity)> _entering = new();
    private readonly List<EntityUid> _ending = new();
    private GameTick _lastTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(OnBeforeSolve, before: new[] { typeof(ProjectileSystem) });
        SubscribeLocalEvent<WGPsionicBarrierComponent, BeforeExplodeEvent>(OnBarrierBlast);
        SubscribeLocalEvent<WGPsionicBarrierComponent, ComponentShutdown>(OnBarrierShutdown);
    }

    /// <summary>Catch: for a while, the next shot or beam at the psion stops short of them.</summary>
    public void Catch(EntityUid psion, Color colour, TimeSpan time, TimeSpan hang, float radius)
    {
        var comp = EnsureComp<WGPsionicCatchComponent>(psion);
        comp.Until = Timing.CurTime + time;
        comp.Hang = hang;
        comp.Radius = radius;
        comp.Colour = colour;
        Dirty(psion, comp);
    }

    /// <summary>Raises a Barrier round the psion, or renews one.</summary>
    public void RaiseBarrier(EntityUid psion, Color colour, TimeSpan time, float amount, float radius, float explosionFactor = 4f)
    {
        var comp = EnsureComp<WGPsionicBarrierComponent>(psion);
        comp.Until = Timing.CurTime + time;
        comp.Amount = amount;
        comp.Max = Math.Max(amount, 1f);
        comp.Radius = radius;
        comp.Colour = colour;
        comp.ExplosionFactor = explosionFactor;
        comp.Braced = false;
        comp.PastLimit = false;
        Dirty(psion, comp);
        SetBarrierToggled(psion, true);
    }

    /// <summary>Not Yet: the psion's Barrier will take one more hit after the one that should break it. False without one.</summary>
    public bool Brace(EntityUid psion)
    {
        if (!TryComp<WGPsionicBarrierComponent>(psion, out var barrier) || barrier.Braced || barrier.PastLimit)
            return false;

        barrier.Braced = true;
        return true;
    }

    /// <summary>Holds someone or something still. On the dying it also slows their blood and decline.</summary>
    public void Hold(EntityUid target, Color colour, TimeSpan time, EntityUid? psion, bool dying = false, float metabolism = 1f)
    {
        var comp = EnsureComp<WGPsionicHeldComponent>(target);
        comp.Until = Timing.CurTime + time;
        comp.Colour = colour;
        comp.Psion = psion;
        if (dying && !comp.Dying && metabolism > 1f)
        {
            comp.Metabolism = metabolism;
            var ev = new ApplyMetabolicMultiplierEvent(target, metabolism, true);
            RaiseLocalEvent(target, ref ev);
        }

        comp.Dying |= dying;
        Dirty(target, comp);
        if (TryComp<PhysicsComponent>(target, out var body))
            _physics.SetLinearVelocity(target, Vector2.Zero, body: body);

        _popup.PopupEntity(Loc.GetString(dying ? "wg-psionics-stasis-held-dying" : "wg-psionics-stasis-held"), target, target, PopupType.MediumCaution);
    }

    /// <summary>Whether someone is dying in the sense Hold cares for: critical, not yet dead.</summary>
    public bool IsDying(EntityUid uid)
    {
        return _mobState.IsCritical(uid);
    }

    /// <summary>Raises a Stop dome at the psion's feet. Any dome of theirs already up ends first.</summary>
    public EntityUid RaiseStop(EntityUid psion, EntProtoId field, TimeSpan time, float radius, Color colour)
    {
        if (DomeOf(psion) is { } old)
            EndDome(old, false);

        var uid = Spawn(field, Xforms.GetMapCoordinates(psion));
        var comp = EnsureComp<WGPsionicStopFieldComponent>(uid);
        comp.Start = Timing.CurTime;
        comp.Until = Timing.CurTime + time;
        comp.Radius = radius;
        comp.Colour = colour;
        comp.Psion = psion;
        Dirty(uid, comp);
        return uid;
    }

    /// <summary>The psion's Stop dome, if one is up.</summary>
    public Entity<WGPsionicStopFieldComponent>? DomeOf(EntityUid psion)
    {
        var query = EntityQueryEnumerator<WGPsionicStopFieldComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Psion == psion && !TerminatingOrDeleted(uid))
                return (uid, comp);
        }

        return null;
    }

    /// <summary>Return: ends the psion's dome and sends every round it held back the way it came, theirs now.</summary>
    public bool Return(EntityUid psion)
    {
        if (DomeOf(psion) is not { } dome)
            return false;

        EndDome(dome, true);
        return true;
    }

    /// <summary>Ends a dome. Its rounds fall, or with <paramref name="back"/> fly back at those who fired them.</summary>
    public void EndDome(Entity<WGPsionicStopFieldComponent> dome, bool back)
    {
        _ending.Clear();
        var query = EntityQueryEnumerator<WGPsionicCaughtComponent>();
        while (query.MoveNext(out var uid, out var caught))
        {
            if (caught.Field == dome.Owner)
                _ending.Add(uid);
        }

        foreach (var uid in _ending)
        {
            var caught = Comp<WGPsionicCaughtComponent>(uid);
            if (back && HasComp<ProjectileComponent>(uid))
                Throw(uid, -caught.Velocity, dome.Comp.Psion);
            else
                Drop(uid);
        }

        _ending.Clear();
        _psionics.Shimmer(Transform(dome).Coordinates, dome.Comp.Colour, dome.Comp.Radius, 0.8f);
        QueueDel(dome);
    }

    /// <summary>Lets a held round or thrown thing go at a velocity, optionally as someone else's shot.</summary>
    public void Throw(EntityUid uid, Vector2 velocity, EntityUid? shooter)
    {
        Release(uid);
        if (!TryComp<PhysicsComponent>(uid, out var body))
            return;

        var xform = Transform(uid);
        if (TryComp<ProjectileComponent>(uid, out var projectile))
        {
            projectile.ProjectileSpent = false;
            // The round is theirs now: it no longer passes through the one who fired it, or that one's gun.
            if (shooter is { } by)
            {
                projectile.Weapon = by;
                _projectile.SetShooter(uid, projectile, by);
            }

            if (velocity.LengthSquared() > 1e-4f)
                Xforms.SetWorldRotation(uid, velocity.ToWorldAngle() + projectile.Angle);
        }

        var parent = TryComp<PhysicsComponent>(xform.ParentUid, out var parentBody)
            ? _physics.GetMapLinearVelocity(xform.ParentUid, parentBody)
            : Vector2.Zero;
        _physics.SetLinearVelocity(uid, velocity - parent, body: body);
    }

    /// <summary>Lets a held round fall spent, or a frozen thrown thing land.</summary>
    public void Drop(EntityUid uid)
    {
        Release(uid);
        TryComp<PhysicsComponent>(uid, out var body);
        if (body != null)
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

        if (TryComp<ProjectileComponent>(uid, out var projectile))
        {
            projectile.ProjectileSpent = true;
            if (body != null)
                _physics.SetCanCollide(uid, false, body: body);

            EnsureComp<TimedDespawnComponent>(uid).Lifetime = DropSeconds;
        }
        else if (TryComp<ThrownItemComponent>(uid, out var thrown))
        {
            _thrown.StopThrow(uid, thrown);
        }
    }

    /// <summary>Takes the hold off a caught thing, and gives a round back its own way of ending.</summary>
    private void Release(EntityUid uid)
    {
        if (!TryComp<WGPsionicCaughtComponent>(uid, out var caught))
            return;

        if (TryComp<ProjectileComponent>(uid, out var projectile))
            projectile.NoDamageDelete = caught.NoDamageDelete;

        RemComp<WGPsionicCaughtComponent>(uid);
    }

    private void OnBeforeSolve(ref PhysicsUpdateBeforeSolveEvent args)
    {
        if (Timing.CurTick == _lastTick)
            return;

        _lastTick = Timing.CurTick;
        var now = Timing.CurTime;
        ExpireFields(now);
        HoldStill(now);
        CollectFields(_fields);
        if (_fields.Count == 0)
            return;

        var dt = (float) Timing.TickPeriod.TotalSeconds;
        SweepRounds(dt);
        SweepThrown(dt);
    }

    private void ExpireFields(TimeSpan now)
    {
        _ending.Clear();
        var catches = EntityQueryEnumerator<WGPsionicCatchComponent>();
        while (catches.MoveNext(out var uid, out var comp))
        {
            if (comp.Until <= now)
                _ending.Add(uid);
        }

        foreach (var uid in _ending)
        {
            RemComp<WGPsionicCatchComponent>(uid);
        }

        _ending.Clear();
        var barriers = EntityQueryEnumerator<WGPsionicBarrierComponent>();
        while (barriers.MoveNext(out var uid, out var comp))
        {
            if (comp.Until <= now)
                _ending.Add(uid);
        }

        foreach (var uid in _ending)
        {
            RemComp<WGPsionicBarrierComponent>(uid);
        }

        _ending.Clear();
        var held = EntityQueryEnumerator<WGPsionicHeldComponent>();
        while (held.MoveNext(out var uid, out var comp))
        {
            if (comp.Until <= now)
                _ending.Add(uid);
        }

        foreach (var uid in _ending)
        {
            RemComp<WGPsionicHeldComponent>(uid);
        }

        _ending.Clear();
        var domes = EntityQueryEnumerator<WGPsionicStopFieldComponent>();
        while (domes.MoveNext(out var uid, out var comp))
        {
            if (comp.Until <= now && !TerminatingOrDeleted(uid))
                _ending.Add(uid);
        }

        foreach (var uid in _ending.ToArray())
        {
            EndDome((uid, Comp<WGPsionicStopFieldComponent>(uid)), false);
        }

        _ending.Clear();
    }

    /// <summary>Keeps caught things and held bodies still, and lets caught things go when their time is up.</summary>
    private void HoldStill(TimeSpan now)
    {
        _ending.Clear();
        var caught = EntityQueryEnumerator<WGPsionicCaughtComponent, PhysicsComponent>();
        while (caught.MoveNext(out var uid, out var comp, out var body))
        {
            if (comp.Release <= now)
            {
                _ending.Add(uid);
                continue;
            }

            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            _physics.SetAngularVelocity(uid, 0f, body: body);
            if (TryComp<TimedDespawnComponent>(uid, out var despawn))
                despawn.Lifetime = Math.Max(despawn.Lifetime, (float) (comp.Release - now).TotalSeconds + 1f);
        }

        foreach (var uid in _ending)
        {
            Drop(uid);
        }

        _ending.Clear();
        var held = EntityQueryEnumerator<WGPsionicHeldComponent, PhysicsComponent>();
        while (held.MoveNext(out var uid, out _, out var body))
        {
            if (body.LinearVelocity != Vector2.Zero)
                _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
        }
    }

    private void SweepRounds(float dt)
    {
        _entering.Clear();
        var query = EntityQueryEnumerator<ProjectileComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var projectile, out var body, out var xform))
        {
            if (projectile.ProjectileSpent || projectile is { Weapon: null, OnlyCollideWhenShot: true } ||
                HasComp<WGPsionicCaughtComponent>(uid) || _container.IsEntityInContainer(uid))
                continue;

            var velocity = projectile.RaycastResetVelocity ?? _physics.GetMapLinearVelocity(uid, body, xform);
            if (velocity.LengthSquared() < 0.01f)
                continue;

            var at = Xforms.GetMapCoordinates(uid, xform);
            if (FirstField(at, velocity, dt, projectile.Shooter, false, Reach(uid, xform, velocity)) is { } hit)
                _entering.Add((uid, hit.Field, hit.At, velocity));
        }

        foreach (var (uid, field, at, velocity) in _entering)
        {
            if (!TerminatingOrDeleted(uid) && TryComp<ProjectileComponent>(uid, out var projectile))
                RoundEntered(field, uid, projectile, at, velocity);
        }

        _entering.Clear();
    }

    private void SweepThrown(float dt)
    {
        _entering.Clear();
        var query = EntityQueryEnumerator<ThrownItemComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var thrown, out var body, out var xform))
        {
            if (HasComp<ProjectileComponent>(uid) || HasComp<WGPsionicCaughtComponent>(uid) ||
                _container.IsEntityInContainer(uid))
                continue;

            var velocity = _physics.GetMapLinearVelocity(uid, body, xform);
            if (velocity.LengthSquared() < 0.01f)
                continue;

            if (FirstField(Xforms.GetMapCoordinates(uid, xform), velocity, dt, thrown.Thrower, true) is { } hit)
                _entering.Add((uid, hit.Field, hit.At, velocity));
        }

        foreach (var (uid, field, at, velocity) in _entering)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (field.Kind == WGPsionicStasisFieldKind.Stop)
            {
                Seize(uid, at, field, velocity);
                continue;
            }

            var cost = TryComp<DamageOtherOnHitComponent>(uid, out var other) ? new DamageSpecifier(other.Damage).GetTotal().Float() : 0f;
            if (TryComp<WGPsionicBarrierComponent>(field.Uid, out var barrier))
                Soak((field.Uid, barrier), cost > 0f ? cost : barrier.ThrownCost, at);

            Drop(uid);
        }

        _entering.Clear();
    }

    /// <summary>How far ahead of its own middle a round's fixture reaches along its flight.</summary>
    private float Reach(EntityUid uid, TransformComponent xform, Vector2 velocity)
    {
        if (!TryComp<FixturesComponent>(uid, out var fixtures) ||
            !fixtures.Fixtures.TryGetValue(SharedProjectileSystem.ProjectileFixture, out var fixture))
            return 0f;

        var ahead = (-Xforms.GetWorldRotation(xform)).RotateVec(Vector2.Normalize(velocity));
        var box = fixture.Shape.ComputeAABB(PhysicsTransform.Empty, 0);
        return MathF.Max(0f, MathF.Max(ahead.X * box.Left, ahead.X * box.Right) + MathF.Max(ahead.Y * box.Bottom, ahead.Y * box.Top));
    }

    /// <summary>
    /// The first field a thing moving at this velocity crosses into this tick, and where. Something that reaches ahead
    /// of its own middle is taken that much sooner, before it can touch the body inside.
    /// </summary>
    private (WGPsionicStasisField Field, MapCoordinates At)? FirstField(MapCoordinates from, Vector2 velocity, float dt,
        EntityUid? source, bool thrown, float reach = 0f)
    {
        (WGPsionicStasisField, MapCoordinates)? first = null;
        var soonest = float.MaxValue;
        foreach (var field in _fields)
        {
            if (field.Centre.MapId != from.MapId || source != null && field.Owner == source)
                continue;

            if (thrown && field.Kind is not (WGPsionicStasisFieldKind.Barrier or WGPsionicStasisFieldKind.Stop))
                continue;

            var relative = velocity - _physics.GetMapLinearVelocity(field.Uid);
            var speed = relative.Length();
            if (speed < 1e-3f)
                continue;

            float time;
            if (Entry(from.Position, relative / speed, field.Centre.Position, field.Radius) is { } distance)
            {
                if (distance - reach > speed * dt)
                    continue;

                time = distance / speed;
            }
            else if (field.Personal && (from.Position - field.Centre.Position).Length() <= field.Radius &&
                     Vector2.Dot(relative, field.Centre.Position - from.Position) > 0f)
            {
                time = 0f;
            }
            else
            {
                continue;
            }

            if (time >= soonest)
                continue;

            soonest = time;
            first = (field, from.Offset(velocity * time));
        }

        return first;
    }

    private void RoundEntered(WGPsionicStasisField field, EntityUid round, ProjectileComponent projectile, MapCoordinates at, Vector2 velocity)
    {
        switch (field.Kind)
        {
            case WGPsionicStasisFieldKind.Catch when TryComp<WGPsionicCatchComponent>(field.Uid, out var catcher):
                Seize(round, at, field, velocity, Timing.CurTime + catcher.Hang);
                _psionics.Shimmer(Xforms.ToCoordinates(at), field.Colour, 0.3f, 0.5f);
                RemComp<WGPsionicCatchComponent>(field.Uid);
                break;
            case WGPsionicStasisFieldKind.Held when TryComp<WGPsionicHeldComponent>(field.Uid, out var held):
                Seize(round, at, field, velocity, held.Until);
                break;
            case WGPsionicStasisFieldKind.Stop:
                Seize(round, at, field, velocity);
                break;
            case WGPsionicStasisFieldKind.Barrier when TryComp<WGPsionicBarrierComponent>(field.Uid, out var barrier):
                Soak((field.Uid, barrier), projectile.Damage.GetTotal().Float(), at);
                RemComp<PredictedProjectileServerComponent>(round);
                QueueDel(round);
                break;
        }
    }

    /// <summary>Stops a round or thrown thing in the air where it crossed into a field.</summary>
    private void Seize(EntityUid uid, MapCoordinates at, WGPsionicStasisField field, Vector2 velocity, TimeSpan? release = null)
    {
        var dome = field.Kind == WGPsionicStasisFieldKind.Stop ? CompOrNull<WGPsionicStopFieldComponent>(field.Uid) : null;
        var caught = EnsureComp<WGPsionicCaughtComponent>(uid);
        caught.Colour = field.Colour;
        caught.Velocity = velocity;
        caught.Field = dome != null ? field.Uid : null;
        caught.Release = release ?? dome?.Until ?? Timing.CurTime + TimeSpan.FromSeconds(2);
        Dirty(uid, caught);

        if (TryComp<ProjectileComponent>(uid, out var projectile))
        {
            projectile.RaycastResetVelocity = null;
            // A hit that does no damage would delete it: one the shooter reports, or a touch that came before the field.
            caught.NoDamageDelete = projectile.NoDamageDelete;
            projectile.NoDamageDelete = false;
        }

        // The shooter's client hides this round and flies its own copy; letting go of the prediction drops the copy
        // and shows everyone the real round, hanging where it stopped.
        RemComp<WGSweepHoldComponent>(uid);
        RemComp<PredictedProjectileServerComponent>(uid);

        Xforms.SetMapCoordinates(uid, at);
        if (TryComp<PhysicsComponent>(uid, out var body))
        {
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            _physics.SetAngularVelocity(uid, 0f, body: body);
        }
    }

    /// <summary>Takes damage off a Barrier where it was struck, and shatters it when nothing is left.</summary>
    public void Soak(Entity<WGPsionicBarrierComponent> barrier, float damage, MapCoordinates at)
    {
        var comp = barrier.Comp;
        comp.Amount -= Math.Max(damage, 0f);
        _psionics.Shimmer(Xforms.ToCoordinates(at), comp.Colour, 0.35f, 0.4f);
        if (comp.Amount > 0f)
        {
            Dirty(barrier);
            return;
        }

        if (comp.Braced && TryComp<WGPsionComponent>(barrier, out var psion))
        {
            // Whatever comes next breaks it, however small. It never outlasts the time the Barrier had.
            comp.Braced = false;
            comp.PastLimit = true;
            comp.Amount = Math.Min(1f, comp.Max);
            Dirty(barrier);
            _psionics.Shimmer(Transform(barrier).Coordinates, comp.Colour, comp.Radius * 1.4f, 0.5f);
            _psionics.Overreach((barrier, psion));
            return;
        }

        _psionics.Shimmer(Transform(barrier).Coordinates, comp.Colour, comp.Radius * 1.8f, 0.9f);
        _popup.PopupEntity(Loc.GetString("wg-psionics-stasis-barrier-breaks"), barrier, barrier, PopupType.MediumCaution);
        RemComp<WGPsionicBarrierComponent>(barrier);
    }

    protected override void BeamStopped(WGPsionicStasisField field, EntityUid hitscan, MapCoordinates at)
    {
        switch (field.Kind)
        {
            case WGPsionicStasisFieldKind.Barrier when TryComp<WGPsionicBarrierComponent>(field.Uid, out var barrier):
                var damage = TryComp<HitscanBasicDamageComponent>(hitscan, out var beam) ? beam.Damage.GetTotal().Float() : 0f;
                Soak((field.Uid, barrier), damage, at);
                break;
            case WGPsionicStasisFieldKind.Catch:
                _psionics.Shimmer(Xforms.ToCoordinates(at), field.Colour, 0.35f, 0.5f);
                RemComp<WGPsionicCatchComponent>(field.Uid);
                break;
            default:
                _psionics.Shimmer(Xforms.ToCoordinates(at), field.Colour, 0.3f, 0.4f);
                break;
        }
    }

    protected override void ShotArrived(WGPsionicStasisField field, EntityUid round, ProjectileComponent projectile)
    {
        var from = Xforms.GetMapCoordinates(round);
        var offset = from.Position - field.Centre.Position;
        var at = offset.LengthSquared() > 1e-4f
            ? new MapCoordinates(field.Centre.Position + Vector2.Normalize(offset) * field.Radius, field.Centre.MapId)
            : from;
        var velocity = projectile.RaycastResetVelocity ??
                       (TryComp<PhysicsComponent>(round, out var body) ? _physics.GetMapLinearVelocity(round, body) : Vector2.Zero);
        RoundEntered(field, round, projectile, at, velocity);
    }

    protected override void HeldEnded(Entity<WGPsionicHeldComponent> ent)
    {
        if (ent.Comp.Metabolism <= 1f || TerminatingOrDeleted(ent))
            return;

        var ev = new ApplyMetabolicMultiplierEvent(ent, ent.Comp.Metabolism, false);
        RaiseLocalEvent(ent, ref ev);
        ent.Comp.Metabolism = 0f;
    }

    /// <summary>A blast cracks the shell fast; the psion still takes it.</summary>
    private void OnBarrierBlast(Entity<WGPsionicBarrierComponent> ent, ref BeforeExplodeEvent args)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        Soak(ent, args.Damage.GetTotal().Float() * ent.Comp.ExplosionFactor, Xforms.GetMapCoordinates(ent));
    }

    private void OnBarrierShutdown(Entity<WGPsionicBarrierComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            SetBarrierToggled(ent, false);
    }

    private void SetBarrierToggled(EntityUid psion, bool on)
    {
        if (TryComp<WGPsionComponent>(psion, out var comp) && comp.Actions.TryGetValue(BarrierPower, out var action))
            _actions.SetToggled(action, on);
    }
}

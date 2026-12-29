using System.Numerics;
using Content.Shared._WG.ShipShields;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage;
using Content.Shared.Emoting;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Projectiles;
using Content.Shared.Speech;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Psionics.Stasis;

/// <summary>What kind of stillness a field is.</summary>
public enum WGPsionicStasisFieldKind : byte
{
    Catch,
    Barrier,
    Held,
    Stop,
}

/// <summary>One place where Stasis stops what crosses into it, as the frame sees it.</summary>
public readonly record struct WGPsionicStasisField(
    EntityUid Uid,
    WGPsionicStasisFieldKind Kind,
    MapCoordinates Centre,
    float Radius,
    EntityUid? Owner,
    Color Colour)
{
    /// <summary>A field worn by one body, which stops what comes at it even from point blank.</summary>
    public bool Personal => Kind != WGPsionicStasisFieldKind.Stop;
}

/// <summary>
/// Stasis on both sides: the fields beams are cut short on, so a predicted beam stops where the server's does, the
/// held body's frozen state, and caught rounds that can no longer hit.
/// </summary>
public abstract partial class SharedWGPsionicStasisSystem : EntitySystem
{
    [Dependency] protected IGameTiming Timing = default!;
    [Dependency] protected INetManager Net = default!;
    [Dependency] protected SharedTransformSystem Xforms = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;

    private readonly List<WGPsionicStasisField> _traceFields = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipShieldHitscanTraceEvent>(OnTrace, before: new[] { typeof(WGShipShieldHitscanSystem) });

        SubscribeLocalEvent<WGPsionicCatchComponent, ProjectileReflectAttemptEvent>(OnShotArrived);
        SubscribeLocalEvent<WGPsionicBarrierComponent, ProjectileReflectAttemptEvent>(OnShotArrived);
        SubscribeLocalEvent<WGPsionicHeldComponent, ProjectileReflectAttemptEvent>(OnShotArrived);
        SubscribeLocalEvent<WGPsionicCaughtComponent, ProjectileHitEvent>(OnCaughtHit);
        SubscribeLocalEvent<WGPsionicCaughtComponent, PreventCollideEvent>(OnCaughtCollide);

        SubscribeLocalEvent<WGPsionicHeldComponent, ComponentStartup>(OnHeldChanged);
        SubscribeLocalEvent<WGPsionicHeldComponent, ComponentShutdown>(OnHeldShutdown);
        SubscribeLocalEvent<WGPsionicHeldComponent, UpdateCanMoveEvent>(OnHeldMove);
        SubscribeLocalEvent<WGPsionicHeldComponent, BeforeDamageChangedEvent>(OnHeldDamage);
        SubscribeLocalEvent<WGPsionicHeldComponent, InteractionAttemptEvent>(OnHeldInteract);
        SubscribeLocalEvent<WGPsionicHeldComponent, GettingInteractedWithAttemptEvent>(OnHeldInteractedWith);
        SubscribeLocalEvent<WGPsionicHeldComponent, ChangeDirectionAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, StandAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, DownAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, UseAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, ThrowAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, DropAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, AttackAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, PickupAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, GettingPickedUpAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, IsEquippingAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, IsUnequippingAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, StartPullAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, BeingPulledAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, SpeakAttemptEvent>(Block);
        SubscribeLocalEvent<WGPsionicHeldComponent, EmoteAttemptEvent>(Block);
    }

    /// <summary>Whether someone or something is held still by Hold.</summary>
    public bool IsHeld(EntityUid uid)
    {
        return TryComp<WGPsionicHeldComponent>(uid, out var held) && held.Until > Timing.CurTime;
    }

    /// <summary>Whether a round or thrown thing hangs in the air, stopped by Stasis.</summary>
    public bool IsCaught(EntityUid uid)
    {
        return HasComp<WGPsionicCaughtComponent>(uid);
    }

    /// <summary>Every live field, on every map.</summary>
    public void CollectFields(List<WGPsionicStasisField> fields)
    {
        fields.Clear();
        var now = Timing.CurTime;
        var catches = EntityQueryEnumerator<WGPsionicCatchComponent, TransformComponent>();
        while (catches.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Until > now)
                fields.Add(new(uid, WGPsionicStasisFieldKind.Catch, Xforms.GetMapCoordinates(uid, xform), comp.Radius, uid, comp.Colour));
        }

        var barriers = EntityQueryEnumerator<WGPsionicBarrierComponent, TransformComponent>();
        while (barriers.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Until > now && comp.Amount > 0f)
                fields.Add(new(uid, WGPsionicStasisFieldKind.Barrier, Xforms.GetMapCoordinates(uid, xform), comp.Radius, uid, comp.Colour));
        }

        var held = EntityQueryEnumerator<WGPsionicHeldComponent, TransformComponent>();
        while (held.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Until > now)
                fields.Add(new(uid, WGPsionicStasisFieldKind.Held, Xforms.GetMapCoordinates(uid, xform), comp.Radius, uid, comp.Colour));
        }

        var domes = EntityQueryEnumerator<WGPsionicStopFieldComponent, TransformComponent>();
        while (domes.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Until > now)
                fields.Add(new(uid, WGPsionicStasisFieldKind.Stop, Xforms.GetMapCoordinates(uid, xform), comp.Radius, comp.Psion, comp.Colour));
        }
    }

    /// <summary>How far along a ray from outside a circle it enters it; null if it misses or starts inside.</summary>
    public static float? Entry(Vector2 origin, Vector2 direction, Vector2 centre, float radius)
    {
        var f = origin - centre;
        var c = Vector2.Dot(f, f) - radius * radius;
        if (c <= 0f)
            return null;

        var b = Vector2.Dot(f, direction);
        var disc = b * b - c;
        if (b >= 0f || disc < 0f)
            return null;

        return -b - MathF.Sqrt(disc);
    }

    /// <summary>Cuts a beam short where it meets a field, on both sides, as the ship shields do.</summary>
    private void OnTrace(ref WGShipShieldHitscanTraceEvent args)
    {
        var trace = args.Trace;
        if (trace.ShotDirection.LengthSquared() < 1e-6f)
            return;

        CollectFields(_traceFields);
        if (_traceFields.Count == 0)
            return;

        var origin = Xforms.ToMapCoordinates(trace.FromCoordinates);
        var direction = Vector2.Normalize(trace.ShotDirection);
        var shooter = trace.Shooter ?? trace.Gun;
        var best = trace.DistanceTried;
        WGPsionicStasisField? stopped = null;
        foreach (var field in _traceFields)
        {
            if (field.Centre.MapId != origin.MapId || field.Owner == shooter)
                continue;

            var entry = Entry(origin.Position, direction, field.Centre.Position, field.Radius);
            // Point blank inside a worn field: the shot still stops at the skin.
            if (entry == null && field.Personal && field.Owner is { } owner && trace.HitEntities.Contains(owner) &&
                (origin.Position - field.Centre.Position).Length() <= field.Radius)
                entry = 0f;

            if (entry is not { } distance || distance >= best)
                continue;

            best = distance;
            stopped = field;
        }

        if (stopped is not { } hit)
            return;

        trace.DistanceTried = best;
        if (args.HitDistances is not { } distances)
            trace.HitEntities.Clear();
        else
            trace.HitEntities.RemoveWhere(uid => !distances.TryGetValue(uid, out var d) || d >= best);

        trace.Canceled = Net.IsClient || trace.HitEntities.Count == 0;
        args.Trace = trace;
        if (!Net.IsClient && !args.ProbeOnly)
            BeamStopped(hit, args.Hitscan, new MapCoordinates(origin.Position + direction * best, origin.MapId));
    }

    /// <summary>A round reached a guarded body before the field caught it, such as a hit reported by the shooter.</summary>
    private void OnShotArrived<T>(Entity<T> ent, ref ProjectileReflectAttemptEvent args) where T : IComponent
    {
        var uid = ent.Owner;
        if (args.Cancelled || args.Component.Shooter == uid || HasComp<WGPsionicCaughtComponent>(args.ProjUid))
            return;

        CollectFields(_traceFields);
        foreach (var field in _traceFields)
        {
            if (field.Uid != uid || !field.Personal)
                continue;

            args.Cancelled = true;
            ShotArrived(field, args.ProjUid, args.Component);
            return;
        }
    }

    private void OnCaughtHit(Entity<WGPsionicCaughtComponent> ent, ref ProjectileHitEvent args)
    {
        args.Handled = true;
    }

    /// <summary>What hangs in the air touches nothing, or a rocket would go off on whoever brushed past it.</summary>
    private void OnCaughtCollide(Entity<WGPsionicCaughtComponent> ent, ref PreventCollideEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>A beam stopped on a field. Server only.</summary>
    protected virtual void BeamStopped(WGPsionicStasisField field, EntityUid hitscan, MapCoordinates at)
    {
    }

    /// <summary>A round that reached a guarded body: caught, soaked or, on a client, its predicted copy halted.</summary>
    protected abstract void ShotArrived(WGPsionicStasisField field, EntityUid round, ProjectileComponent projectile);

    private void OnHeldChanged<T>(Entity<WGPsionicHeldComponent> ent, ref T args)
    {
        _blocker.UpdateCanMove(ent);
    }

    private void OnHeldShutdown(Entity<WGPsionicHeldComponent> ent, ref ComponentShutdown args)
    {
        _blocker.UpdateCanMove(ent);
        HeldEnded(ent);
    }

    /// <summary>A hold ended or was taken off.</summary>
    protected virtual void HeldEnded(Entity<WGPsionicHeldComponent> ent)
    {
    }

    private void OnHeldMove(Entity<WGPsionicHeldComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    /// <summary>Nothing hurts the held. Healing still lands on the dying, so a medic can work.</summary>
    private void OnHeldDamage(Entity<WGPsionicHeldComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!ent.Comp.Dying || args.Damage.GetTotal() > 0)
            args.Cancelled = true;
    }

    private void OnHeldInteract(Entity<WGPsionicHeldComponent> ent, ref InteractionAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnHeldInteractedWith(Entity<WGPsionicHeldComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        if (!ent.Comp.Dying)
            args.Cancelled = true;
    }

    private void Block(EntityUid uid, WGPsionicHeldComponent comp, CancellableEntityEventArgs args)
    {
        args.Cancel();
    }
}

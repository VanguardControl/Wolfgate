using System.Diagnostics.CodeAnalysis;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.ShipShields;
using Content.Shared.Buckle.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Pulling.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceResomi.ShoulderSeat;

/// <summary>
/// What someone on a shoulder can't do, and who a shot at the pair hits. A shot aimed at the rider hits the rider, and
/// any other hits the carrier, so neither covers the other.
/// </summary>
public sealed partial class WGShoulderPerchRulesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan NoticeWait = TimeSpan.FromSeconds(3);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderPerchComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGShoulderPerchComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<WGShoulderPerchComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGShoulderPerchComponent, StartPullAttemptEvent>(OnPull);

        SubscribeLocalEvent<WGShoulderPerchComponent, PreventCollideEvent>(OnRiderCollide);
        SubscribeLocalEvent<WGShoulderRideComponent, PreventCollideEvent>(OnCarrierCollide);
        SubscribeLocalEvent<WGShipShieldHitscanTraceEvent>(OnBeam, after: new[] { typeof(WGShipShieldHitscanSystem) });
    }

    /// <summary>Whether someone sits on another's shoulder now, and whose.</summary>
    public bool IsPerched(EntityUid uid, [NotNullWhen(true)] out EntityUid? carrier)
    {
        carrier = CompOrNull<BuckleComponent>(uid)?.BuckledTo;
        return carrier != null && HasComp<WGShoulderPerchComponent>(uid) && HasComp<WGShoulderRideComponent>(carrier);
    }

    private void OnAttack(Entity<WGShoulderPerchComponent> ent, ref AttackAttemptEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private void OnShoot(Entity<WGShoulderPerchComponent> ent, ref ShotAttemptedEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private void OnThrow(Entity<WGShoulderPerchComponent> ent, ref ThrowAttemptEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private void OnPull(Entity<WGShoulderPerchComponent> ent, ref StartPullAttemptEvent args)
    {
        if (Refuses(ent))
            args.Cancel();
    }

    private bool Refuses(Entity<WGShoulderPerchComponent> ent)
    {
        if (!IsPerched(ent, out _))
            return false;

        if (_timing.IsFirstTimePredicted && _timing.CurTime >= ent.Comp.NextNotice)
        {
            ent.Comp.NextNotice = _timing.CurTime + NoticeWait;
            _popup.PopupClient(Loc.GetString("wg-resomi-seat-no-fighting"), ent, ent);
        }

        return true;
    }

    private void OnRiderCollide(Entity<WGShoulderPerchComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled || !IsPerched(ent, out var carrier))
            return;

        if (TryComp<ProjectileComponent>(args.OtherEntity, out var shot))
            args.Cancelled = shot.Shooter == carrier || TargetOf(args.OtherEntity) != ent.Owner;
        else if (TryComp<ThrownItemComponent>(args.OtherEntity, out var thrown) && thrown.Thrower == carrier)
            args.Cancelled = true;
    }

    private void OnCarrierCollide(Entity<WGShoulderRideComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && TargetOf(args.OtherEntity) is { } target && IsPerched(target, out var carrier) && carrier == ent.Owner)
            args.Cancelled = true;
    }

    private EntityUid? TargetOf(EntityUid shot)
    {
        return TryComp<TargetedProjectileComponent>(shot, out var aimed) ? aimed.Target : null;
    }

    /// <summary>A beam ends in whichever of the two bodies it meets first, so it is moved to the one it was aimed at.</summary>
    private void OnBeam(ref WGShipShieldHitscanTraceEvent args)
    {
        if (args.ProbeOnly || args.Trace.HitEntities is not { Count: > 0 } hits)
            return;

        var target = CompOrNull<GunComponent>(args.Trace.Gun)?.Target;
        (EntityUid From, EntityUid To)? swap = null;
        foreach (var hit in hits)
        {
            if (hit != target && IsPerched(hit, out var under) && under != args.Trace.Shooter)
                swap = (hit, under.Value);
            else if (target is { } aimed && HasComp<WGShoulderRideComponent>(hit) && IsPerched(aimed, out var carrier) && carrier == hit)
                swap = (hit, aimed);
        }

        if (swap is not { } move)
            return;

        hits.Remove(move.From);
        hits.Add(move.To);
    }
}

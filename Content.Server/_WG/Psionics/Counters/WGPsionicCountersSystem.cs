using Content.Server._WG.Noise;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Audio;
using Content.Shared.Explosion.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Counters;

/// <summary>
/// What everyone else has against psions: the noise grenade, damping restraints, the white-noise generator and the
/// dulling drug. Each answers the core's broadcast questions rather than touching a psion directly.
/// </summary>
public sealed partial class WGPsionicCountersSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    /// <summary>A screaming grenade sends a fresh noise to anything listening this often.</summary>
    private static readonly TimeSpan PulseEvery = TimeSpan.FromSeconds(4);

    private readonly HashSet<Entity<WGPsionicSunkComponent>> _sunk = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicNoiseGrenadeComponent, TriggerEvent>(OnGrenadeTrigger);
        SubscribeLocalEvent<WGPsionicListenEvent>(OnListen);
        SubscribeLocalEvent<WGPsionicCastAttemptEvent>(OnCastAttempt);
        SubscribeLocalEvent<WGPsionicGridLoudEvent>(OnGridLoud);
        SubscribeLocalEvent<WGPsionicDullEvent>(OnDull);
    }

    /// <summary>Sets a noise grenade screaming, as its fuse would.</summary>
    public void Scream(Entity<WGPsionicNoiseGrenadeComponent> ent)
    {
        var grenade = ent.Comp;
        if (grenade.Active)
            return;

        var now = _timing.CurTime;
        grenade.Active = true;
        grenade.Until = now + TimeSpan.FromSeconds(grenade.Seconds);
        grenade.NextPulse = now;
        RemComp<OnUseTimerTriggerComponent>(ent);
        if (TryComp<WGNoiseSourceComponent>(ent, out var source))
            source.Enabled = true;

        _ambient.SetAmbience(ent, true);
    }

    private void OnGrenadeTrigger(Entity<WGPsionicNoiseGrenadeComponent> ent, ref TriggerEvent args)
    {
        Scream(ent);
        args.Handled = true;
    }

    /// <summary>Whether someone stands within reach of a screaming grenade.</summary>
    public bool NearGrenade(EntityUid uid)
    {
        if (Count<WGPsionicNoiseGrenadeComponent>() == 0)
            return false;

        var at = _transform.GetMapCoordinates(uid);
        var query = EntityQueryEnumerator<WGPsionicNoiseGrenadeComponent, TransformComponent>();
        while (query.MoveNext(out var grenade, out var comp, out var xform))
        {
            if (comp.Active && Within(_transform.GetMapCoordinates(grenade, xform), comp.Radius, at))
                return true;
        }

        return false;
    }

    /// <summary>Whether someone is cuffed with damping restraints.</summary>
    public bool IsDampingRestrained(EntityUid uid)
    {
        if (!TryComp<CuffableComponent>(uid, out var cuffable) || cuffable.Container == null)
            return false;

        foreach (var cuffs in cuffable.Container.ContainedEntities)
        {
            if (HasComp<WGPsionicDampingRestraintComponent>(cuffs))
                return true;
        }

        return false;
    }

    /// <summary>What the interference meter shows at least, anywhere on a hull full of white noise.</summary>
    public const int WhiteNoiseRating = 60;

    /// <summary>Whether a running white-noise generator stands on this grid, which may be asleep and seen from the far end of a Gate.</summary>
    public bool WhiteNoiseOn(EntityUid grid)
    {
        var query = AllEntityQuery<WGPsionicWhiteNoiseComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored && _power.IsPowered(uid))
                return true;
        }

        return false;
    }

    /// <summary>Stops a psion drawing for this long, or for the longer of this and what is left.</summary>
    public void Dull(EntityUid uid, TimeSpan time)
    {
        if (time <= TimeSpan.Zero || !_psionics.IsPsion(uid))
            return;

        var fresh = !HasComp<WGPsionicDulledComponent>(uid);
        var dulled = EnsureComp<WGPsionicDulledComponent>(uid);
        var until = _timing.CurTime + time;
        if (until > dulled.Until)
            dulled.Until = until;

        if (fresh)
            _popup.PopupEntity(Loc.GetString("wg-psionics-dulled"), uid, uid, PopupType.MediumCaution);
    }

    private void OnDull(ref WGPsionicDullEvent args)
    {
        Dull(args.Target, args.Duration);
    }

    private void OnListen(ref WGPsionicListenEvent args)
    {
        if (HasComp<WGPsionicDulledComponent>(args.Psion))
            args.Multiplier = 0f;

        if (args.Dampened)
            return;

        if (IsDampingRestrained(args.Psion)
            || NearGrenade(args.Psion)
            || Transform(args.Psion).GridUid is { } grid && WhiteNoiseOn(grid))
        {
            args.Dampened = true;
        }
    }

    private void OnCastAttempt(ref WGPsionicCastAttemptEvent args)
    {
        if (!args.Cancelled && IsDampingRestrained(args.Psion))
            args.Cancel("wg-psionics-refuse-restrained");
    }

    private void OnGridLoud(ref WGPsionicGridLoudEvent args)
    {
        if (!args.Loud && WhiteNoiseOn(args.Grid))
            args.Loud = true;
    }

    private static bool Within(MapCoordinates centre, float radius, MapCoordinates at)
    {
        return centre.MapId == at.MapId && (centre.Position - at.Position).LengthSquared() <= radius * radius;
    }

    /// <summary>Throws everyone sunk within reach out of the Undertow, once each, and stuns them.</summary>
    private void ForceUp(Entity<WGPsionicNoiseGrenadeComponent> ent, MapCoordinates at)
    {
        _sunk.Clear();
        _lookup.GetEntitiesInRange(at, ent.Comp.Radius, _sunk);
        foreach (var sunk in _sunk)
        {
            if (!ent.Comp.Forced.Add(sunk))
                continue;

            var ev = new WGPsionicForcedUpEvent(sunk);
            RaiseLocalEvent(ref ev);
            _stun.TryParalyze(sunk, TimeSpan.FromSeconds(ent.Comp.StunSeconds), true);
            _popup.PopupEntity(Loc.GetString("wg-psionics-forced-up"), sunk, sunk, PopupType.LargeCaution);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var grenades = EntityQueryEnumerator<WGPsionicNoiseGrenadeComponent>();
        while (grenades.MoveNext(out var uid, out var grenade))
        {
            if (!grenade.Active)
                continue;

            if (now >= grenade.Until)
            {
                QueueDel(uid);
                continue;
            }

            if (now < grenade.NextPulse)
                continue;

            grenade.NextPulse = now + PulseEvery;
            var at = _transform.GetMapCoordinates(uid);
            _noise.Make(at, grenade.NoiseRange, WGNoiseKind.Device, grenade.NoiseStrength, uid);
            ForceUp((uid, grenade), at);
        }

        var dulled = EntityQueryEnumerator<WGPsionicDulledComponent>();
        while (dulled.MoveNext(out var uid, out var comp))
        {
            if (now < comp.Until)
                continue;

            RemCompDeferred<WGPsionicDulledComponent>(uid);
            _popup.PopupEntity(Loc.GetString("wg-psionics-dulled-end"), uid, uid, PopupType.Small);
        }
    }
}

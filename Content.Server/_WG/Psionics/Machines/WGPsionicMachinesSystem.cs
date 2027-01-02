using Content.Server._WG.CodaSites;
using Content.Server._WG.Psionics.Hooks;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Radio;
using Content.Server.Shuttles.Components;
using Content.Server.SurveillanceCamera;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.Psionics.Machines;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Emp;
using Content.Shared.Mobs.Components;
using Content.Shared.Radio.Components;
using Content.Shared.Stunnable;
using Content.Shared.SurveillanceCamera.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Machines;

/// <summary>
/// The Null discipline: kills the power in things for a while and brings it back, silently, through each kind of
/// thing's own code. No EMP sound, no sparks.
/// </summary>
public sealed partial class WGPsionicMachinesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PowerReceiverSystem _receiver = default!;
    [Dependency] private SurveillanceCameraSystem _camera = default!;
    [Dependency] private WGPsionicJamSystem _jam = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WGPsionicAugmentsSystem _augments = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private SharedStunSystem _stun = default!;

    private const LookupFlags Everything = LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Sundries | LookupFlags.Contained;

    private readonly HashSet<EntityUid> _found = new();
    private readonly List<EntityUid> _parts = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicSnuffedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicSnuffedComponent, RadioSendAttemptEvent>(OnRadioSend);
        SubscribeLocalEvent<WGPsionicSnuffedComponent, RadioReceiveAttemptEvent>(OnRadioReceive);
    }

    /// <summary>Kills whatever is powered in one thing for this long. False if nothing in it was powered.</summary>
    public bool Kill(EntityUid uid, TimeSpan time, bool spareEngines = false)
    {
        if (TerminatingOrDeleted(uid) || time <= TimeSpan.Zero || spareEngines && IsEngine(uid))
            return false;

        // What was only awake on another psion goes back to being dead first.
        RemComp<WGPsionicRousedComponent>(uid);
        TryComp<WGPsionicSnuffedComponent>(uid, out var snuffed);
        var had = snuffed?.Parts ?? WGPsionicDeadParts.None;
        var parts = WGPsionicDeadParts.None;
        var emp = HasComp<EmpDisabledComponent>(uid);

        if (!emp && (had & WGPsionicDeadParts.Receiver) == 0
            && TryComp<ApcPowerReceiverComponent>(uid, out var receiver) && RunsOnPower(uid, receiver) && !receiver.PowerDisabled)
        {
            _receiver.SetPowerDisabled(uid, true, receiver);
            parts |= WGPsionicDeadParts.Receiver;
        }

        if (!emp && (had & WGPsionicDeadParts.Camera) == 0
            && TryComp<SurveillanceCameraComponent>(uid, out var camera) && camera.Active)
        {
            _camera.SetActive(uid, false, camera);
            parts |= WGPsionicDeadParts.Camera;
        }

        if (!emp && (HasComp<HeadsetComponent>(uid) || HasComp<RadioMicrophoneComponent>(uid)
            || HasComp<RadioSpeakerComponent>(uid) || HasComp<IntercomComponent>(uid)))
        {
            parts |= WGPsionicDeadParts.Radio;
        }

        Dictionary<string, TimeSpan>? cooldowns = null;
        if (!emp && (had & WGPsionicDeadParts.Implant) == 0 && _augments.TurnOff(uid, time, out cooldowns))
            parts |= WGPsionicDeadParts.Implant;

        var gun = IsPoweredGun(uid);
        if (gun)
            _jam.Jam(uid, time, true);

        if (parts == WGPsionicDeadParts.None && had == WGPsionicDeadParts.None)
            return gun;

        snuffed ??= EnsureComp<WGPsionicSnuffedComponent>(uid);
        snuffed.Parts |= parts;
        snuffed.Cooldowns ??= cooldowns;
        var until = _timing.CurTime + time;
        if (until > snuffed.Until)
            snuffed.Until = until;

        return true;
    }

    /// <summary>
    /// Kills everything powered within a radius: machines, what people carry, their implants. Synthetics in it
    /// stagger. Returns how many things died.
    /// </summary>
    public int KillAround(MapCoordinates at, float radius, TimeSpan time, TimeSpan stagger, bool spareEngines = false, EntityUid? spare = null)
    {
        _found.Clear();
        _lookup.GetEntitiesInRange(at.MapId, at.Position, radius, _found, Everything);
        var count = 0;
        foreach (var uid in _found)
        {
            if (HasComp<MobStateComponent>(uid))
            {
                count += Seize(uid, time);
                if (uid != spare && stagger > TimeSpan.Zero && _bodies.IsSynthetic(uid) && _stun.TryKnockdown(uid, stagger, true))
                    count++;
            }

            if (Kill(uid, time, spareEngines))
                count++;
        }

        return count;
    }

    /// <summary>Every augment in one body turns off for this long, all but the beat of a heart. Returns how many.</summary>
    public int Seize(EntityUid body, TimeSpan time)
    {
        if (!TryComp<BodyComponent>(body, out var bodyComp))
            return 0;

        _parts.Clear();
        foreach (var (organ, _) in _body.GetBodyOrgans(body, bodyComp))
        {
            if (_augments.HasAny(organ))
                _parts.Add(organ);
        }

        foreach (var (part, _) in _body.GetBodyChildren(body, bodyComp))
        {
            if (_augments.HasAny(part))
                _parts.Add(part);
        }

        var count = 0;
        foreach (var part in _parts)
        {
            if (Kill(part, time))
                count++;
        }

        return count;
    }

    /// <summary>A whole grid loses power: every machine on it, and every gun fixed to it jams. Returns how many.</summary>
    public int KillGrid(EntityUid grid, TimeSpan time)
    {
        _found.Clear();
        var receivers = EntityQueryEnumerator<ApcPowerReceiverComponent, TransformComponent>();
        while (receivers.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                _found.Add(uid);
        }

        var cameras = EntityQueryEnumerator<SurveillanceCameraComponent, TransformComponent>();
        while (cameras.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                _found.Add(uid);
        }

        var count = 0;
        foreach (var uid in _found)
        {
            if (Kill(uid, time))
                count++;
        }

        var guns = EntityQueryEnumerator<GunComponent, TransformComponent>();
        while (guns.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != grid || !xform.Anchored)
                continue;

            _jam.Jam(uid, time, true);
            count++;
        }

        return count;
    }

    /// <summary>Whether a thing's power is killed now.</summary>
    public bool IsDead(EntityUid uid)
    {
        return HasComp<WGPsionicSnuffedComponent>(uid) || _jam.IsJammed(uid);
    }

    /// <summary>Thrusters, gyroscopes and shields: what Dead Calm never touches.</summary>
    public bool IsEngine(EntityUid uid)
    {
        return HasComp<ThrusterComponent>(uid) || HasComp<ShipShieldEmitterComponent>(uid);
    }

    /// <summary>An energy weapon or a powered turret.</summary>
    public bool IsPoweredGun(EntityUid uid)
    {
        return HasComp<GunComponent>(uid)
            && (HasComp<HitscanBatteryAmmoProviderComponent>(uid)
                || HasComp<ProjectileBatteryAmmoProviderComponent>(uid)
                || HasComp<ApcPowerReceiverComponent>(uid));
    }

    /// <summary>Whether a thing runs on power at all, from the walls or from a grid that makes its own.</summary>
    public bool RunsOnPower(EntityUid uid, ApcPowerReceiverComponent receiver)
    {
        return receiver.NeedsPower || HasComp<WGSelfPoweredReceiverComponent>(uid);
    }

    /// <summary>Whether a thing has any power in it to kill.</summary>
    public bool HasPower(EntityUid uid)
    {
        return IsPoweredGun(uid)
            || TryComp<ApcPowerReceiverComponent>(uid, out var receiver) && RunsOnPower(uid, receiver)
            || HasComp<SurveillanceCameraComponent>(uid)
            || HasComp<HeadsetComponent>(uid) || HasComp<RadioMicrophoneComponent>(uid)
            || HasComp<RadioSpeakerComponent>(uid) || HasComp<IntercomComponent>(uid)
            || HasComp<CyberneticsComponent>(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicSnuffedComponent>();
        while (query.MoveNext(out var uid, out var snuffed))
        {
            if (now >= snuffed.Until)
                RemCompDeferred<WGPsionicSnuffedComponent>(uid);
        }
    }

    private void OnShutdown(Entity<WGPsionicSnuffedComponent> ent, ref ComponentShutdown args)
    {
        var uid = ent.Owner;
        if (TerminatingOrDeleted(uid) || HasComp<EmpDisabledComponent>(uid))
            return;

        var parts = ent.Comp.Parts;
        if ((parts & WGPsionicDeadParts.Receiver) != 0 && TryComp<ApcPowerReceiverComponent>(uid, out var receiver))
            _receiver.SetPowerDisabled(uid, false, receiver);

        if ((parts & WGPsionicDeadParts.Camera) != 0 && TryComp<SurveillanceCameraComponent>(uid, out var camera))
            _camera.SetActive(uid, true, camera);

        if ((parts & WGPsionicDeadParts.Implant) != 0)
            _augments.TurnOn(uid, ent.Comp.Cooldowns);
    }

    private void OnRadioSend(Entity<WGPsionicSnuffedComponent> ent, ref RadioSendAttemptEvent args)
    {
        if ((ent.Comp.Parts & WGPsionicDeadParts.Radio) != 0)
            args.Cancelled = true;
    }

    private void OnRadioReceive(Entity<WGPsionicSnuffedComponent> ent, ref RadioReceiveAttemptEvent args)
    {
        if ((ent.Comp.Parts & WGPsionicDeadParts.Radio) != 0)
            args.Cancelled = true;
    }
}

using Content.Server._WG.Psionics.Hooks;
using Content.Server.Radio;
using Content.Shared._WG.Psionics;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Content.Shared._WG.Psionics.Lab;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Severance: cuts people off from every channel. Anything they carry that speaks on the radio or the PDA network
/// sends and receives nothing, and a comms console answers their hands with static.
/// </summary>
public sealed partial class WGPsionicSeveranceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    /// <summary>Consoles that reach off the ship. Named, so the ones a build lacks are simply not found.</summary>
    private static readonly string[] CommsDevices = { "CommunicationsConsole", "FaxMachine", "HailConsole" };

    /// <summary>They are told that nothing gets through at most this often.</summary>
    private static readonly TimeSpan HissEvery = TimeSpan.FromSeconds(2);

    /// <summary>How far up from a radio its carrier is looked for: a cartridge in a PDA in a bag on a back.</summary>
    private const int CarrierDepth = 6;

    private readonly List<Type> _comms = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private EntityQuery<TransformComponent> _xformQuery;
    private EntityQuery<WGPsionicSeveredComponent> _severedQuery;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RadioSendAttemptEvent>(OnRadioSend);
        SubscribeLocalEvent<RadioReceiveAttemptEvent>(OnRadioReceive);
        SubscribeLocalEvent<BoundUserInterfaceMessageAttempt>(OnUiAttempt);

        _xformQuery = GetEntityQuery<TransformComponent>();
        _severedQuery = GetEntityQuery<WGPsionicSeveredComponent>();
        foreach (var name in CommsDevices)
        {
            if (_factory.TryGetRegistration(name, out var registration))
                _comms.Add(registration.Type);
        }
    }

    /// <summary>Cuts someone off for this long, or for the longer of this and what is left of an earlier cut.</summary>
    public void Sever(EntityUid uid, TimeSpan time)
    {
        if (time <= TimeSpan.Zero)
            return;

        var fresh = !HasComp<WGPsionicSeveredComponent>(uid);
        var severed = EnsureComp<WGPsionicSeveredComponent>(uid);
        var until = _timing.CurTime + time;
        if (until > severed.Until)
            severed.Until = until;

        if (fresh)
            _popup.PopupEntity(Loc.GetString("wg-psionics-severed-begin"), uid, uid, PopupType.MediumCaution);
    }

    /// <summary>
    /// Cuts off every living creature within reach of a place, each for as long as its body lets the cut hold.
    /// Returns how many.
    /// </summary>
    public int SeverAround(MapCoordinates at, float radius, float seconds, EntityUid? except = null)
    {
        if (at.MapId == MapId.Nullspace || radius <= 0f)
            return 0;

        var chrome = _cfg.GetCVar(WGPsionicsCVars.ChromeFactor);
        var count = 0;
        _mobs.Clear();
        _lookup.GetEntitiesInRange(at, radius, _mobs);
        foreach (var mob in _mobs)
        {
            if (mob.Owner == except || HasComp<WGChamberOccupantComponent>(mob) || !_bodies.IsLivingMind(mob))
                continue;

            Sever(mob, TimeSpan.FromSeconds(seconds * (_bodies.HasChrome(mob) ? chrome : 1f)));
            count++;
        }

        return count;
    }

    /// <summary>Gives someone their channels back at once.</summary>
    public void Mend(EntityUid uid)
    {
        RemComp<WGPsionicSeveredComponent>(uid);
    }

    public bool IsSevered(EntityUid uid)
    {
        return HasComp<WGPsionicSeveredComponent>(uid);
    }

    /// <summary>Whoever carries a radio, if they are cut off.</summary>
    private bool TryGetSevered(EntityUid device, out Entity<WGPsionicSeveredComponent> severed)
    {
        severed = default;
        if (Count<WGPsionicSeveredComponent>() == 0)
            return false;

        var uid = device;
        for (var i = 0; i < CarrierDepth && uid.IsValid(); i++)
        {
            if (_severedQuery.TryGetComponent(uid, out var comp))
            {
                severed = (uid, comp);
                return true;
            }

            if (!_xformQuery.TryGetComponent(uid, out var xform))
                return false;

            uid = xform.ParentUid;
        }

        return false;
    }

    private void OnRadioSend(ref RadioSendAttemptEvent args)
    {
        if (args.Cancelled || !TryGetSevered(args.RadioSource, out var severed))
            return;

        args.Cancelled = true;
        Hiss(severed, "wg-psionics-severed-hiss");
    }

    private void OnRadioReceive(ref RadioReceiveAttemptEvent args)
    {
        if (!args.Cancelled && TryGetSevered(args.RadioReceiver, out _))
            args.Cancelled = true;
    }

    /// <summary>A comms console still opens for them. Nothing they press on it goes anywhere.</summary>
    private void OnUiAttempt(ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled
            || args.Message is OpenBoundInterfaceMessage
            || !_severedQuery.TryGetComponent(args.Actor, out var severed)
            || !IsComms(args.Target))
        {
            return;
        }

        args.Cancel();
        Hiss((args.Actor, severed), "wg-psionics-severed-console");
    }

    private bool IsComms(EntityUid uid)
    {
        foreach (var type in _comms)
        {
            if (HasComp(uid, type))
                return true;
        }

        return false;
    }

    private void Hiss(Entity<WGPsionicSeveredComponent> ent, string line)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextHiss)
            return;

        ent.Comp.NextHiss = now + HissEvery;
        _popup.PopupEntity(Loc.GetString(line), ent, ent, PopupType.SmallCaution);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicSeveredComponent>();
        while (query.MoveNext(out var uid, out var severed))
        {
            if (now < severed.Until)
                continue;

            RemCompDeferred<WGPsionicSeveredComponent>(uid);
            _popup.PopupEntity(Loc.GetString("wg-psionics-severed-end"), uid, uid, PopupType.Small);
        }
    }
}

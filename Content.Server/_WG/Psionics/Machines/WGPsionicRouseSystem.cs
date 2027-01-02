using Content.Server._HL.Silicons.Synths.Battery;
using Content.Server._WG.Psionics.Hooks;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.PowerCell;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Machines;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Machines;

/// <summary>
/// Rouse: one dead machine wakes and runs on the psion. A thing that draws from the walls stops needing them, and a flat
/// cell is lent a charge. Whatever is left of it goes back when the time is up, or the psion can't carry it any more.
/// </summary>
public sealed partial class WGPsionicRouseSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private PowerCellSystem _cells = default!;
    [Dependency] private PowerReceiverSystem _receiver = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SynthBatterySystem _synths = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicMachinesSystem _machines = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    /// <summary>A cell with less than this share of its charge left counts as flat.</summary>
    private const float Flat = 0.05f;

    /// <summary>How far, in tiles, a psion can carry a machine they have roused.</summary>
    private const float Reach = 15f;

    private static readonly TimeSpan Check = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan Pulse = TimeSpan.FromSeconds(6);

    private readonly List<EntityUid> _ending = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicRousedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicRousedComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Wakes one dead machine for this long, letting go of any other the psion had awake. False, with why, if there is nothing to wake.</summary>
    public bool Rouse(EntityUid psion, EntityUid target, TimeSpan time, out string? refusal)
    {
        refusal = null;
        if (HasComp<EmpDisabledComponent>(target))
            return Refuse("wg-psionics-rouse-ringing", out refusal);

        if (_machines.IsPoweredGun(target))
            return Refuse("wg-psionics-rouse-gun", out refusal);

        if (_bodies.IsDead(target))
            return Refuse("wg-psionics-rouse-gone", out refusal);

        // Whoever else has it awake keeps it: their charge isn't this psion's to give back.
        if (HasComp<WGPsionicRousedComponent>(target))
            return Refuse("wg-psionics-rouse-awake", out refusal);

        var receiver = CompOrNull<ApcPowerReceiverComponent>(target);
        var dark = receiver != null && _machines.RunsOnPower(target, receiver) && (!receiver.Powered || receiver.PowerDisabled);
        var cell = dark ? null : FlatCell(target);
        if (!dark && cell == null)
            return Refuse(receiver != null || HasCell(target) ? "wg-psionics-rouse-awake" : "wg-psionics-rouse-nothing", out refusal);

        Release(psion);
        var roused = AddComp<WGPsionicRousedComponent>(target);
        roused.Psion = psion;
        roused.Until = _timing.CurTime + time;
        roused.NextPulse = _timing.CurTime + Pulse;
        roused.Colour = CompOrNull<WGPsionComponent>(psion)?.Colour ?? WGPsionics.FieldBlue;
        if (receiver != null && dark)
        {
            // What a power switched off comes back on by itself; what a hand switched off goes back to being off.
            RemComp<WGPsionicSnuffedComponent>(target);
            roused.Receiver = true;
            roused.WasFed = receiver.NeedsPower;
            roused.WasOff = receiver.PowerDisabled;
            _receiver.SetPowerDisabled(target, false, receiver);
            _receiver.SetNeedsPower(target, false, receiver);
        }
        else if (cell is { } flat)
        {
            roused.Cell = flat;
            roused.Lent = flat.Comp.MaxCharge - flat.Comp.CurrentCharge;
            _battery.SetCharge(flat, flat.Comp.MaxCharge, flat.Comp);
        }

        if (HasComp<MobStateComponent>(target))
            _popup.PopupEntity(Loc.GetString("wg-psionics-rouse-you"), target, target, PopupType.Medium);

        return true;
    }

    /// <summary>Lets go of whatever this psion has awake.</summary>
    public void Release(EntityUid psion)
    {
        var query = EntityQueryEnumerator<WGPsionicRousedComponent>();
        while (query.MoveNext(out var uid, out var roused))
        {
            if (roused.Psion == psion)
                _ending.Add(uid);
        }

        End();
    }

    /// <summary>What a psion has awake now, if anything.</summary>
    public EntityUid? RousedBy(EntityUid psion)
    {
        var query = EntityQueryEnumerator<WGPsionicRousedComponent>();
        while (query.MoveNext(out var uid, out var roused))
        {
            if (roused.Psion == psion)
                return uid;
        }

        return null;
    }

    private bool Refuse(string line, out string? refusal)
    {
        refusal = Loc.GetString(line);
        return false;
    }

    /// <summary>The flat cell a thing runs on: a synthetic's own, one in its slot, or the thing itself. Never one that feeds a grid.</summary>
    private Entity<BatteryComponent>? FlatCell(EntityUid uid)
    {
        return Cell(uid) is { } cell && cell.Comp.MaxCharge > 0f && cell.Comp.CurrentCharge < cell.Comp.MaxCharge * Flat ? cell : null;
    }

    private bool HasCell(EntityUid uid)
    {
        return Cell(uid) != null;
    }

    private Entity<BatteryComponent>? Cell(EntityUid uid)
    {
        if (HasComp<PowerNetworkBatteryComponent>(uid))
            return null;

        if (_synths.TryGetBattery(uid, out var own))
            return own;

        if (_cells.TryGetBatteryFromSlot(uid, out var slotted, out var battery))
            return (slotted.Value, battery);

        return TryComp<BatteryComponent>(uid, out var self) ? (uid, self) : null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Check;
        var query = EntityQueryEnumerator<WGPsionicRousedComponent>();
        while (query.MoveNext(out var uid, out var roused))
        {
            if (now >= roused.Until || !Carries(roused.Psion, uid))
            {
                _ending.Add(uid);
                continue;
            }

            if (now < roused.NextPulse)
                continue;

            roused.NextPulse = now + Pulse;
            _psionics.Shimmer(Transform(uid).Coordinates, roused.Colour, 0.6f, 0.5f, WGShimmerShape.Null);
        }

        End();
    }

    /// <summary>Whether the psion is still up, not burnt out or carried, and near enough to keep it going.</summary>
    private bool Carries(EntityUid psion, EntityUid machine)
    {
        return !TerminatingOrDeleted(psion)
            && !_bodies.IsIncapacitated(psion)
            && !_bodies.IsCarried(psion)
            && TryComp<WGPsionComponent>(psion, out var comp) && comp.BurnoutRemaining <= 0f
            && _transform.InRange(psion, machine, Reach);
    }

    private void End()
    {
        foreach (var uid in _ending)
            RemComp<WGPsionicRousedComponent>(uid);

        _ending.Clear();
    }

    private void OnShutdown(Entity<WGPsionicRousedComponent> ent, ref ComponentShutdown args)
    {
        var roused = ent.Comp;
        if (roused.Cell is { } cell && TryComp<BatteryComponent>(cell, out var battery) && !TerminatingOrDeleted(cell))
            _battery.SetCharge(cell, battery.CurrentCharge - roused.Lent, battery);

        if (TerminatingOrDeleted(ent))
            return;

        if (roused.Receiver && TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
        {
            if (roused.WasFed)
                _receiver.SetNeedsPower(ent, true, receiver);
            if (roused.WasOff)
                _receiver.SetPowerDisabled(ent, true, receiver);
        }

        if (HasComp<MobStateComponent>(ent))
            _popup.PopupEntity(Loc.GetString("wg-psionics-rouse-you-over"), ent, ent, PopupType.Medium);
    }

    private void OnExamined(Entity<WGPsionicRousedComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-psionics-rouse-examine", ("colour", ent.Comp.Colour.ToHex())));
    }
}

using System.Numerics;
using Content.Server._WG.Psionics.Pair;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Perception;

/// <summary>An insulated calibration sample. Both sizes have a heat capacity of 1 kJ/K.</summary>
[RegisterComponent]
public sealed partial class WGTestReservoirComponent : Component
{
    /// <summary>Stored joules above the zero Celsius calibration point.</summary>
    [DataField]
    public int Joules;

    [DataField]
    public bool Portable;
}

/// <summary>A single mutual link. No location, author or carrier history is kept.</summary>
[RegisterComponent]
public sealed partial class WGRelayPadComponent : Component
{
    public EntityUid? Partner;
    public TimeSpan Until;
    public TimeSpan Ready;
    public int Pulses;
}

/// <summary>Use the instrument in hand as one endpoint and the ordinary action target as the other.</summary>
public sealed partial class WGEsperBenchSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTestReservoirComponent, ExaminedEvent>(OnTemperature);
        SubscribeLocalEvent<WGRelayPadComponent, ExaminedEvent>(OnInspect);
        SubscribeLocalEvent<WGRelayPadComponent, UseInHandEvent>(OnPulse);
    }

    private void OnTemperature(Entity<WGTestReservoirComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-field-cell-reading", ("celsius", ent.Comp.Joules / 1000f)));
    }

    private void OnInspect(Entity<WGRelayPadComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(Paired(ent) ? "wg-field-pad-live" : "wg-field-pad-idle",
            ("count", ent.Comp.Pulses)));
    }

    private EntityUid? Held<T>(EntityUid user) where T : Component
    {
        EntityUid? item = null;
        foreach (var candidate in _hands.EnumerateHeld(user))
        {
            if (!HasComp<T>(candidate))
                continue;
            if (item != null)
                return null;
            item = candidate;
        }
        return item;
    }

    /// <summary>Whether something lies free, near and in sight.</summary>
    public bool Available(EntityUid user, EntityUid target)
    {
        return !TerminatingOrDeleted(target) && !_containers.IsEntityInContainer(target)
            && _examine.InRangeUnOccluded(user, target, WGPerception.Radius);
    }

    /// <summary>Somebody with a heat cell in hand who aims at a bench wants the one in the other.</summary>
    public bool AtBench(EntityUid user, EntityUid target)
    {
        return TryComp<WGTestReservoirComponent>(target, out var bench) && !bench.Portable
            && Held<WGTestReservoirComponent>(user) != null;
    }

    /// <summary>Both stores are validated before mutation. No callbacks run between the two writes.</summary>
    public bool Exchange(EntityUid user, EntityUid source)
    {
        if (!Available(user, source) || !Transform(source).Anchored
            || !TryComp<WGTestReservoirComponent>(source, out var hot) || hot.Portable
            || Held<WGTestReservoirComponent>(user) is not { } sink || sink == source
            || !TryComp<WGTestReservoirComponent>(sink, out var cold) || !cold.Portable)
            return false;

        var moved = WGPerception.Transfer(hot.Joules, cold.Joules);
        if (moved == 0)
            return false;

        hot.Joules -= moved;
        cold.Joules += moved;
        _popup.PopupEntity(Loc.GetString("wg-field-transferred", ("kj", moved / 1000f),
            ("hot", hot.Joules / 1000f), ("cold", cold.Joules / 1000f)), user, user);
        return true;
    }

    private bool Paired(Entity<WGRelayPadComponent> pad)
    {
        return pad.Comp.Partner is { } partner && pad.Comp.Until > _timing.CurTime
            && TryComp<WGRelayPadComponent>(partner, out var other)
            && other.Partner == pad.Owner && other.Until == pad.Comp.Until;
    }

    /// <summary>Only an unclaimed pad on the floor can become the far end.</summary>
    public bool Pair(EntityUid user, EntityUid far)
    {
        if (!Available(user, far) || !TryComp<WGRelayPadComponent>(far, out var receiver)
            || Paired((far, receiver)) || Held<WGRelayPadComponent>(user) is not { } near || near == far
            || !TryComp<WGRelayPadComponent>(near, out var sender) || Paired((near, sender)))
            return false;

        receiver.Partner = near;
        sender.Partner = far;
        sender.Until = receiver.Until = _timing.CurTime + TimeSpan.FromSeconds(90);
        sender.Ready = receiver.Ready = _timing.CurTime;
        sender.Pulses = receiver.Pulses = 0;
        _popup.PopupEntity(Loc.GetString("wg-field-pad-paired"), user, user);
        return true;
    }

    private void OnPulse(Entity<WGRelayPadComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !_cfg.GetCVar(WGPsionicsCVars.Enabled))
            return;

        args.Handled = true;
        var now = _timing.CurTime;
        if (!Paired(ent) || ent.Comp.Partner is not { } partner
            || !TryComp<WGRelayPadComponent>(partner, out var remote))
        {
            _popup.PopupEntity(Loc.GetString("wg-field-pad-unpaired"), args.User, args.User);
            return;
        }
        if (now < ent.Comp.Ready)
            return;

        // Transmit blindly. The sender learns nothing about reception or the other carrier.
        ent.Comp.Ready = now + TimeSpan.FromSeconds(2);
        _popup.PopupEntity(Loc.GetString("wg-field-pad-sent"), args.User, args.User);
        var from = _transform.GetMapCoordinates(ent.Owner);
        var to = _transform.GetMapCoordinates(partner);
        if (from.MapId != to.MapId || Vector2.DistanceSquared(from.Position, to.Position) > 144f)
            return;

        remote.Pulses++;
        var holder = Transform(partner).ParentUid;
        if (!HasComp<HandsComponent>(holder))
            return;
        foreach (var item in _hands.EnumerateHeld(holder))
        {
            if (item == partner)
                _popup.PopupEntity(Loc.GetString("wg-field-pad-received"), holder, holder);
        }
    }
}

/// <summary>Pair: one thing in two places. Relay pads are made for it, and two of them are linked instead.</summary>
public sealed partial class WGPsionicPair : WGPsionicEffect
{
    /// <summary>How long a thing stays in two places if nobody takes it.</summary>
    [DataField]
    public float Seconds = 90f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.EntMan.HasComponent<WGRelayPadComponent>(args.Target))
        {
            if (args.EntMan.System<WGEsperBenchSystem>().Pair(args.User, args.Target!.Value))
                return true;

            args.Refusal = Loc.GetString("wg-field-pair-failed");
            return false;
        }

        var ok = args.EntMan.System<WGPsionicPairSystem>()
            .Pair(args.User, args.Target, args.Coords, TimeSpan.FromSeconds(Seconds), out var refusal);
        args.Refusal = refusal;
        return ok;
    }
}

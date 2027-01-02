using Content.Server.Atmos.Piping.Trinary.Components;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Lathe;
using Content.Shared.Power.Components;
using Content.Shared.Singularity.Components;

namespace Content.Server._WG.Psionics.Perception;

/// <summary>
/// Energy an Esper feels in something that isn't on a power net, such as the Lantern anchor or a lamp that needs no
/// wiring. Whatever is on a net is read from the net and needs no component.
/// </summary>
[RegisterComponent]
public sealed partial class WGFieldSourceComponent : Component
{
    /// <summary>What it feels like, in watts. Nothing at 0.</summary>
    [DataField]
    public float Watts;
}

/// <summary>What an Esper can tell about a machine's power.</summary>
public enum WGFieldSupply : byte { None, Dead, Live }

/// <summary>Works out how much energy passes through a machine, for whoever can feel it.</summary>
public sealed partial class WGFieldSignatureSystem : EntitySystem
{
    [Dependency] private EntityQuery<ApcPowerReceiverComponent> _receivers = default!;
    [Dependency] private EntityQuery<BatteryComponent> _batteries = default!;
    [Dependency] private EntityQuery<DeviceLinkSinkComponent> _sinks = default!;
    [Dependency] private EntityQuery<DeviceNetworkComponent> _networked = default!;
    [Dependency] private EntityQuery<GasFilterComponent> _filters = default!;
    [Dependency] private EntityQuery<GasMixerComponent> _mixers = default!;
    [Dependency] private EntityQuery<LatheComponent> _lathes = default!;
    [Dependency] private EntityQuery<MachineComponent> _machines = default!;
    [Dependency] private EntityQuery<PowerConsumerComponent> _consumers = default!;
    [Dependency] private EntityQuery<PowerNetworkBatteryComponent> _stores = default!;
    [Dependency] private EntityQuery<PowerSupplierComponent> _suppliers = default!;
    [Dependency] private EntityQuery<SingularityGeneratorComponent> _singularities = default!;
    [Dependency] private EntityQuery<WGFieldSourceComponent> _sources = default!;

    /// <summary>
    /// Whether something is live, and the most power passing through any part of it. Machinery with no electrical part at
    /// all is live and draws nothing.
    /// </summary>
    public WGFieldSupply Supply(EntityUid uid, out float watts)
    {
        var most = float.NegativeInfinity;
        var electrical = false;

        if (_receivers.TryComp(uid, out var receiver))
        {
            electrical = true;
            // The load rather than what arrives, which is nothing on a grid that powers itself.
            if (receiver.Powered)
                most = Math.Max(most, receiver.Load);
        }

        if (_consumers.TryComp(uid, out var consumer))
        {
            electrical = true;
            if (consumer.ReceivedPower > 0f)
                most = Math.Max(most, consumer.ReceivedPower);
        }

        if (_suppliers.TryComp(uid, out var supplier))
        {
            electrical = true;
            if (supplier.Enabled && supplier.CurrentSupply > 0f)
                most = Math.Max(most, supplier.CurrentSupply);
        }

        if (_stores.TryComp(uid, out var store))
        {
            electrical = true;
            var flow = Math.Max(store.CurrentSupply, store.CurrentReceiving);
            if (flow > 0f)
                most = Math.Max(most, flow);
        }

        // What is stored counts on its own, but the cell in something that runs off an APC doesn't keep it live.
        if (receiver == null && _batteries.TryComp(uid, out var battery))
        {
            electrical = true;
            if (battery.CurrentCharge > 0f)
                most = Math.Max(most, 0f);
        }

        if (_sources.TryComp(uid, out var source))
        {
            electrical = true;
            if (source.Watts > 0f)
                most = Math.Max(most, source.Watts);
        }

        watts = float.IsFinite(most) ? Math.Max(most, 0f) : 0f;
        if (electrical)
            return float.IsNegativeInfinity(most) ? WGFieldSupply.Dead : WGFieldSupply.Live;

        return Idles(uid) ? WGFieldSupply.Live : WGFieldSupply.None;
    }

    /// <summary>
    /// Whether something with no electrical part is machinery all the same: it was built from a board, or something can
    /// signal it. Nothing says what it draws, so it is only ever faint.
    /// </summary>
    private bool Idles(EntityUid uid)
    {
        return _machines.HasComp(uid) || _networked.HasComp(uid) || _sinks.HasComp(uid) || _lathes.HasComp(uid)
               || _filters.HasComp(uid) || _mixers.HasComp(uid) || _singularities.HasComp(uid);
    }

    /// <summary>How strongly something stands out in the field, 0 for nothing.</summary>
    public byte Strength(EntityUid uid)
    {
        return Supply(uid, out var watts) == WGFieldSupply.Live ? WGFieldSignature.Step(watts) : (byte) 0;
    }

    /// <summary>Gives something off the power net a strength of its own, or takes it away at 0.</summary>
    public void SetSource(EntityUid uid, float watts)
    {
        EnsureComp<WGFieldSourceComponent>(uid).Watts = watts;
    }
}

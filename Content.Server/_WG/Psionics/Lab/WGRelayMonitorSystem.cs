using System.Linq;
using Content.Server._WG.Noise;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics.Lab;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>Local history only. Suspended when the monitor has no viewers.</summary>
[RegisterComponent]
public sealed partial class WGRelayMonitorComponent : Component
{
    public byte[] Noise = new byte[60];
    public byte[] Casts = new byte[60];
    public int Pulses;
    public TimeSpan Last;
}

/// <summary>Publishes anonymous aggregate samples, with no interaction path back to the controlled devices.</summary>
public sealed partial class WGRelayMonitorSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private IGameTiming _time = default!;
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnCast);
    }

    private void OnCast(ref WGPsionicPowerUsedEvent args)
    {
        if (args.Cost <= 0)
            return;
        var monitors = EntityQueryEnumerator<WGRelayMonitorComponent>();
        while (monitors.MoveNext(out var id, out var monitor))
        {
            if (_ui.IsUiOpen(id, WGRelayUiKey.Trace) && InBay(id, args.Psion))
                monitor.Pulses++;
        }
    }

    private bool InBay(EntityUid monitor, EntityUid other) =>
        Transform(monitor).GridUid is { } grid && Transform(other).GridUid == grid &&
        _transform.GetMapCoordinates(monitor).InRange(_transform.GetMapCoordinates(other), 12f);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_time.CurTime < _next)
            return;
        _next = _time.CurTime + TimeSpan.FromSeconds(.5);
        var query = EntityQueryEnumerator<WGRelayMonitorComponent>();
        while (query.MoveNext(out var uid, out var monitor))
        {
            if (_ui.IsUiOpen(uid, WGRelayUiKey.Trace))
                _ui.SetUiState(uid, WGRelayUiKey.Trace, Sample((uid, monitor)));
        }
    }

    /// <summary>Collect the nearest completed study, counts and changes in the room over the last thirty seconds.</summary>
    public WGRelayState Sample(Entity<WGRelayMonitorComponent> ent)
    {
        var station = ent.Comp;
        if (_time.CurTime - station.Last > TimeSpan.FromSeconds(1.5))
        {
            Array.Clear(station.Casts);
            Array.Clear(station.Noise);
            station.Pulses = 0;
        }
        station.Last = _time.CurTime;
        Array.Copy(station.Noise, 1, station.Noise, 0, station.Noise.Length - 1);
        Array.Copy(station.Casts, 1, station.Casts, 0, station.Casts.Length - 1);
        var at = _transform.GetMapCoordinates(ent.Owner);
        station.Noise[^1] = (byte) Math.Clamp(MathF.Round(100 * _noise.LoudnessAt(at, false)), 0, 100);
        station.Casts[^1] = (byte) Math.Min(station.Pulses, 255);
        station.Pulses = 0;
        var state = new WGRelayState { Noise = station.Noise.ToArray(), Casts = station.Casts.ToArray() };
        var coils = EntityQueryEnumerator<WGRelayNodeComponent>();
        while (coils.MoveNext(out var id, out var node))
        {
            if (!InBay(ent, id))
                continue;
            state.TotalCoils++;
            if (!Transform(id).Anchored || !_power.IsPowered(id))
                continue;
            state.LiveCoils++;
            state.Hunt |= node.Started != null;
        }
        var min = float.MaxValue;
        var mats = EntityQueryEnumerator<WGRelayFloorComponent>();
        while (mats.MoveNext(out var id, out var mat))
        {
            if (!InBay(ent, id))
                continue;
            state.Mats++;
            if (mat.Volunteer != null)
                state.Recording++;
            var distance = (_transform.GetMapCoordinates(id).Position - at.Position).LengthSquared();
            if (mat.Result == null || distance >= min)
                continue;
            min = distance;
            state.Reading = mat.Result;
        }
        return state;
    }
}

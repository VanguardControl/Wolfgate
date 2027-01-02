using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.GameTicking;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.News;

/// <summary>The alarm: three blows on the Belfry's bell, then five minutes of open eyes and red light.</summary>
public sealed partial class WGCathedralAlarmSystem : EntitySystem
{
    /// <summary>What the place it was rung for counts for with every squad.</summary>
    private const float Loud = 30f;

    /// <summary>How long it holds, and how long after that before it can be rung again.</summary>
    public static readonly TimeSpan Holds = TimeSpan.FromMinutes(5), Rests = TimeSpan.FromMinutes(5);

    /// <summary>How long after the first each blow falls, and what it sounds like. No two are as far apart as the next.</summary>
    private static readonly (TimeSpan After, SoundSpecifier Sound)[] Blows = { Blow(0, 1), Blow(1.7, 2), Blow(4.1, 3) };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralOrbitSystem _orbit = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private int _struck = Blows.Length;
    private TimeSpan _rung, _until, _again;

    /// <summary>It has been rung, and every eye is open.</summary>
    public bool Rung { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Forget());
    }

    private void Forget()
    {
        _struck = Blows.Length;
        Rung = false;
        _until = _again = TimeSpan.Zero;
    }

    /// <summary>Where somebody who wants to ring it goes; null while it can't be rung.</summary>
    public EntityCoordinates? Door
    {
        get
        {
            if (Rung || _timing.CurTime < _again || !_chapels.Has(WGCathedralChapelKind.Belfry) || !_table.TryGetTable(out var ground) || !TryComp<WGCathedralLayerComponent>(ground, out var layer)
                || CompOrNull<WGCathedralLandComponent>(ground)?.Plan is not { } plan)
                return null;

            foreach (var chapel in plan.Chapels)
            {
                if (chapel.Kind == WGCathedralChapelKind.Belfry)
                    return new EntityCoordinates(ground.Value, layer.Centre + WGTimetableBuilder.DoorOf(chapel));
            }

            return null;
        }
    }

    /// <summary>Rings the alarm for somebody seen at a place. False if it couldn't be rung; <paramref name="anyway"/> skips the bell and the wait.</summary>
    public bool Ring(Vector2 saw, bool anyway = false)
    {
        if (anyway ? Rung || !_table.TryGetTable(out _) : Door == null)
            return false;

        var now = _timing.CurTime;
        _struck = 0;
        _rung = now;
        _until = now + Holds;
        Set(true);
        _garrison.Noise(saw, Loud);
        return true;
    }

    /// <summary>Has it over with at once.</summary>
    public void Still()
    {
        if (!Rung)
            return;

        _struck = Blows.Length;
        _again = _timing.CurTime + Rests;
        Set(false);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!Rung)
            return;

        var now = _timing.CurTime;
        for (; _struck < Blows.Length && now >= _rung + Blows[_struck].After; _struck++)
        {
            if (_table.TryGetTable(out var ground))
                _audio.PlayGlobal(Blows[_struck].Sound, Filter.BroadcastMap(Comp<Robust.Shared.Map.Components.MapComponent>(ground.Value).MapId), true);
        }

        if (now >= _until)
            Still();
    }

    private static (TimeSpan After, SoundSpecifier Sound) Blow(double after, int number)
    {
        return (TimeSpan.FromSeconds(after), new SoundPathSpecifier($"/Audio/_WG/Cathedral/Shard/alarm_{number}.ogg", AudioParams.Default.WithVolume(-2f)));
    }

    private void Set(bool rung)
    {
        Rung = rung;
        _orbit.SetAlarm(rung);
        if (!_table.TryGetTable(out var ground))
            return;

        _table.SetAwake(ground.Value, rung || ground.Value.Comp.Still);
        // One of the Choir may have called them in for longer than that, and may let them out before.
        if (rung && ground.Value.Comp.CalledIn < _until)
            _table.CallIn(ground.Value, _until);
        else if (!rung && ground.Value.Comp.CalledIn == _until)
            _table.CallIn(ground.Value, _timing.CurTime);
        if (!TryComp<WGCathedralLayerComponent>(ground, out var layer) || layer.Alarm == rung)
            return;

        layer.Alarm = rung;
        Dirty(ground.Value.Owner, layer);
    }
}

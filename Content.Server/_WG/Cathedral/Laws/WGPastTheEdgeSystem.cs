using System.Numerics;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Performance;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>What is heard on the Shard from people who are off the screen: a squad's staves, somebody who stops humming, and words that nobody is seen to say.</summary>
public sealed partial class WGPastTheEdgeSystem : EntitySystem
{
    /// <summary>Tiles from which staves are heard, and within which a client sees for itself who carries them.</summary>
    private const float Taps = 18f, Known = 11f;

    /// <summary>Seconds before a tap at which clients are told of it.</summary>
    private const double Ahead = 0.5;

    /// <summary>How many recordings there are of humming that breaks off.</summary>
    private const int Takes = 3;

    private static readonly AudioParams Hum = AudioParams.Default.WithVolume(-5f).WithMaxDistance(9f).WithReferenceDistance(2f);
    private static readonly TimeSpan Between = TimeSpan.FromSeconds(2);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedWGLightSoundSystem _light = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private readonly List<(EntityUid Map, Vector2 At)> _staves = new();
    private long _tap;
    private TimeSpan _nextHum;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var tap = (long) Math.Floor((_timing.CurTime.TotalSeconds + Ahead) / WGFarStavesEvent.Every);
        if (tap == _tap)
            return;

        _tap = tap;
        _staves.Clear();
        foreach (var (session, mob) in _world.Visitors())
        {
            if (Transform(mob).MapUid is not { } map || !HasComp<WGCathedralLayerComponent>(map))
                continue;

            if (_staves.Count == 0 && !Gather())
                return;

            var here = _transform.GetWorldPosition(mob);
            var at = new List<Vector2>();
            foreach (var stave in _staves)
            {
                if (stave.Map == map && (stave.At - here).Length() is >= Known and <= Taps)
                    at.Add(stave.At);
            }

            if (at.Count > 0)
                RaiseNetworkEvent(new WGFarStavesEvent(tap, at), session);
        }
    }

    /// <summary>Everyone who walks with a stave now. Whether there is anybody.</summary>
    private bool Gather()
    {
        var all = EntityQueryEnumerator<WGPilgrimComponent, PhysicsComponent, TransformComponent>();
        while (all.MoveNext(out _, out var pilgrim, out var physics, out var xform))
        {
            if (pilgrim.Stave && xform.MapUid is { } map && physics.LinearVelocity.LengthSquared() > 0.6f)
                _staves.Add((map, _transform.GetWorldPosition(xform)));
        }

        return _staves.Count > 0;
    }

    /// <summary>One of the pilgrims has heard somebody, and stops in the middle of what they were humming.</summary>
    public void BreaksOff(EntityUid pilgrim)
    {
        var now = _timing.CurTime;
        if (now < _nextHum)
            return;

        _nextHum = now + Between;
        _light.PlayPvs(new SoundPathSpecifier($"/Audio/_WG/Cathedral/Shard/breaks_off_{_random.Next(1, Takes + 1)}.ogg"), pilgrim, Hum);
    }

    /// <summary>Has every visitor within so many tiles of a place hear something said there, by nobody.</summary>
    public void Say(EntityCoordinates at, string words, float reach)
    {
        var hears = _ash.Within(_transform.ToMapCoordinates(at), reach);
        if (hears.Count > 0)
            RaiseNetworkEvent(new WGFarWordsEvent(GetNetCoordinates(at), words), hears);
    }
}

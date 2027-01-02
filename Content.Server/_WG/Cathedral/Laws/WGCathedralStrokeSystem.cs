using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Interaction.Events;
using Content.Shared.NPC;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>On one of the Shard's own whose mind is awake, while the stroke is held: it neither walks nor fights.</summary>
[RegisterComponent, Access(typeof(WGCathedralStrokeSystem))]
public sealed partial class WGHeldComponent : Component
{
    /// <summary>Somebody stands in their way, so they stand still whatever the bell does.</summary>
    [ViewVariables]
    public bool Blocked;
}

/// <summary>Everyone who belongs to the Shard stands still on the stroke. Timetable walkers stop because their lines do.</summary>
public sealed partial class WGCathedralStrokeSystem : EntitySystem
{
    /// <summary>Tiles from one of them who is hurt on the stroke within which it is over for the rest of them.</summary>
    public const float Breaks = 8f;

    /// <summary>How often it is looked for those who have got into a fight, or out of one, while only the others are made to stand still.</summary>
    private static readonly TimeSpan Looks = TimeSpan.FromSeconds(0.5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;

    private bool _held, _naveHeld;
    private TimeSpan _next;

    /// <summary>When somebody last rang in the ringer's place.</summary>
    private TimeSpan? _rung;

    /// <summary>Places round which they have been made to stand still, stroke or not, until when, and whether that goes for those in a fight.</summary>
    private readonly List<(EntityUid Map, Vector2 At, float Range, TimeSpan Until, bool Fighters)> _holds = new();

    /// <summary>Where one of them has been hurt during this stroke.</summary>
    private readonly List<(EntityUid Map, Vector2 At)> _broken = new();

    /// <summary>Whether it is the stroke now, and there is a bell and somebody to ring it.</summary>
    public bool Held => Into != null;

    /// <summary>Seconds into the stroke, or null while there is none: at the end of the breath, or whenever somebody else rings.</summary>
    public double? Into
    {
        get
        {
            var now = _timing.CurTime;
            if (WGCathedralBreath.Since(_rung, now) is { } since)
                return since;

            var t = WGCathedralBreath.At(now);
            return WGCathedralBreath.Held(t) && _chapels.Kept(WGCathedralChapelKind.Belfry) ? t - WGCathedralBreath.Stroke : null;
        }
    }

    /// <summary>
    /// The same for wherever somebody is: while one hand does the work of two the nave has strokes of its own, and round
    /// one of them who has been hurt it is over.
    /// </summary>
    public bool HeldAt(EntityUid uid)
    {
        var xform = Transform(uid);
        if (_holds.Count > 0 || _broken.Count > 0)
        {
            var at = _transform.GetWorldPosition(xform);
            foreach (var hold in _holds)
            {
                if (hold.Map == xform.MapUid && (hold.At - at).LengthSquared() <= hold.Range * hold.Range && (hold.Fighters || !Fights(uid)))
                    return true;
            }

            foreach (var hurt in _broken)
            {
                if (hurt.Map == xform.MapUid && (hurt.At - at).LengthSquared() <= Breaks * Breaks)
                    return false;
            }
        }

        return Held || TryComp<WGCathedralLayerComponent>(xform.MapUid, out var layer) && layer.Quick
               && layer.Held(_transform.GetWorldPosition(xform) - layer.Centre, _timing.CurTime);
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ActiveNPCComponent, ComponentAdd>(OnWoken);
        SubscribeLocalEvent<WGHeldComponent, AttackAttemptEvent>((_, _, args) => args.Cancel());
        SubscribeLocalEvent<WGHeldComponent, ShotAttemptedEvent>(OnShot);
    }

    /// <summary>Has the whole world stand still now, as on the stroke.</summary>
    public void Ring()
    {
        _rung = _timing.CurTime;
        var layers = EntityQueryEnumerator<WGCathedralLayerComponent>();
        while (layers.MoveNext(out var uid, out var layer))
        {
            layer.Rung = _rung;
            Dirty(uid, layer);
        }
    }

    /// <summary>Has whoever belongs to the Shard stand still round a place, as they do on the stroke.</summary>
    public void Hold(EntityUid map, Vector2 at, float range, TimeSpan time, bool fighters = true)
    {
        _holds.Add((map, at, range, _timing.CurTime + time, fighters));
        Refresh();
    }

    private bool Fights(EntityUid uid)
    {
        return TryComp<WGWatcherComponent>(uid, out var watcher) && watcher.Beadle && watcher.Known.Values.Any(value => value >= WGSuspicion.Hunted);
    }

    /// <summary>Stops one of them who has somebody in their way, and lets them go on once it is free.</summary>
    public void Block(EntityUid uid, bool blocked)
    {
        if (blocked)
            EnsureComp<WGHeldComponent>(uid).Blocked = true;
        else if (TryComp<WGHeldComponent>(uid, out var held) && held.Blocked)
        {
            held.Blocked = false;
            if (!HeldAt(uid))
                RemCompDeferred<WGHeldComponent>(uid);
        }
    }

    /// <summary>One of them has been hurt. If they were standing still for the bell or for a relic, nobody near them does any longer.</summary>
    public void Break(EntityUid hurt)
    {
        // One who is let go only now because of a fight stood still as well.
        if (!HeldAt(hurt) && CompOrNull<WGHeldComponent>(hurt) is not { Blocked: false } || Transform(hurt).MapUid is not { } map)
            return;

        var at = _transform.GetWorldPosition(hurt);
        _holds.RemoveAll(hold => hold.Map == map && (hold.At - at).LengthSquared() <= hold.Range * hold.Range);
        _broken.Add((map, at));
        Refresh();
    }

    /// <summary>Whoever wakes while the bell rings stands still for the rest of it.</summary>
    private void OnWoken(Entity<ActiveNPCComponent> ent, ref ComponentAdd args)
    {
        if ((_held || _naveHeld || _holds.Count > 0)
            && (HasComp<WGPilgrimComponent>(ent) || HasComp<WGHoundComponent>(ent) || HasComp<WGOutOfTheDarkComponent>(ent))
            && HasComp<WGCathedralLayerComponent>(Transform(ent).MapUid) && HeldAt(ent))
            EnsureComp<WGHeldComponent>(ent);
    }

    private void OnShot(Entity<WGHeldComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var held = Held;
        var nave = WGCathedralNave.Held(now);
        var over = _holds.RemoveAll(hold => now >= hold.Until) > 0;
        var look = _holds.Count > 0 && now >= _next && _holds.Exists(hold => !hold.Fighters);
        if (held == _held && nave == _naveHeld && !over && !look)
            return;

        if (look)
            _next = WGCathedralTurns.Next(now, Looks);

        // The nave's clock runs all the time, also in the middle of a stroke that somebody rings by hand.
        if (held != _held || nave != _naveHeld && !held)
            _broken.Clear();

        _held = held;
        _naveHeld = nave;
        Refresh();
    }

    /// <summary>Stops those who should stand still now, and lets the others go.</summary>
    private void Refresh()
    {
        var let = EntityQueryEnumerator<WGHeldComponent>();
        while (let.MoveNext(out var uid, out var one))
        {
            if (!one.Blocked && !HeldAt(uid))
                RemCompDeferred<WGHeldComponent>(uid);
        }

        if (!_held && !_naveHeld && _holds.Count == 0)
            return;

        Stop<WGPilgrimComponent>();
        // In mid-stride, all four.
        Stop<WGHoundComponent>();
        Stop<WGOutOfTheDarkComponent>();
    }

    /// <summary>Stops those of one kind who are awake where it is the stroke.</summary>
    private void Stop<T>() where T : IComponent
    {
        var awake = EntityQueryEnumerator<T, ActiveNPCComponent, TransformComponent>();
        while (awake.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (HasComp<WGCathedralLayerComponent>(xform.MapUid) && HeldAt(uid))
                EnsureComp<WGHeldComponent>(uid);
        }
    }
}

using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.World;

/// <summary>Keeps the Shard's discs up to date: chapels, lamps, bell, song and time left.</summary>
public sealed partial class WGCathedralOrbitSystem : EntitySystem
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralMadeEvent>(OnMade);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGCathedralMovedEvent>(OnMoved);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = WGCathedralTurns.Next(_timing.CurTime, Every);
        if (!_world.TryGetGround(out var ground) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        // What isn't heard on its ground isn't heard from its sky.
        var mute = _proto.TryIndex(layer.Feast, out var feast) && feast.Mute;
        Change(sky => sky.Sings, (sky, value) => sky.Sings = value, !mute && !layer.Still && layer.Silent != WGChoirSides.Both);
        Change(sky => sky.Rings, (sky, value) => sky.Rings = value, !mute && layer.Keeps(WGCathedralChapelKind.Belfry));
    }

    /// <summary>Shows a chapel's state on the disc. Roads are in the plan's order, and whole is 0 to 1.</summary>
    public void SetChapel(int road, WGChapelState state, float whole)
    {
        foreach (var sky in Skies())
        {
            if (road < 0 || road >= sky.Comp.Chapels.Count || (sky.Comp.Chapels[road] == state && sky.Comp.Parts[road].Equals(whole)))
                continue;

            sky.Comp.Chapels[road] = state;
            sky.Comp.Parts[road] = whole;
            Dirty(sky);
        }
    }

    /// <summary>Sets how brightly its outermost ring glows, in sixtieths.</summary>
    public void SetLamps(int lit)
    {
        var lamps = (byte) Math.Clamp(lit, 0, 60);
        Change(sky => sky.Lamps, (sky, value) => sky.Lamps = value, lamps);
    }

    /// <summary>Turns every light of its own red, or back.</summary>
    public void SetAlarm(bool rung)
    {
        Change(sky => sky.Alarm, (sky, value) => sky.Alarm = value, rung);
    }

    /// <summary>Puts out the lights of its villages, or lights them.</summary>
    public void SetLampsOut(bool dark)
    {
        Change(sky => sky.LampsOut, (sky, value) => sky.LampsOut = value, dark);
    }

    private void Change<T>(Func<WGCathedralOrbitComponent, T> get, Action<WGCathedralOrbitComponent, T> set, T value) where T : IEquatable<T>
    {
        foreach (var sky in Skies())
        {
            if (get(sky.Comp).Equals(value))
                continue;

            set(sky.Comp, value);
            Dirty(sky);
        }
    }

    /// <summary>Each sky it hangs in: its pocket's, and the sector's while it is up.</summary>
    private List<Entity<WGCathedralOrbitComponent>> Skies()
    {
        var skies = new List<Entity<WGCathedralOrbitComponent>>();
        var query = AllEntityQuery<WGCathedralOrbitComponent>();
        while (query.MoveNext(out var uid, out var sky))
        {
            skies.Add((uid, sky));
        }

        return skies;
    }

    private void OnMade(ref WGCathedralMadeEvent args)
    {
        if (Hang(args.World.Comp.PocketBody) is not { } pocket)
            return;

        pocket.Comp.Home = true;
        pocket.Comp.Since = _timing.CurTime;
        pocket.Comp.Until = args.World.Comp.Next;
        Dirty(pocket);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        var world = args.World.Comp;
        if (world.PocketBody is not { } body || TerminatingOrDeleted(body) || !TryComp<WGCathedralOrbitComponent>(Transform(body).MapUid, out var pocket))
            return;

        switch (world.Phase)
        {
            case WGCathedralPhase.Up when Hang(world.SectorBody) is { } sector:
                sector.Comp.Chapels = new List<WGChapelState>(pocket.Chapels);
                sector.Comp.Parts = new List<float>(pocket.Parts);
                sector.Comp.Lamps = pocket.Lamps;
                sector.Comp.Alarm = pocket.Alarm;
                sector.Comp.LampsOut = pocket.LampsOut;
                sector.Comp.Sings = pocket.Sings;
                sector.Comp.Rings = pocket.Rings;
                sector.Comp.Rose = world.Rose;
                // It leaves the pocket as it comes into the sector.
                pocket.Goes = world.Rose;
                Burn(world, sector.Comp);
                Burn(world, pocket);
                Dirty(sector);
                break;
            case WGCathedralPhase.Sinking when world.SectorBody is { } up && !TerminatingOrDeleted(up) && TryComp<WGCathedralOrbitComponent>(Transform(up).MapUid, out var sinking):
                Burn(world, sinking);
                Burn(world, pocket);
                Dirty(Transform(up).MapUid!.Value, sinking);
                break;
            case WGCathedralPhase.Under:
                if (args.From != WGCathedralPhase.Tolling)
                {
                    RemComp<WGCathedralOrbitComponent>(world.Sector);
                    pocket.Rose = _timing.CurTime;
                    pocket.Goes = null;
                    pocket.Burns = false;
                    pocket.Since = _timing.CurTime;
                }

                pocket.Until = world.Next;
                break;
            default:
                return;
        }

        Dirty(Transform(body).MapUid!.Value, pocket);
    }

    /// <summary>It stays longer, or rises sooner. What is lit of the steeple stays as it is.</summary>
    private void OnMoved(ref WGCathedralMovedEvent args)
    {
        var world = args.World.Comp;
        foreach (var body in new[] { world.PocketBody, world.SectorBody })
        {
            if (body is not { } uid || TerminatingOrDeleted(uid) || Transform(uid).MapUid is not { } map || !TryComp<WGCathedralOrbitComponent>(map, out var sky))
                continue;

            if (world.Phase == WGCathedralPhase.Up)
                Burn(world, sky);
            else
                sky.Until = world.Next;
            Dirty(map, sky);
        }
    }

    /// <summary>Sets a steeple burning down to the minute it sinks, and the world to go with the last of it.</summary>
    private static void Burn(WGCathedralWorldComponent world, WGCathedralOrbitComponent sky)
    {
        sky.Burns = true;
        sky.Since = world.Rose + world.Later;
        sky.Until = world.Sinks;
        if (!sky.Home)
            sky.Goes = world.Sinks - TimeSpan.FromSeconds(WGCathedralOrbit.Leaves);
    }

    /// <summary>Puts it in the sky that a body of it hangs in.</summary>
    private Entity<WGCathedralOrbitComponent>? Hang(EntityUid? body)
    {
        if (body is not { } uid || TerminatingOrDeleted(uid) || Transform(uid).MapUid is not { } map)
            return null;

        var sky = EnsureComp<WGCathedralOrbitComponent>(map);
        sky.At = _transform.GetWorldPosition(uid);
        return (map, sky);
    }
}

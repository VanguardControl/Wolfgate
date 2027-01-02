#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.World;
using Content.Server.GameTicking;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.GameTicking;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Audio.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>A strip of floor that counts as the Cathedral's ground, for tests to set its working parts on.</summary>
public static class CathedralTestGround
{
    public const int Length = 60;

    /// <summary>
    /// Clears what the Cathedral's systems remember, and counts the round from now. The pool deletes entities between tests but keeps
    /// the systems and the clock, and the world's first hour is one of the round.
    /// </summary>
    public static async Task NewRound(TestPair pair)
    {
        await pair.Server.WaitPost(() =>
        {
            pair.Server.EntMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
            typeof(SharedGameTicker).GetProperty(nameof(SharedGameTicker.RoundStartTimeSpan))!
                .SetValue(pair.Server.System<GameTicker>(), pair.Server.ResolveDependency<IGameTiming>().CurTime);
        });
    }

    /// <summary>
    /// Moves both clocks on to a second of the next turn, the third unless another is given. A pair keeps its clock from test to test,
    /// so whether a test met the bell or somebody who walks by would depend on those that ran before it.
    /// </summary>
    public static async Task NewTurn(TestPair pair, double second = 3)
    {
        (TimeSpan, GameTick) began = default;
        await pair.Server.WaitPost(() =>
        {
            var timing = pair.Server.ResolveDependency<IGameTiming>();
            var (time, tick) = timing.TimeBase;
            timing.TimeBase = began = (time + TimeSpan.FromSeconds(WGTimetableLine.Turn + second - timing.CurTime.TotalSeconds % WGTimetableLine.Turn), tick);
        });
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IGameTiming>().TimeBase = began);
    }

    /// <summary>Stands in for the gate on the server's thread: the Shard stays in one phase, with so many people on it. To be deleted afterwards.</summary>
    public static EntityUid Gate(IEntityManager ent, WGCathedralPhase phase, int? crowd)
    {
        var gate = ent.Spawn();
        var world = ent.AddComponent<WGCathedralWorldComponent>(gate);
        typeof(WGCathedralWorldComponent).GetField(nameof(WGCathedralWorldComponent.Phase))!.SetValue(world, phase);
        typeof(WGCathedralWorldComponent).GetField(nameof(WGCathedralWorldComponent.Next))!.SetValue(world, TimeSpan.MaxValue);
        Crowd(ent, gate, crowd);
        return gate;
    }

    /// <summary>Has another number of people be on the Shard, or as many as there are.</summary>
    public static void Crowd(IEntityManager ent, EntityUid gate, int? crowd)
    {
        typeof(WGCathedralWorldComponent).GetField(nameof(WGCathedralWorldComponent.Crowd))!.SetValue(ent.GetComponent<WGCathedralWorldComponent>(gate), crowd);
    }

    /// <summary>
    /// Runs ticks until work that goes on beside them is done: a plan drawn on another thread, a name written to the
    /// database. A busy runner gets three minutes for it.
    /// </summary>
    public static async Task Done(TestPair pair, Func<bool> done, int ticks = 1)
    {
        for (var clock = Stopwatch.StartNew(); !done() && clock.Elapsed < TimeSpan.FromMinutes(3);)
        {
            await Task.Delay(10);
            await pair.RunTicksSync(ticks);
        }
    }

    /// <summary>Whether somebody who walks toward a visitor from this far off gets a body at the next look: near enough for one, and still off a wide screen.</summary>
    public static bool IsComing(Vector2 off)
    {
        return off.Length() is > WGCathedralEyesSystem.Unseen + 3f and < WGTimetableSystem.Near - 2f
               && (MathF.Abs(off.X) > WGCathedralEyesSystem.Across + 3f || MathF.Abs(off.Y) > WGCathedralEyesSystem.Down + 3f);
    }

    /// <summary>Has somebody hold the keys for a way to go, or let go of them. Nobody goes anywhere of their own accord without.</summary>
    public static void Hold(IEntityManager em, EntityUid mob, Vector2 way = default, bool walks = false)
    {
        var held = walks ? MoveButtons.Walk : MoveButtons.None;
        held |= way.X > 0.1f ? MoveButtons.Right : way.X < -0.1f ? MoveButtons.Left : MoveButtons.None;
        held |= way.Y > 0.1f ? MoveButtons.Up : way.Y < -0.1f ? MoveButtons.Down : MoveButtons.None;
        em.GetComponent<InputMoverComponent>(mob).HeldMoveButtons = held;
    }

    /// <summary>
    /// Has a pilgrim, or a beadle, come to a place who had no body before. It is whoever of them walks nearest: in a small world one from
    /// the far side is over its edge from here, and put back at once.
    /// </summary>
    public static EntityUid Bring(IEntityManager em, EntityUid ground, Vector2 at, TimeSpan now, bool beadle = false)
    {
        var people = em.System<WGTimetableSystem>();
        var table = em.GetComponent<WGTimetableComponent>(ground);
        var place = at - em.GetComponent<WGCathedralLayerComponent>(ground).Centre;
        var pilgrims = table.Table!.Beadles;
        var lines = beadle ? Enumerable.Range(pilgrims, WGCathedralTimetable.SquadSize * table.Mustered) : Enumerable.Range(0, pilgrims);
        var line = lines.Where(one => !table.Gone[one] && table.Bodies[one] == null).MinBy(one => (people.Where(table, one, now).At - place).LengthSquared());
        return people.Bring((ground, table), line, new EntityCoordinates(ground, at))!.Value;
    }

    /// <summary>The files of whatever is being heard from a place and is in stereo. A client can't place those, and a debug client stops at the first.</summary>
    public static string[] Misplaced(TestPair pair)
    {
        var files = pair.Server.ResolveDependency<IResourceManager>();
        return pair.Server.EntMan.AllEntities<AudioComponent>().Where(one => !one.Comp.Global).Select(one => one.Comp.FileName).Distinct()
            .Where(file => file.EndsWith(".ogg") && Channels(file) != 1).ToArray();

        // A Vorbis file begins with a packet of its type, its version and its channels.
        int Channels(string file)
        {
            using var stream = files.ContentFileRead(file);
            var head = new byte[64];
            stream.ReadAtLeast(head, head.Length, false);
            return head[head.AsSpan().IndexOf("\u0001vorbis"u8) + 11];
        }
    }

    /// <summary>A lit icon of the Sultan's. From the next tick on the song doesn't carry to whatever is near it.</summary>
    public static EntityUid Icon(IEntityManager em, EntityCoordinates at)
    {
        var icon = em.SpawnAttachedTo("WGSultanIcon", at);
        em.System<WGSultanIconSystem>().SetLit((icon, em.GetComponent<WGSultanIconComponent>(icon)), true);
        return icon;
    }

    /// <summary>Lays one unbroken floor, 60 tiles by 9, from (0, -4).</summary>
    public static EntityUid Create(IEntityManager em, ITileDefinitionManager tiles, MapId map)
    {
        var maps = em.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map);
        var floor = new Tile(tiles["Plating"].TileId);
        var laid = new List<(Vector2i, Tile)>();
        for (var x = 0; x < Length; x++)
        {
            for (var y = -4; y <= 4; y++)
                laid.Add((new Vector2i(x, y), floor));
        }

        maps.SetTiles(grid.Owner, grid.Comp, laid);
        em.AddComponent<WGCathedralGridComponent>(grid.Owner);
        return grid.Owner;
    }

    /// <summary>Sets something down in the middle of a tile.</summary>
    public static EntityUid Put(IEntityManager em, EntityUid grid, string proto, int x, int y)
    {
        return em.SpawnAttachedTo(proto, new EntityCoordinates(grid, new Vector2(x + 0.5f, y + 0.5f)));
    }
}

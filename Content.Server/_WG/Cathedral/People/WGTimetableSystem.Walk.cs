using System.Numerics;
using Content.Server._WG.Numob;
using Content.Server.Carrying;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.Cathedral.People;

/// <summary>Walks those who are in their place, and brings those who have lost it back.</summary>
public sealed partial class WGTimetableSystem : IMobJob
{
    /// <summary>Seconds ahead of its place that a body is walked toward, and the fastest it is ever walked, in tiles a second.</summary>
    private const float Lead = 0.3f, Fastest = 3.4f;

    /// <summary>Tiles from its place at which a body needs no correcting.</summary>
    private const float OnTheMark = 0.1f;

    /// <summary>Tiles and seconds a body may be from its place before it is lost.</summary>
    private const float AstrayBy = 4f;
    private static readonly TimeSpan AstrayFor = TimeSpan.FromSeconds(5);

    /// <summary>The latest somebody walks their line, in seconds, and how much of that they make up for in each.</summary>
    private const double Latest = 12, MakesUp = 0.3;

    /// <summary>Tiles from their place at which they have enough to do to come up to it.</summary>
    private const float Trails = 1.5f;

    /// <summary>How long somebody has to have had nothing on their mind before they go back to their place.</summary>
    private static readonly TimeSpan CalmFor = TimeSpan.FromSeconds(12);

    /// <summary>How long somebody waits who found no spot on their line that they could be at in time.</summary>
    private static readonly TimeSpan LooksAgain = TimeSpan.FromSeconds(4);

    /// <summary>How near ahead somebody standing in the way is walked round, and how far to the side.</summary>
    private const float RoomAhead = 1.6f, StepAside = 0.9f;

    /// <summary>The slowest a lost walker is reckoned to get back to its line, in tiles a second, walls and all.</summary>
    private const float Back = 1.6f;

    private void WalkThem(TimeSpan now, float frameTime)
    {
        var held = _stroke.Held;
        var walkers = EntityQueryEnumerator<WGTimetableWalkerComponent, InputMoverComponent, TransformComponent>();
        while (walkers.MoveNext(out var uid, out var walker, out var mover, out var xform))
        {
            if (xform.MapUid != walker.Ground || !TryComp<WGTimetableComponent>(walker.Ground, out var ground) || ground.Table == null
                || !TryComp<WGCathedralLayerComponent>(walker.Ground, out var layer))
                continue;

            if (HasComp<ActorComponent>(uid))
                continue;

            if (!walker.Lost && HasComp<BeingCarriedComponent>(uid))
                Lose((uid, walker));

            if (walker.Lost)
            {
                if ((walker.Squad < 0 || WGCathedralTimetable.IsPack(walker.Squad)) && !walker.Led)
                    MindTheirPlace((uid, walker), xform, layer, ground, now);
                continue;
            }

            // The table stands still on the stroke, and for nothing else that keeps one of them.
            var stands = now < walker.StandsUntil || _stroke.HeldAt(uid);
            if (!held && ground.Stopped == null && (stands || walker.Off < Trails))
                walker.Behind = stands ? Math.Min(walker.Behind + frameTime, Latest) : Math.Max(walker.Behind - frameTime * MakesUp, 0);

            Walk((uid, walker), mover, xform, layer, ground, now, stands);
        }
    }

    private void Walk(Entity<WGTimetableWalkerComponent> ent, InputMoverComponent mover, TransformComponent xform, WGCathedralLayerComponent layer,
        WGTimetableComponent table, TimeSpan now, bool held)
    {
        var at = _transform.GetWorldPosition(xform) - layer.Centre;
        var place = Where(table, ent.Comp, now);
        var off = ent.Comp.Off = (place.At - at).Length();
        Pose(ent, ent.Comp.Squad < 0 && (now < table.KneelUntil || place.Doing == WGDoing.Kneel && off < 0.8f));

        // Over the edge of the world, with nothing in between.
        if (off > layer.Radius)
        {
            _transform.SetCoordinates(ent, new EntityCoordinates(ent.Comp.Ground, layer.Centre + place.At));
            return;
        }

        if (off <= AstrayBy)
            ent.Comp.Astray = null;
        else if (now - (ent.Comp.Astray ??= now) > AstrayFor)
        {
            Lose(ent);
            return;
        }

        if (held)
        {
            Halt(ent);
            return;
        }

        var ahead = Where(table, ent.Comp, now + TimeSpan.FromSeconds(Lead));
        // In their place they are given the pace of the table itself, so that the same speed isn't sent again every tick.
        var way = ahead.At - (off < OnTheMark ? place.At : at);
        if ((place.Doing != WGDoing.Walk || table.Stopped != null) && way.Length() < 0.12f)
        {
            Halt(ent);
            // Beadles stand with their backs to what they mind.
            var facing = ent.Comp.Squad < 0 ? place.Facing : -place.Facing;
            _face.TryFaceAngle(ent, facing.ToWorldAngle(), xform);
            return;
        }

        ent.Comp.Moving = Step((ent, mover), Round(ent, at, way, place.Facing), ent.Comp.Moving);
    }

    /// <summary>Walks a sleeping body toward a point, called every tick. Returns whether it moves.</summary>
    public bool Step(Entity<InputMoverComponent?> ent, Vector2 way, bool moving)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var speed = Math.Min(way.Length() / Lead, Fastest);
        var most = CompOrNull<MovementSpeedModifierComponent>(ent)?.CurrentWalkSpeed ?? WGTimetableLine.Pace;
        if (speed < 0.05f || most <= 0f)
        {
            if (!moving)
                return false;

            ent.Comp.CurTickWalkMovement = ent.Comp.CurTickSprintMovement = Vector2.Zero;
            var stop = new SpriteMoveEvent(false);
            RaiseLocalEvent(ent, ref stop);
            return false;
        }

        Push((ent, ent.Comp), Vector2.Normalize(way), speed);
        if (moving)
            return true;

        // As steering does: movers that stand still are taken off the list, and this puts them back on it.
        var go = new SpriteMoveEvent(true);
        RaiseLocalEvent(ent, ref go);
        return true;
    }

    /// <summary>Moves a body one way for a tick, running if a walk isn't fast enough. Way has length 1, speed is in tiles a second.</summary>
    public void Push(Entity<InputMoverComponent> ent, Vector2 way, float speed)
    {
        var speeds = CompOrNull<MovementSpeedModifierComponent>(ent);
        var (walk, run) = (speeds?.CurrentWalkSpeed ?? WGTimetableLine.Pace, speeds?.CurrentSprintSpeed ?? Fastest);
        var runs = speed > walk && run > walk;
        var move = way * Math.Min(1f, speed / (runs ? run : walk));
        (ent.Comp.CurTickWalkMovement, ent.Comp.CurTickSprintMovement) = runs ? (Vector2.Zero, move) : (move, Vector2.Zero);
        ent.Comp.LastInputTick = _timing.CurTick;
        ent.Comp.LastInputSubTick = ushort.MaxValue;
    }

    /// <summary>Bends a step to the free side of any player who stands in the way of it, and of anybody who ought to.</summary>
    private Vector2 Round(EntityUid uid, Vector2 at, Vector2 way, Vector2 facing)
    {
        foreach (var (player, spot, ghost) in _near)
        {
            if (!ghost && player != uid)
                way += Aside(spot - at, facing);
        }

        foreach (var spot in _empty)
        {
            way += Aside(spot - at, facing);
        }

        return way;
    }

    /// <summary>How far somebody who walks one way steps to the side for what is so far from them.</summary>
    private static Vector2 Aside(Vector2 off, Vector2 facing)
    {
        var along = Vector2.Dot(off, facing);
        var side = off.X * facing.Y - off.Y * facing.X;
        if (along is < 0f or > RoomAhead || MathF.Abs(side) > StepAside)
            return Vector2.Zero;

        return new Vector2(facing.Y, -facing.X) * ((side > 0f ? -1f : 1f) * (StepAside - MathF.Abs(side)));
    }

    /// <summary>Stands a body still.</summary>
    private void Halt(EntityUid uid)
    {
        if (TryComp<WGTimetableWalkerComponent>(uid, out var walker))
            walker.Moving = Step(uid, Vector2.Zero, walker.Moving);
    }

    /// <summary>Has one of the Shard's own go down on their knees, or get up.</summary>
    public void Pose(EntityUid uid, bool kneeling)
    {
        if (!TryComp<WGPilgrimComponent>(uid, out var pilgrim) || pilgrim.Kneeling == kneeling)
            return;

        pilgrim.Kneeling = kneeling;
        Dirty(uid, pilgrim);
    }

    /// <summary>Puts a walker's own mind to sleep: the timetable moves them.</summary>
    public void Settle(Entity<WGTimetableWalkerComponent> ent)
    {
        ent.Comp.Lost = false;
        ent.Comp.Off = 0;
        ent.Comp.Astray = null;
        ent.Comp.FallIn = null;
        ent.Comp.Called = false;
        ent.Comp.Late = 0;
        ent.Comp.Behind = 0;
        if (TryComp<HTNComponent>(ent, out var htn) && htn.SleepPlayerCheckRangeOverride != NPCSystem.ManualSleepRange)
        {
            ent.Comp.SleepRange = htn.SleepPlayerCheckRangeOverride;
            htn.SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            _npc.SleepNPC(ent, htn);
        }

        SetEyes(ent, ent.Comp.Squad >= 0 || CompOrNull<WGTimetableComponent>(ent.Comp.Ground)?.Awake == true);
    }

    /// <summary>Opens every eye on the world, or has them shut again.</summary>
    public void SetAwake(Entity<WGTimetableComponent> ground, bool awake)
    {
        if (ground.Comp.Awake == awake)
            return;

        ground.Comp.Awake = awake;
        foreach (var body in ground.Comp.Bodies)
        {
            if (TryComp<WGTimetableWalkerComponent>(body, out var walker) && !walker.Lost && walker.Squad < 0)
                SetEyes(body.Value, awake);
        }
    }

    /// <summary>Keeps somebody who has lost their place from going back to it for a while yet.</summary>
    public void Trouble(Entity<WGTimetableWalkerComponent> ent, TimeSpan longer = default)
    {
        ent.Comp.Troubled = _timing.CurTime + longer;
        ent.Comp.FallIn = null;
    }

    /// <summary>Wakes a walker's mind. They leave their line until they have been calm for a while.</summary>
    public void Lose(Entity<WGTimetableWalkerComponent> ent)
    {
        ent.Comp.Troubled = _timing.CurTime;
        ent.Comp.FallIn = null;
        SetEyes(ent, true);
        if (ent.Comp.Lost)
            return;

        Halt(ent);
        ent.Comp.Lost = true;
        Pose(ent, false);
        if (!TryComp<HTNComponent>(ent, out var htn))
            return;

        if (htn.SleepPlayerCheckRangeOverride == NPCSystem.ManualSleepRange)
            htn.SleepPlayerCheckRangeOverride = ent.Comp.SleepRange;
        if (_mobs.IsAlive(ent))
            _npc.WakeNPC(ent, htn);
    }

    /// <summary>Takes a walker out of their line for somebody else to walk, or gives them back their own mind to find it again.</summary>
    public void Guide(Entity<WGTimetableWalkerComponent> ent, bool led)
    {
        if (ent.Comp.Led == led)
            return;

        if (led)
            Lose(ent);
        else
            Trouble(ent);

        ent.Comp.Led = led;
        if (TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent, htn), !led);
    }

    /// <summary>Has a walker leave the timetable for good.</summary>
    public void Release(Entity<WGTimetableWalkerComponent> ent)
    {
        if (TryComp<WGTimetableComponent>(ent.Comp.Ground, out var table) && ent.Comp.Line < table.Gone.Length)
        {
            table.Gone[ent.Comp.Line] = true;
            table.Bodies[ent.Comp.Line] = null;
        }

        RemComp<WGTimetableWalkerComponent>(ent);
    }

    /// <summary>Opens or shuts the eyes of one of the Shard's own.</summary>
    public void SetEyes(EntityUid uid, bool open)
    {
        if (!TryComp<WGPilgrimComponent>(uid, out var pilgrim) || pilgrim.EyesOpen == open)
            return;

        pilgrim.EyesOpen = open;
        Dirty(uid, pilgrim);
    }

    /// <summary>Has somebody who lost their place go to the first point of their line they can reach in time.</summary>
    private void MindTheirPlace(Entity<WGTimetableWalkerComponent> ent, TransformComponent xform, WGCathedralLayerComponent layer, WGTimetableComponent table, TimeSpan now)
    {
        if (!_mobs.IsAlive(ent) || _senses.InContact(ent))
        {
            if (ent.Comp.Troubled < now)
                ent.Comp.Troubled = now;
            ent.Comp.FallIn = null;
            return;
        }

        if (now - ent.Comp.Troubled < CalmFor)
            return;

        // With nobody to see it they needn't walk there.
        if (Nearest(_transform.GetWorldPosition(xform) - layer.Centre) > Far && IsLoose(ent.Comp.Ground, ent))
        {
            Settle(ent);
            PutAway((ent.Comp.Ground, table), ent);
            return;
        }

        var called = ent.Comp.Squad < 0 && now < table.CalledIn;
        if (ent.Comp.Called != called)
        {
            ent.Comp.Called = called;
            ent.Comp.FallIn = null;
            ent.Comp.Late = 0;
        }

        if (called)
        {
            GoHome(ent, _transform.GetWorldPosition(xform) - layer.Centre, layer, table);
            return;
        }

        if (ent.Comp.FallIn is { } spot)
        {
            if (now < ent.Comp.FallInAt)
                return;

            // Their time has come round: they step back in, or were too slow and wait for a later one.
            if (spot.TryDistance(EntityManager, _transform, xform.Coordinates, out var distance) && distance < 1.5f)
            {
                Settle(ent);
                return;
            }

            ent.Comp.Late++;
        }

        var at = _transform.GetWorldPosition(xform) - layer.Centre;
        // The more often they were late, the more time they leave themselves, up to a whole turn of it.
        var pace = Back / (1f + Math.Min(ent.Comp.Late, 6) * 0.7f);
        for (var wait = 4; wait < WGTimetableLine.Turn; wait += 2)
        {
            var place = Where(table, ent.Comp.Line, now + TimeSpan.FromSeconds(wait));
            if (place.Doing == WGDoing.Home || (place.At - at).Length() > (wait - 3) * pace || InShip(table, place.At))
                continue;

            ent.Comp.FallIn = new EntityCoordinates(ent.Comp.Ground, layer.Centre + place.At);
            ent.Comp.FallInAt = now + TimeSpan.FromSeconds(wait);
            ent.Comp.Revision++;
            Pose(ent, false);
            SetEyes(ent, CompOrNull<WGTimetableComponent>(ent.Comp.Ground)?.Awake == true);
            return;
        }

        // Nowhere in the whole turn: they stand a while before they look again.
        ent.Comp.FallIn = null;
        ent.Comp.Troubled = now - CalmFor + LooksAgain;
    }

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGFallInStage>();

    string IMobJob.JobName => "FallIn";
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    MobAbility IMobJob.Requires(EntityUid mob) => MobAbility.Walks;
    string IMobJob.Stage(EntityUid mob) => FallInStage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGTimetableWalkerComponent>(mob)?.Revision ?? 0;
    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage == nameof(WGFallInStage.Wait);

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        return stage == nameof(WGFallInStage.Wait) ? MobJobSystem.Until(FallInStage(mob) != WGFallInStage.Wait) : HTNOperatorStatus.Finished;
    }

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = 0.7f;
        goal = default;
        if (!TryComp<WGTimetableWalkerComponent>(mob, out var walker) || walker is not { Lost: true, FallIn: { } spot })
            return false;

        goal = spot;
        return true;
    }

    private WGFallInStage FallInStage(EntityUid mob)
    {
        if (!TryComp<WGTimetableWalkerComponent>(mob, out var walker) || walker is not { Lost: true, FallIn: { } spot })
            return WGFallInStage.None;

        return spot.TryDistance(EntityManager, _transform, Transform(mob).Coordinates, out var distance) && distance < 1f ? WGFallInStage.Wait : WGFallInStage.Go;
    }
}

using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Server.Pointing.EntitySystems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Mobs;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What a runner is doing.</summary>
public enum WGTellStage : byte
{
    None,
    Run,
    Sit,
}

/// <summary>How news travels: somebody points, and one of those who know runs with it to the nearest beadles, or to the bell.</summary>
public sealed partial class WGCathedralNewsSystem : IMobJob
{
    /// <summary>Tiles from one who points within which the others open their eyes and look, and from which one of them may run.</summary>
    private const float PointsTo = 4f, RunsFrom = 14f;

    /// <summary>Tiles a second a runner makes, the furthest they go to look for beadles, and how near they have to come to tell them.</summary>
    private const float RunPace = 4.2f, LooksWithin = 60f, Tells = 3.5f;

    /// <summary>What it takes to climb to the bell, how often a runner cries out, how long one who was caught stays where they are.</summary>
    private static readonly TimeSpan Climb = TimeSpan.FromSeconds(8), CryEvery = TimeSpan.FromSeconds(6), Shaken = TimeSpan.FromMinutes(5);

    /// <summary>Lines a runner has in <c>news.ftl</c>.</summary>
    private const int Cries = 3;

    [Dependency] private PointingSystem _pointing = default!;
    [Dependency] private WGCathedralKeeperSystem _keepers = default!;

    /// <summary>One lifts an arm. Whoever stands near looks where they point, and one of them runs.</summary>
    private void Point(EntityUid watcher, Entity<WGCathedralVisitorComponent> visitor, TimeSpan now)
    {
        var at = _transform.GetWorldPosition(visitor);
        var from = _transform.GetWorldPosition(watcher);
        Face(watcher, visitor);
        _pointing.PointAt(watcher, Transform(visitor).Coordinates);
        if (Transform(watcher).MapUid is not { } map)
            return;

        // Whoever runs already has somebody else to tell of.
        var known = Suspicion(watcher, visitor);
        (EntityUid? Uid, float Distance) far = HasComp<WGRunnerComponent>(watcher) ? (null, 0f) : (watcher, (from - at).Length());
        var watchers = EntityQueryEnumerator<WGWatcherComponent, WGTimetableWalkerComponent, TransformComponent>();
        while (watchers.MoveNext(out var uid, out var other, out var walker, out var xform))
        {
            if (uid == watcher || walker.Squad >= 0 || xform.MapUid != map || !_mobs.IsAlive(uid) || IsShaken(uid))
                continue;

            var here = _transform.GetWorldPosition(xform);
            if ((here - from).Length() > PointsTo)
                continue;

            other.Known[visitor] = Math.Max(known, other.Known.GetValueOrDefault(visitor));
            other.Pointed.Add(visitor);
            _table.Lose((uid, walker));
            Face(uid, visitor);
            var distance = (here - at).Length();
            if (distance > far.Distance && distance < RunsFrom && !HasComp<WGRunnerComponent>(uid))
                far = (uid, distance);
        }

        if (_alarm.Rung || far.Uid is not { } runs || EntityQuery<WGRunnerComponent>().Any(runner => runner.Visitor == visitor.Owner))
            return;

        // Where they are on the ground, whatever they sit in or stand on there.
        var tell = new WGRunnerComponent { Visitor = visitor, Saw = new EntityCoordinates(map, at), NextCry = now + TimeSpan.FromSeconds(1) };
        if (Bound(runs, tell))
            AddComp(runs, tell);
    }

    /// <summary>Chooses where a runner goes: to the squad they can be at soonest, or to the bell. False if there is neither.</summary>
    private bool Bound(EntityUid runner, WGRunnerComponent tell)
    {
        if (Transform(runner).MapUid is not { } map)
            return false;

        var from = _transform.GetWorldPosition(runner);
        if (_garrison.Soonest(from, RunPace, LooksWithin) is { } squad)
        {
            tell.Squad = squad.Squad;
            Head(tell, new EntityCoordinates(map, squad.At));
            return true;
        }

        tell.Squad = null;
        if (_alarm.Door is not { } door)
            return false;

        Head(tell, door);
        return true;
    }

    private static void Head(WGRunnerComponent tell, EntityCoordinates to)
    {
        if (tell.To.EntityId == to.EntityId && (tell.To.Position - to.Position).LengthSquared() < 9f)
            return;

        tell.To = to;
        tell.Revision++;
    }

    /// <summary>Every runner on their way.</summary>
    private void Run(TimeSpan now, float frameTime)
    {
        var runners = EntityQueryEnumerator<WGRunnerComponent, WGTimetableWalkerComponent, TransformComponent>();
        while (runners.MoveNext(out var uid, out var tell, out var walker, out var xform))
        {
            if (tell.LifeStage > ComponentLifeStage.Running)
                continue;

            _table.Lose((uid, walker));
            if (Stopped((uid, tell), frameTime))
                continue;

            if (tell.Rings is { } rings)
            {
                if (now < rings)
                    continue;

                RemCompDeferred<WGRunnerComponent>(uid);
                // Whether they were heard is for whoever has the rope to say.
                if (_keepers.Taker(WGCathedralChapelKind.Belfry) is { } ringer)
                    _popup.PopupEntity(Loc.GetString("wg-cathedral-post-told"), ringer, ringer, PopupType.LargeCaution);
                else
                    _alarm.Ring(tell.Saw.Position);
                continue;
            }

            if (now >= tell.NextCry && !_stroke.HeldAt(uid))
            {
                tell.NextCry = now + CryEvery;
                _table.Say(uid, Cry(tell.Saw));
                if (!Bound(uid, tell))
                {
                    RemCompDeferred<WGRunnerComponent>(uid);
                    continue;
                }
            }

            var here = _transform.GetWorldPosition(xform);
            if (tell.Squad is { } squad)
            {
                if (_garrison.Where(squad) is not { } there || (there - here).Length() > Tells)
                    continue;

                RemCompDeferred<WGRunnerComponent>(uid);
                _garrison.Tell(squad, tell.Saw.Position);
            }
            else if ((tell.To.Position - here).Length() < Tells)
                tell.Rings = now + Climb;
        }
    }

    private void Face(EntityUid uid, EntityUid at)
    {
        _face.TryFaceCoordinates(uid, _transform.GetWorldPosition(at));
    }

    /// <summary>A runner who falls tells nobody.</summary>
    private void OnRunnerDown(Entity<WGRunnerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            RemCompDeferred<WGRunnerComponent>(ent);
    }

    /// <summary>To take hold of one does as well as standing in their way.</summary>
    private void OnRunnerHeld(Entity<WGRunnerComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            GiveUp(ent, args.PullerUid);
    }

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGTellStage>();

    string IMobJob.JobName => "Tell";
    int IMobJob.Priority => 10;
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    MobAbility IMobJob.Requires(EntityUid mob) => MobAbility.Walks;
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGRunnerComponent>(mob)?.Revision ?? 0;

    string IMobJob.Stage(EntityUid mob)
    {
        if (IsShaken(mob))
            return nameof(WGTellStage.Sit);

        return TryComp<WGRunnerComponent>(mob, out var tell) && tell.Rings == null ? nameof(WGTellStage.Run) : nameof(WGTellStage.None);
    }

    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage == nameof(WGTellStage.Sit);

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        return stage == nameof(WGTellStage.Sit) ? MobJobSystem.Until(!IsShaken(mob)) : HTNOperatorStatus.Finished;
    }

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = 1.5f;
        goal = default;
        if (!TryComp<WGRunnerComponent>(mob, out var tell) || tell.Rings != null || IsShaken(mob))
            return false;

        goal = tell.To;
        return true;
    }
}

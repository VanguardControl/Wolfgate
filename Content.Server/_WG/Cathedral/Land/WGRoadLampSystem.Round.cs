using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>What a lamplighter is doing.</summary>
public enum WGLightStage : byte
{
    None,
    Go,
    Light,
    Sit,
}

/// <summary>The lamplighters. As the hand comes round to a road with lamps out, somebody steps out of their line and lights one after another.</summary>
public sealed partial class WGRoadLampSystem : IMobJob
{
    /// <summary>The most of them on the roads at once, and lines they have in <c>lamps.ftl</c>.</summary>
    private const int MostOut = 2, Lines = 4;

    /// <summary>Tiles from a road's first dark lamp within which somebody sets out, from which they reach one with the pole, and from which they are heard.</summary>
    private const float Calls = 110f, Reaches = 1.8f, Heard = 9f;

    /// <summary>How long it takes to light one, and to get to the next with nobody to see it.</summary>
    private static readonly TimeSpan Kindles = TimeSpan.FromSeconds(2), Between = TimeSpan.FromSeconds(6.5);

    /// <summary>How long somebody has to keep them from it until they give up, and how long they sit there then.</summary>
    private static readonly TimeSpan HoldFor = TimeSpan.FromSeconds(3), SitsFor = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan Breath = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGCathedralRemainsSystem _remains = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGSquadSystem _squads = default!;

    private void InitializeRound()
    {
        SubscribeLocalEvent<WGRoadLighterComponent, ExaminedEvent>((_, _, args) => args.PushMarkup(Loc.GetString("wg-cathedral-lamplighter")));
        SubscribeLocalEvent<MobOfferEvent>(OnOffer);
    }

    /// <summary>When somebody comes to light a road's lamps: as the hand lies over it, at least a breath after the first went out.</summary>
    private static TimeSpan Due(WGRoadLampsComponent lamps, WGLitRoad road, TimeSpan since)
    {
        return WGCathedralBreath.OverNext(road.Road.Index, since + Breath, lamps.Roads.Length);
    }

    /// <summary>Has whoever is nearest step out of their line for each road that is due.</summary>
    private void SendOut(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGRoadLampsComponent lamps, TimeSpan now)
    {
        if (AllOut || _table.CalledIn(ground))
            return;

        foreach (var road in lamps.Roads)
        {
            if (road.Since is not { } since || road.Lighter != null || now < Due(lamps, road, since)
                || lamps.Roads.Count(one => one.Lighter != null) >= MostOut || Lamps(road).FirstOrNull(Waits) is not { } first)
                continue;

            if (_table.CallNear(ground, _transform.GetWorldPosition(first) - layer.Centre, Calls) is not { } uid)
                continue;

            road.Lighter = uid;
            var lighter = EnsureComp<WGRoadLighterComponent>(uid);
            lighter.Road = road.Road.Index;
            var pole = SpawnAttachedTo(lamps.Pole, Transform(uid).Coordinates);
            if (!TakeUp((uid, lighter), pole))
                QueueDel(pole);
            Log.Debug($"{ToPrettyString(uid)} goes to light the lamps of road {road.Road.Index}.");
        }
    }

    /// <summary>Puts the pole into a lamplighter's hand. Where they let go of it, it doesn't lie for good.</summary>
    private bool TakeUp(Entity<WGRoadLighterComponent> ent, EntityUid pole)
    {
        if (!_hands.TryPickupAnyHand(ent, pole, checkActionBlocker: false))
            return false;

        ent.Comp.Pole = pole;
        _remains.Mark(pole);
        return true;
    }

    /// <summary>Every lamplighter on their round.</summary>
    private void SeeToThem(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGRoadLampsComponent lamps, TimeSpan now)
    {
        foreach (var road in lamps.Roads)
        {
            // They may have been deleted with nobody told.
            if (road.Lighter is { } gone && !HasComp<WGRoadLighterComponent>(gone))
                road.Lighter = null;
        }

        var lighters = EntityQueryEnumerator<WGRoadLighterComponent>();
        while (lighters.MoveNext(out var uid, out var lighter))
        {
            if (lighter.LifeStage <= ComponentLifeStage.Running)
                Step((uid, lighter), ground, layer, lamps, now);
        }
    }

    private void Step(Entity<WGRoadLighterComponent> ent, Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGRoadLampsComponent lamps, TimeSpan now)
    {
        var lighter = ent.Comp;
        // The dead have no line any more.
        if (!TryComp<WGTimetableWalkerComponent>(ent, out var walker) || !_mobs.IsAlive(ent) || Transform(ent).MapUid != ground.Owner || AllOut
            || _table.CalledIn(ground) || HasComp<WGRunnerComponent>(ent) || now >= lighter.Sits)
        {
            Dismiss(ent, lamps);
            return;
        }

        _table.Trouble((ent, walker));
        if (lighter.Sits != null)
            return;

        // Whoever stands in front of them on their way keeps them from it.
        var ahead = Stage(ent) == WGLightStage.Go ? _news.InTheWay(ent) : null;
        _stroke.Block(ent, ahead != null);
        if ((CompOrNull<PullableComponent>(ent)?.Puller ?? ahead) is not { } by)
            lighter.Held = null;
        else if (now - (lighter.Held ??= now) >= HoldFor)
        {
            Stop(ent, now);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-lamplighter-stops"), ent, by, PopupType.Medium);
            return;
        }

        if (_stroke.HeldAt(ent))
        {
            lighter.Lights += LookEvery;
            return;
        }

        if (lighter.Lamp is not { } lamp || !Waits(lamp))
        {
            if (!Next(ent, ground, layer, lamps.Roads[lighter.Road]))
                Dismiss(ent, lamps);
            return;
        }

        if (Unseen(ent) && !_table.Seen(_transform.GetMapCoordinates(lamp), WGTimetableSystem.Near))
        {
            // With nobody to see them they need no legs, and only the time it takes.
            if (now < (lighter.Lights ??= now + Between))
                return;

            _transform.SetCoordinates(ent, lighter.Stand);
        }
        else if (!_transform.InRange(Transform(ent).Coordinates, Transform(lamp).Coordinates, Reaches))
        {
            lighter.Lights = null;
            _table.Hasten(ent, lighter.Stand);
            return;
        }
        else if (now < (lighter.Lights ??= now + Kindles))
        {
            _face.TryFaceCoordinates(ent, _transform.GetWorldPosition(lamp));
            return;
        }

        Set((lamp, Comp<WGHandLampComponent>(lamp)), true);
        lighter.Lamp = null;
        lighter.Lights = null;
        if (_random.Prob(0.3f) && _table.Seen(_transform.GetMapCoordinates(ent), Heard))
            _table.Say(ent, Loc.GetString($"wg-cathedral-lamplighter-{_random.Next(Lines) + 1}"));
    }

    /// <summary>Has one of them make for the nearest lamp of their road that is out. False if they all burn.</summary>
    private bool Next(Entity<WGRoadLighterComponent> ent, EntityUid ground, WGCathedralLayerComponent layer, WGLitRoad road)
    {
        var at = _transform.GetWorldPosition(ent);
        var lamp = Lamps(road).Where(Waits).OrderBy(one => (_transform.GetWorldPosition(one) - at).LengthSquared()).FirstOrNull();
        ent.Comp.Lamp = lamp;
        ent.Comp.Lights = null;
        ent.Comp.Revision++;
        if (lamp is not { } next)
            return false;

        // They stand on the road's side of it.
        var spot = _transform.GetWorldPosition(next);
        var way = road.Road.Line[Point(road.Road, spot - layer.Centre)] + layer.Centre - spot;
        ent.Comp.Stand = _squads.Footing(ground, way.LengthSquared() < 1f ? spot + Vector2.UnitX : spot + Vector2.Normalize(way));
        return true;
    }

    /// <summary>They sit down where they are for a while, and the road stays as it is until the hand comes round again.</summary>
    private void Stop(Entity<WGRoadLighterComponent> ent, TimeSpan now)
    {
        _stroke.Block(ent, false);
        ent.Comp.Held = null;
        ent.Comp.Sits = now + SitsFor;
        ent.Comp.Revision++;
        if (TryGet(out _, out var lamps) && lamps.Roads[ent.Comp.Road] is { Since: not null } road)
            road.Since = now;
        _jobs.DropPlan(ent);
        _table.Pose(ent, true);
    }

    /// <summary>They are done with it, and find their line again by themselves.</summary>
    private void Dismiss(Entity<WGRoadLighterComponent> ent, WGRoadLampsComponent lamps)
    {
        _stroke.Block(ent, false);
        if (lamps.Roads[ent.Comp.Road] is { } road && road.Lighter == ent.Owner)
        {
            road.Lighter = null;
            // One who was kept from finishing leaves the rest for the next time round.
            if (road.Since != null)
                road.Since = _timing.CurTime;
        }

        if (ent.Comp.Pole is { } pole && _hands.IsHolding(ent.Owner, pole))
            QueueDel(pole);
        if (_mobs.IsAlive(ent))
            _table.Pose(ent, false);
        RemCompDeferred<WGRoadLighterComponent>(ent);
    }

    /// <summary>Something put into their hand does as well as standing in their way. With a staff in the other they put the pole down for it.</summary>
    private void OnOffer(ref MobOfferEvent args)
    {
        if (args.Handled || !TryComp<WGRoadLighterComponent>(args.Mob, out var lighter) || lighter.Sits != null)
            return;

        var down = !_hands.TryGetEmptyHand(args.Mob, out _) && lighter.Pole is { } pole && _hands.TryDrop(args.Mob, pole, checkActionBlocker: false);
        if (!_hands.TryPickupAnyHand(args.Mob, args.Item))
        {
            if (down)
                TakeUp((args.Mob, lighter), lighter.Pole!.Value);
            return;
        }

        args.Handled = true;
        Stop((args.Mob, lighter), _timing.CurTime);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-lamplighter-given"), args.Mob, args.Giver, PopupType.Medium);
    }

    private bool Unseen(EntityUid uid) => !_table.Seen(_transform.GetMapCoordinates(uid), WGTimetableSystem.Near);

    private WGLightStage Stage(EntityUid mob)
    {
        if (!TryComp<WGRoadLighterComponent>(mob, out var lighter))
            return WGLightStage.None;

        if (lighter.Sits != null)
            return WGLightStage.Sit;

        if (lighter.Lamp is not { } lamp || TerminatingOrDeleted(lamp))
            return WGLightStage.None;

        return _transform.InRange(Transform(mob).Coordinates, Transform(lamp).Coordinates, Reaches) ? WGLightStage.Light : WGLightStage.Go;
    }

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGLightStage>();

    string IMobJob.JobName => "Light";
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    MobAbility IMobJob.Requires(EntityUid mob) => MobAbility.Walks;
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGRoadLighterComponent>(mob)?.Revision ?? 0;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage is nameof(WGLightStage.Light) or nameof(WGLightStage.Sit);

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        return stage is nameof(WGLightStage.Light) or nameof(WGLightStage.Sit)
            ? MobJobSystem.Until(Stage(mob).ToString() != stage)
            : HTNOperatorStatus.Finished;
    }

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = 0.6f;
        goal = default;
        if (!TryComp<WGRoadLighterComponent>(mob, out var lighter) || lighter.Sits != null || lighter.Lamp == null)
            return false;

        goal = lighter.Stand;
        return true;
    }
}

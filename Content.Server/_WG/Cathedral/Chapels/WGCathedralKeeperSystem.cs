using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Chapels;

/// <summary>What a keeper is doing about it.</summary>
public enum WGKeepStage : byte
{
    None,
    Go,
    Keep,
    Sit,
    Leave,
}

/// <summary>The chapels' keepers. Pulling one away stops their work, and a pilgrim replaces them when the hand next passes.</summary>
public sealed partial class WGCathedralKeeperSystem : EntitySystem, IMobJob
{
    /// <summary>How many more come in one rising.</summary>
    public const int MostCome = 6;

    /// <summary>Lines each keeper has in <c>chapels.ftl</c>.</summary>
    private const int Lines = 4;

    /// <summary>Tiles from a chapel within which somebody on the road is sent for, and from which a keeper is heard.</summary>
    private const float Fetches = 110f, Heard = 9f;

    /// <summary>Tiles from a stair at which somebody is at its foot, and from their post at which one who comes to it has arrived.</summary>
    private const float Foot = 1.3f, There = 2f;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5), HoldFor = TimeSpan.FromSeconds(5), SitsFor = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Breath = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    /// <summary>The least and most seconds a keeper stays at one station of their round.</summary>
    private const float StaysLeast = 7f, StaysMost = 14f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChapelsReadyEvent>(OnReady);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<MobOfferEvent>(OnOffer);
    }

    private void OnReady(ref WGChapelsReadyEvent args)
    {
        var (ground, chapels) = args;
        foreach (var chapel in chapels.Chapels)
        {
            // What they go round to besides their own place: the gates of the pens, the biers, the doors of the cells.
            var stations = WGCathedralChapelSystem.Places(ground.Comp, chapel.Kind, WGCathedralPostKind.Station).OrderBy(place => place.Number).Select(At).ToList();
            foreach (var place in WGCathedralChapelSystem.Places(ground.Comp, chapel.Kind, WGCathedralPostKind.Keeper))
            {
                var round = new List<EntityCoordinates> { At(place) };
                round.AddRange(stations);
                chapel.Posts.Add(new WGChapelPost { Round = round, Left = _timing.CurTime });
            }
        }

        Fill(ground, chapels);
    }

    /// <summary>The middle of a marked place's tile.</summary>
    private EntityCoordinates At(WGCathedralPost place)
    {
        return _maps.GridTileToLocal(place.Grid, Comp<MapGridComponent>(place.Grid), place.Tile);
    }

    /// <summary>Puts somebody at every empty post of the chapels the Choir have, with nobody there to see it.</summary>
    private void Fill(Entity<WGCathedralLandComponent> ground, WGCathedralChapelsComponent chapels)
    {
        chapels.Replacements = MostCome;
        foreach (var chapel in chapels.Chapels)
        {
            for (var i = 0; i < chapel.Posts.Count; i++)
            {
                var index = i;
                _chores.Add(ground, land => Fill(land, chapel, index));
            }
        }
    }

    private void Fill(EntityUid ground, WGCathedralChapel chapel, int index)
    {
        var post = chapel.Posts[index];
        if (chapel.State != WGChapelState.Stands || post.Keeper != null || post.Coming != null || !TryComp<WGTimetableComponent>(ground, out var table))
            return;

        var uid = _table.MakePilgrim((ground, table), _random.Next(100000), post.Round[0]);
        Engage(uid, chapel, index, WGKeeping.Keeps);
    }

    /// <summary>Gives somebody a post.</summary>
    private void Engage(EntityUid uid, WGCathedralChapel chapel, int index, WGKeeping state)
    {
        var keeper = EnsureComp<WGCathedralKeeperComponent>(uid);
        (keeper.Kind, keeper.Post, keeper.State, keeper.Station) = (chapel.Kind, index, state, 0);
        keeper.Until = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(StaysLeast, StaysMost));
        keeper.Revision++;
        _meta.SetEntityName(uid, Loc.GetString($"wg-cathedral-keeper-{Name(chapel.Kind)}"));
        var post = chapel.Posts[index];
        if (state == WGKeeping.Keeps)
            (post.Keeper, post.Coming) = (uid, null);
        else
            post.Coming = uid;
    }

    private static string Name(WGCathedralChapelKind kind) => kind.ToString().ToLowerInvariant();

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        if (!_chapels.TryGet(out var ground, out var chapels))
            return;

        var keepers = EntityQueryEnumerator<WGCathedralKeeperComponent>();
        while (keepers.MoveNext(out var uid, out var keeper))
        {
            var chapel = chapels.Chapels.FirstOrDefault(one => one.Kind == keeper.Kind);
            if (chapel == null)
                continue;

            if (!_mobs.IsAlive(uid))
            {
                Vacate(chapel, uid, now);
                RemCompDeferred<WGCathedralKeeperComponent>(uid);
                continue;
            }

            Step((uid, keeper), ground, chapel, now);
        }

        MindTaken();

        foreach (var chapel in chapels.Chapels)
        {
            for (var i = 0; i < chapel.Posts.Count; i++)
            {
                var post = chapel.Posts[i];
                // Whoever was there may have been deleted with nobody told.
                if (post.Keeper is { } gone && !HasComp<WGCathedralKeeperComponent>(gone) && !HasComp<WGTookPostComponent>(gone))
                    Vacate(chapel, gone, now);
                if (post.Coming is { } lost && !HasComp<WGCathedralKeeperComponent>(lost))
                    Vacate(chapel, lost, now);
                if (chapel.State == WGChapelState.Stands && post.Keeper == null && post.Coming == null && chapels.Replacements > 0)
                    Send(ground, chapels, chapel, i, now);
            }
        }
    }

    /// <summary>A post is empty from now on.</summary>
    private static void Vacate(WGCathedralChapel chapel, EntityUid uid, TimeSpan now)
    {
        foreach (var post in chapel.Posts)
        {
            if (post.Keeper == uid)
                (post.Keeper, post.Left) = (null, now);
            if (post.Coming == uid)
                (post.Coming, post.Left) = (null, now);
        }
    }

    /// <summary>When an empty post is filled: as the hand is over the chapel, at least a breath after it was left.</summary>
    private static TimeSpan Due(WGCathedralChapelsComponent chapels, WGCathedralChapel chapel, WGChapelPost post)
    {
        return WGCathedralBreath.OverNext(chapel.Road, post.Left + Breath, chapels.Chapels.Count);
    }

    /// <summary>A breath before the hand comes round somebody steps out of their line and sets off for the empty post.</summary>
    private void Send(Entity<WGCathedralLandComponent> ground, WGCathedralChapelsComponent chapels, WGCathedralChapel chapel, int index, TimeSpan now)
    {
        var post = chapel.Posts[index];
        if (now < Due(chapels, chapel, post) - Breath || !_table.TryGetTable(out var found) || found.Value.Owner != ground.Owner
            || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        var table = found.Value;
        var from = _transform.ToMapCoordinates(chapel.Centre).Position - layer.Centre;
        if (_table.TakeNear(table, from, Fetches) is not { } uid)
            return;

        chapels.Replacements--;
        Engage(uid, chapel, index, WGKeeping.Coming);
        Log.Debug($"{ToPrettyString(uid)} goes to the {chapel.Kind}; {chapels.Replacements} more will.");
    }

    private void Step(Entity<WGCathedralKeeperComponent> ent, Entity<WGCathedralLandComponent> ground, WGCathedralChapel chapel, TimeSpan now)
    {
        var keeper = ent.Comp;
        var post = chapel.Posts[keeper.Post];
        Climb(ent);
        if (keeper.State is WGKeeping.Keeps or WGKeeping.Coming)
        {
            if (chapel.State != WGChapelState.Stands)
            {
                Stop(ent, chapel, now);
                return;
            }

            // Whoever stands in front of one who is on the way somewhere keeps them from it, but not on the last steps to their post.
            var arrives = keeper.State == WGKeeping.Coming && Within(ent, post.Round[0], There);
            var ahead = !arrives && KeepStage(ent) == WGKeepStage.Go ? _news.InTheWay(ent) : null;
            _stroke.Block(ent, ahead != null);
            if ((CompOrNull<PullableComponent>(ent)?.Puller ?? ahead) is not { } by)
                keeper.Held = null;
            else if (now - (keeper.Held ??= now) >= HoldFor)
            {
                Stop(ent, chapel, now);
                _popup.PopupEntity(Loc.GetString("wg-cathedral-keeper-stops"), ent, by, PopupType.Medium);
                return;
            }
        }

        switch (keeper.State)
        {
            case WGKeeping.Coming:
                Hasten(ent, post.Round[0]);
                if (now < Due(Comp<WGCathedralChapelsComponent>(ground), chapel, post) - TimeSpan.FromSeconds(2))
                    return;

                // With nobody to see them they need no legs.
                if (!Within(ent, post.Round[0], There) && Unseen(ent) && Unseen(post.Round[0]))
                    _transform.SetCoordinates(ent, post.Round[0]);
                if (!Within(ent, post.Round[0], There))
                    return;

                keeper.State = WGKeeping.Keeps;
                keeper.Until = now;
                (post.Keeper, post.Coming) = (ent, null);
                return;

            case WGKeeping.Keeps:
                // One goes down on the bellows as the world breathes out, and up as it breathes in.
                if (chapel.Kind == WGCathedralChapelKind.OrganLoft)
                    _table.Pose(ent, Within(ent, post.Round[0], 1f) && WGCathedralBreath.Wind(WGCathedralBreath.At(now)) > 0.02f);
                if (now < keeper.Until)
                    return;

                keeper.Until = now + TimeSpan.FromSeconds(_random.NextFloat(StaysLeast, StaysMost));
                if (post.Round.Count > 1)
                {
                    keeper.Station = (keeper.Station + 1) % post.Round.Count;
                    keeper.Revision++;
                }

                if (_random.Prob(0.4f) && Hearers(ent, Heard))
                    _table.Say(ent, Loc.GetString($"wg-cathedral-keeper-{Name(chapel.Kind)}-{_random.Next(Lines) + 1}"));
                return;

            case WGKeeping.Sits when now >= keeper.Until:
                // It wasn't theirs, and stays where they sat.
                if (keeper.Given is { } given)
                    _hands.TryDrop(ent.Owner, given, checkActionBlocker: false);
                GoHome(ent, ground);
                return;

            case WGKeeping.Leaves when Unseen(ent):
                QueueDel(ent);
                return;
        }
    }

    private void GoHome(Entity<WGCathedralKeeperComponent> ent, Entity<WGCathedralLandComponent> ground)
    {
        _stroke.Block(ent, false);
        ent.Comp.State = WGKeeping.Leaves;
        ent.Comp.Home = Village(ground, ent);
        ent.Comp.Revision++;
        _table.Pose(ent, false);
        _table.SetEyes(ent, true);
    }

    /// <summary>Sends somebody back who was on their way to a post. They still count among those who can come.</summary>
    private void SendHome(Entity<WGCathedralKeeperComponent> ent, WGCathedralChapel chapel)
    {
        Vacate(chapel, ent, _timing.CurTime);
        if (!_chapels.TryGet(out var ground, out var chapels))
            return;

        chapels.Replacements++;
        GoHome(ent, ground);
    }

    /// <summary>Has a keeper let go of what they keep. They sit down for a minute, and then go away.</summary>
    private void Stop(Entity<WGCathedralKeeperComponent> ent, WGCathedralChapel chapel, TimeSpan now)
    {
        _stroke.Block(ent, false);
        ent.Comp.State = WGKeeping.Sits;
        ent.Comp.Until = now + SitsFor;
        ent.Comp.Held = null;
        ent.Comp.Revision++;
        Vacate(chapel, ent, now);
        _jobs.DropPlan(ent);
        _table.Pose(ent, true);
        Log.Info($"{ToPrettyString(ent)} has stopped keeping the {chapel.Kind}.");
    }

    /// <summary>Something put into a keeper's hand does as well as a hand on their arm.</summary>
    private void OnOffer(ref MobOfferEvent args)
    {
        if (args.Handled || !TryComp<WGCathedralKeeperComponent>(args.Mob, out var keeper) || keeper.State is not (WGKeeping.Keeps or WGKeeping.Coming)
            || !_chapels.TryGet(keeper.Kind, out _, out var chapel))
            return;

        args.Handled = _hands.TryPickupAnyHand(args.Mob, args.Item);
        if (!args.Handled)
            return;

        keeper.Given = args.Item;
        Stop((args.Mob, keeper), chapel, _timing.CurTime);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-keeper-given"), args.Mob, args.Giver, PopupType.Medium);
    }

    /// <summary>With the chapel broken or turned there is nothing left to keep. Taken back, it waits for the hand.</summary>
    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.From == args.Chapel.State || args.Chapel.State != WGChapelState.Stands)
            return;

        foreach (var post in args.Chapel.Posts)
        {
            post.Left = _timing.CurTime - Breath;
        }
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under && args.From != WGCathedralPhase.Tolling && _chapels.TryGet(out var ground, out var chapels))
            Fill(ground, chapels);
    }

    /// <summary>The middle of the village nearest to somebody.</summary>
    public EntityCoordinates? Village(Entity<WGCathedralLandComponent> ground, EntityUid uid)
    {
        if (ground.Comp.Plan is not { } plan || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return null;

        var at = _transform.GetWorldPosition(uid) - layer.Centre;
        var village = plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Village)
            .OrderBy(site => ((Vector2) site.Heart - at).LengthSquared())
            .Select(site => (Vector2?) site.Heart)
            .FirstOrDefault();
        return village is { } heart ? _squads.Footing(ground, layer.Centre + heart) : null;
    }

    private bool Within(EntityUid uid, EntityCoordinates to, float range)
    {
        return _transform.InRange(Transform(uid).Coordinates, to, range);
    }

    private bool Hearers(EntityUid uid, float range)
    {
        return _table.Seen(_transform.GetMapCoordinates(uid), range);
    }

    private bool Unseen(EntityUid uid) => !_table.Seen(_transform.GetMapCoordinates(uid), WGTimetableSystem.Near);

    private bool Unseen(EntityCoordinates at) => !_table.Seen(_transform.ToMapCoordinates(at), WGTimetableSystem.Near);

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<WGKeepStage>();

    string IMobJob.JobName => "Keep";
    MobJobCategory IMobJob.Category => MobJobCategory.Duty;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    MobAbility IMobJob.Requires(EntityUid mob) => MobAbility.Walks;
    int IMobJob.Revision(EntityUid mob) => CompOrNull<WGCathedralKeeperComponent>(mob)?.Revision ?? 0;
    string IMobJob.Stage(EntityUid mob) => KeepStage(mob).ToString();
    bool IMobJob.CanActInPlace(EntityUid mob, string stage) => stage is nameof(WGKeepStage.Keep) or nameof(WGKeepStage.Sit);

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        return stage is nameof(WGKeepStage.Keep) or nameof(WGKeepStage.Sit)
            ? MobJobSystem.Until(KeepStage(mob).ToString() != stage)
            : HTNOperatorStatus.Finished;
    }

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = 0.6f;
        goal = default;
        if (!TryComp<WGCathedralKeeperComponent>(mob, out var keeper) || Station(keeper) is not { } to)
            return false;

        goal = to;
        if (_transform.GetMap(to) == Transform(mob).MapUid)
            return true;

        if (Stair(mob, keeper.Kind) is not { } stair)
            return false;

        (goal, range) = (stair, Foot);
        return true;
    }

    /// <summary>Brings somebody whom nobody sees to the edge of what is seen from where they are going. From there they walk.</summary>
    private void Hasten(Entity<WGCathedralKeeperComponent> ent, EntityCoordinates to)
    {
        if (Transform(ent).MapUid is not { } map || !Unseen(ent))
            return;

        if (_transform.GetMap(to) != map)
        {
            if (Stair(ent, ent.Comp.Kind) is not { } stair)
                return;

            // Nobody is on this floor, so their minds are asleep and they would never walk to it.
            if (Unseen(stair))
            {
                _transform.SetCoordinates(ent, stair);
                return;
            }

            to = stair;
        }

        _table.Hasten(ent, to);
    }

    /// <summary>The stair of a chapel, on the floor somebody is on.</summary>
    private EntityCoordinates? Stair(EntityUid mob, WGCathedralChapelKind kind)
    {
        if (!_chapels.TryGet(kind, out var ground, out _) || Transform(mob).MapUid is not { } map)
            return null;

        foreach (var place in WGCathedralChapelSystem.Places(ground.Comp, kind, WGCathedralPostKind.Stair))
        {
            return new EntityCoordinates(map, _transform.ToMapCoordinates(At(place)).Position);
        }

        return null;
    }

    /// <summary>Takes somebody at the foot or the head of a stair to its other end, if that is where they are going. No path leads there.</summary>
    private void Climb(Entity<WGCathedralKeeperComponent> ent)
    {
        if (Station(ent) is not { } to || _transform.GetMap(to) == Transform(ent).MapUid || Stair(ent, ent.Comp.Kind) is not { } stair
            || !Within(ent, stair, Foot + 0.4f))
            return;

        var from = _transform.ToMapCoordinates(stair).Position;
        var way = _transform.ToMapCoordinates(to).Position - from;
        _transform.SetCoordinates(ent, _squads.Footing(to.EntityId, from + (way.LengthSquared() > 0.01f ? Vector2.Normalize(way) * 1.4f : Vector2.UnitX)));
        ent.Comp.Revision++;
    }

    /// <summary>Where a keeper wants to be.</summary>
    private EntityCoordinates? Station(WGCathedralKeeperComponent keeper)
    {
        if (keeper.State == WGKeeping.Leaves)
            return keeper.Home;

        return keeper.State != WGKeeping.Sits && _chapels.TryGet(keeper.Kind, out _, out var chapel) && keeper.Post < chapel.Posts.Count
            ? chapel.Posts[keeper.Post].Round[keeper.Station]
            : null;
    }

    private WGKeepStage KeepStage(EntityUid mob)
    {
        if (!TryComp<WGCathedralKeeperComponent>(mob, out var keeper))
            return WGKeepStage.None;

        if (keeper.State == WGKeeping.Sits)
            return WGKeepStage.Sit;

        if (Station(keeper) is not { } to)
            return WGKeepStage.None;

        var there = Within(mob, to, 0.9f);
        return keeper.State == WGKeeping.Leaves ? there ? WGKeepStage.None : WGKeepStage.Leave : there ? WGKeepStage.Keep : WGKeepStage.Go;
    }
}

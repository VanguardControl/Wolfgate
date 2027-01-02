using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Crypts;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Memory;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Strangers;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat;
using Content.Shared.Inventory;
using Content.Shared.Station;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Dissenters;

/// <summary>
/// Where they live until somebody asks them along: a room behind a shelf in each passage, one out by the lone well, and one at the altar of
/// each chapel that was turned last round.
/// </summary>
public sealed partial class WGDissenterSystem
{
    /// <summary>How many of them know where a box stands, and how many steps before a door of theirs an arrow points to it.</summary>
    private const int Know = 2, Before = 8;

    /// <summary>How many of them have something of their own to say about who they were.</summary>
    private const int Pasts = 4;

    /// <summary>Tiles from which somebody hears one of them hum, and seconds between two times.</summary>
    private const float Hears = 9f, HumSoonest = 14f, HumLatest = 26f;

    private static readonly EntProtoId Hidden = "WGMobDissenter", OnTheRoad = "WGMobDissenterRoad";
    private static readonly EntProtoId Arrow = "WGCathedralMarkArrow", Safe = "WGCathedralMarkSafe";
    private static readonly ProtoId<Content.Shared.Roles.StartingGearPrototype> Soot = "WGPilgrimGearSoot";

    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStationSpawningSystem _gear = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralMemorySystem _memory = default!;
    [Dependency] private WGSquadSystem _squads = default!;

    private readonly List<(EntityUid Who, EntityUid By)> _joins = new();

    private void InitializeHides()
    {
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGInHidingComponent, WGStrangerNodeEvent>(OnTold);
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        if (args.Ground.Comp.Plan is not { } plan)
            return;

        var land = args.Ground.Comp;
        var hides = EnsureComp<WGHidesComponent>(args.Ground).Hides;
        hides.Clear();
        foreach (var post in land.Posts.Where(post => post.Building == nameof(WGCathedralSiteKind.Hide) && post.Kind == WGCathedralPostKind.Keeper))
        {
            hides.Add(new WGHide { At = new EntityCoordinates(post.Grid, post.Tile + new Vector2(0.5f, 0.5f)), Road = false });
        }

        if (plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Well).Select(site => (Vector2i?) site.Heart).FirstOrDefault() is { } well)
            hides.Add(new WGHide { At = _squads.Footing(args.Ground, land.Origin + well + new Vector2(2.5f, -1.5f)), Road = true });

        foreach (var kind in _memory.Last?.Turned ?? new())
        {
            if (WGCathedralChapelSystem.Places(land, kind, WGCathedralPostKind.Altar).FirstOrDefault().Entity is { } altar && Transform(altar).MapUid is { } map)
                hides.Add(new WGHide { At = _squads.Footing(map, _transform.GetWorldPosition(altar)), Road = true });
        }

        _chores.Add(args.Ground, ground => Mark(ground, plan));
        Fill(args.Ground, hides);
    }

    /// <summary>Those who have gone home aren't there the next time. Others are.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Up && _world.TryGetGround(out var ground) && TryComp<WGHidesComponent>(ground, out var hides))
            Fill(ground.Value, hides.Hides);
    }

    private void Fill(Entity<WGCathedralLandComponent> ground, List<WGHide> hides)
    {
        for (var i = 0; i < hides.Count; i++)
        {
            var (hide, number) = (hides[i], i);
            _chores.Add(ground, land => Fill(land, hide, number));
        }
    }

    private void Fill(EntityUid ground, WGHide hide, int number)
    {
        if (hide.Who is { } who && !TerminatingOrDeleted(who) && _mobs.IsAlive(who) && HasComp<WGInHidingComponent>(who) || TerminatingOrDeleted(hide.At.EntityId)
            || !TryComp<WGTimetableComponent>(ground, out var table))
            return;

        var one = _table.MakePilgrim((ground, table), _random.Next(100000), hide.At, hide.Road ? OnTheRoad : Hidden);
        // Whoever is awake wears soot, and nobody else does.
        foreach (var slot in new[] { "outerClothing", "head" })
        {
            if (_inventory.TryGetSlotEntity(one, slot, out var worn))
                Del(worn.Value);
        }

        _gear.EquipStartingGear(one, _proto.Index(Soot));
        _table.SetEyes(one, true);
        EnsureComp<WGInHidingComponent>(one).Number = number;
        hide.Who = one;
    }

    /// <summary>The signs they scratch for those who come after: beside each door of theirs, and from the nearest road to the torn chapel.</summary>
    private void Mark(Entity<WGCathedralLandComponent> ground, WGCathedralPlan plan)
    {
        var origin = ground.Comp.Origin;
        if (ground.Comp.Below is { } below)
        {
            foreach (var room in plan.CryptSites.Where(site => site.Kind == WGCathedralSiteKind.Hide))
            {
                var (down, right) = (WGCathedralPlanner.Turn(Vector2i.Down, room.Quarter), WGCathedralPlanner.Turn(Vector2i.Right, room.Quarter));
                var door = room.Heart + down * (room.Map!.Size.Y / 2);
                var beside = plan.Crypts.GetValueOrDefault(door + down + right) == WGCathedralCell.Passage ? door + down + right : door + down;
                Put(Safe, new EntityCoordinates(below, origin + beside + new Vector2(0.5f, 0.5f)), null);
                // And from either way along the passage.
                foreach (var tile in Ways(plan, door + down, Before))
                {
                    Put(Arrow, new EntityCoordinates(below, origin + tile + new Vector2(0.5f, 0.5f)), door - tile);
                }
            }
        }

        if (!plan.Sites.Any(site => site.Kind == WGCathedralSiteKind.Torn))
            return;

        var torn = plan.Sites.First(site => site.Kind == WGCathedralSiteKind.Torn).Heart;
        var road = plan.Roads.SelectMany(one => one.Line).MinBy(point => (point - torn).LengthSquared());
        var way = new Vector2(torn.X, torn.Y) - road;
        for (var i = 1; i < 6; i++)
        {
            var at = origin + road + way * i / 6f;
            if (_squads.IsClear(ground, at))
                Put(Arrow, new EntityCoordinates(ground, at), way);
        }
    }

    /// <summary>The tiles of a passage so many steps from one of them, one each way.</summary>
    private static IEnumerable<Vector2i> Ways(WGCathedralPlan plan, Vector2i from, int steps)
    {
        var been = new HashSet<Vector2i> { from };
        var edge = new List<Vector2i> { from };
        for (var i = 0; i < steps; i++)
        {
            var next = new List<Vector2i>();
            foreach (var tile in edge)
            {
                foreach (var side in new[] { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right })
                {
                    if (plan.Crypts.GetValueOrDefault(tile + side) == WGCathedralCell.Passage && been.Add(tile + side))
                        next.Add(tile + side);
                }
            }

            edge = next;
        }

        if (edge.Count == 0)
            yield break;

        var one = edge[0];
        yield return one;
        var other = edge.MaxBy(tile => (tile - one).LengthSquared);
        if ((other - one).Length > steps)
            yield return other;
    }

    private void Put(EntProtoId sign, EntityCoordinates at, Vector2? toward)
    {
        var mark = SpawnAttachedTo(sign, at);
        // An arrow points up.
        if (toward is { } way)
            _transform.SetLocalRotation(mark, new Angle(Math.Atan2(way.Y, way.X) - Math.PI / 2));
    }

    private void UpdateHides(TimeSpan now)
    {
        foreach (var (who, by) in _joins)
        {
            if (TerminatingOrDeleted(who) || TerminatingOrDeleted(by))
                continue;

            RemComp<WGStrangerComponent>(who);
            RemComp<WGInHidingComponent>(who);
            Free(who, by, null);
        }

        _joins.Clear();
        var all = EntityQueryEnumerator<WGInHidingComponent>();
        while (all.MoveNext(out var uid, out var hidden))
        {
            if (!hidden.Hums || now < hidden.NextHum || !_mobs.IsAlive(uid))
                continue;

            hidden.NextHum = now + TimeSpan.FromSeconds(_random.NextFloat(HumSoonest, HumLatest));
            // It is so that nobody notices them, and on an evening when nobody sings everybody would.
            if (_feasts.On?.Mute != true && _table.IsNear(uid, Hears))
                _chat.TrySendInGameICMessage(uid, Loc.GetString("wg-cathedral-dissenter-hums"), InGameICChatType.Emote, ChatTransmitRange.GhostRangeLimit,
                    hideLog: true, checkRadioPrefix: false, ignoreActionBlocker: true);
        }
    }

    /// <summary>What they say that depends on how things are, and what they do about it.</summary>
    private void OnTold(Entity<WGInHidingComponent> ent, ref WGStrangerNodeEvent args)
    {
        switch (args.Node)
        {
            case "way":
                args.Line = Way(ent);
                break;
            case "held":
                args.Line = Held();
                break;
            case "who" when ent.Comp.Number % Pasts is > 0 and var past:
                args.Line = Loc.GetString($"wg-cathedral-dissenter-who-{past}");
                break;
            case "box":
                args.Line = Box(ent);
                break;
            case "come" when !_world.Belongs(args.User):
                _joins.Add((ent, args.User));
                break;
        }
    }

    /// <summary>Where one who has been taken back is walked to: the nearest village, or else the nearest chapel.</summary>
    private EntityCoordinates? HomeOf(EntityUid uid)
    {
        if (!_world.TryGetGround(out var ground) || ground.Value.Comp.Plan is not { } plan || Transform(uid).MapUid != ground.Value.Owner)
            return null;

        var at = _transform.GetWorldPosition(uid) - ground.Value.Comp.Origin;
        var homes = plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Village).Select(site => (Vector2) site.Heart).ToList();
        if (homes.Count == 0)
            homes.AddRange(plan.Chapels.Select(chapel => (Vector2) chapel.Centre));

        return homes.Count == 0 ? null : _squads.Footing(ground.Value, ground.Value.Comp.Origin + homes.MinBy(home => (home - at).LengthSquared()) + new Vector2(2.5f, 0.5f));
    }

    private string Way(EntityUid uid)
    {
        if (!_world.TryGetGround(out var ground) || ground.Value.Comp.Plan is not { } plan || !plan.Sites.Any(site => site.Kind == WGCathedralSiteKind.Torn))
            return Loc.GetString("wg-cathedral-dissenter-way-none");

        var torn = plan.Sites.First(site => site.Kind == WGCathedralSiteKind.Torn).Heart;
        return Loc.GetString("wg-cathedral-dissenter-way", ("side", Side(ground.Value.Comp.Origin + torn - _transform.GetWorldPosition(uid))));
    }

    private string Held()
    {
        var held = EntityQueryEnumerator<WGCathedralPrisonerComponent>();
        while (held.MoveNext(out _, out var prisoner))
        {
            if (!_world.TryGetGround(out var ground) || !TryComp<WGCathedralCellsComponent>(ground, out var cells)
                || cells.Cells.FirstOrDefault(cell => cell.Index == prisoner.Cell) is not { } theirs)
                continue;

            var middle = Vector2.Zero;
            foreach (var cell in cells.Cells)
            {
                middle += _transform.ToWorldPosition(cell.Front) / cells.Cells.Count;
            }

            return Loc.GetString("wg-cathedral-dissenter-held", ("side", Side(_transform.ToWorldPosition(theirs.Inside) - middle)));
        }

        return Loc.GetString("wg-cathedral-dissenter-held-none");
    }

    private string Box(Entity<WGInHidingComponent> ent)
    {
        if (ent.Comp.Number >= Know)
            return Loc.GetString("wg-cathedral-dissenter-box-none");

        var at = _transform.GetWorldPosition(ent);
        string? line = null;
        var best = float.MaxValue;
        var boxes = EntityQueryEnumerator<WGRecorderComponent, TransformComponent>();
        while (boxes.MoveNext(out _, out var box, out var xform))
        {
            var off = _transform.GetWorldPosition(xform) - at;
            if (box is not { Kind: WGRecorderKind.Pilgrim, Stands: not null } || xform.MapUid != Transform(ent).MapUid || off.Length() >= best)
                continue;

            best = off.Length();
            line = Loc.GetString("wg-cathedral-dissenter-box", ("name", box.Whose), ("steps", (int) MathF.Ceiling(best / 5f) * 5), ("side", Side(off)));
        }

        return line ?? Loc.GetString("wg-cathedral-dissenter-box-none");
    }
}

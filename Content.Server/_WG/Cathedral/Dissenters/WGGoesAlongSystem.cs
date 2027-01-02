using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Numob;
using Content.Server.Doors.Systems;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Physics.Controllers;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Dissenters;

/// <summary>On somebody who goes with a player wherever they go: up a stair, through an airlock, and back.</summary>
[RegisterComponent, Access(typeof(WGGoesAlongSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGGoesAlongComponent : Component
{
    [ViewVariables]
    public EntityUid Leader;

    [ViewVariables]
    public float Range = 3f;

    [ViewVariables]
    public string? Issuer;

    /// <summary>Where whoever they go with last stood on firm ground.</summary>
    [ViewVariables]
    public EntityCoordinates? Last;

    /// <summary>Where whoever they go with has gone from one hull or level to another since, first to last.</summary>
    [ViewVariables]
    public readonly List<WGPassage> Way = new();

    /// <summary>They are on their way to the first of those by themselves.</summary>
    [ViewVariables]
    public bool Going;

    /// <summary>Since when they stand before it, and since when they walk through.</summary>
    [ViewVariables]
    public TimeSpan? Waits, Walks;

    /// <summary>The far end of the passage they walk through.</summary>
    [ViewVariables]
    public EntityCoordinates Crossing;

    public TimeSpan NextSent;
    public bool Moving;
}

/// <summary>A place where somebody left one hull or level, and the place where they were on the next.</summary>
public readonly record struct WGPassage(EntityCoordinates In, EntityCoordinates Out);

/// <summary>Followers from the Shard can't path onto a hull or up a stair, so they retrace the way their leader took.</summary>
public sealed partial class WGGoesAlongSystem : EntitySystem
{
    /// <summary>Tiles from the near end of a passage at which somebody stands before it, and from the far end at which they are through.</summary>
    private const float Before = 1.1f, Through = 0.35f;

    /// <summary>Tiles between the ends of a passage at the most. Further apart, and nobody walked it.</summary>
    private const float Farthest = 5f;

    /// <summary>Tiles from a door at which somebody still holds it open.</summary>
    private const float Holds = 12f;

    /// <summary>How long a stair takes, how long they walk through at the most, and how often they are sent to it.</summary>
    private static readonly TimeSpan Stair = TimeSpan.FromSeconds(1.2), Longest = TimeSpan.FromSeconds(5), SendEvery = TimeSpan.FromSeconds(2);

    [Dependency] private CEZLevelsSystem _levels = default!;
    [Dependency] private DoorSystem _doors = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(NPCSteeringSystem));
        UpdatesBefore.Add(typeof(MoverController));
        SubscribeLocalEvent<WGGoesAlongComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<WGGoesAlongComponent> ent, ref ComponentShutdown args)
    {
        Stop(ent);
    }

    /// <summary>Has somebody go with somebody else from here on. Asked again it changes nothing.</summary>
    public void With(EntityUid uid, EntityUid leader, float range = 3f, string? issuer = null)
    {
        var comp = EnsureComp<WGGoesAlongComponent>(uid);
        (comp.Range, comp.Issuer) = (range, issuer);
        if (comp.Leader == leader)
            return;

        Stop((uid, comp));
        comp.Leader = leader;
        comp.Last = null;
        comp.Way.Clear();
        Follow((uid, comp));
    }

    /// <summary>They go with nobody any more.</summary>
    public void Leave(EntityUid uid) => RemComp<WGGoesAlongComponent>(uid);

    /// <summary>Whether somebody has a way to go before they are where whoever they go with is.</summary>
    public bool IsBehind(EntityUid uid) => TryComp<WGGoesAlongComponent>(uid, out var comp) && (comp.Going || comp.Way.Count > 0);

    /// <summary>Those who go with somebody and stand within so many tiles of them.</summary>
    public List<EntityUid> Company(EntityUid leader, float within)
    {
        var company = new List<EntityUid>();
        var at = _transform.GetMapCoordinates(leader);
        var all = EntityQueryEnumerator<WGGoesAlongComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Leader == leader && xform.MapID == at.MapId && _mobs.IsAlive(uid) && (_transform.GetWorldPosition(xform) - at.Position).Length() <= within)
                company.Add(uid);
        }

        return company;
    }

    /// <summary>Has somebody who has been told nothing keep by whoever they go with again.</summary>
    public void Remind(EntityUid uid)
    {
        if (TryComp<WGGoesAlongComponent>(uid, out var comp) && !IsBehind(uid) && _commands.Kind(uid) == MobCommandKind.None && _mobs.IsAlive(comp.Leader)
            && Transform(comp.Leader).MapUid == Transform(uid).MapUid)
            Follow((uid, comp));
    }

    private void Follow(Entity<WGGoesAlongComponent> ent)
    {
        _commands.Command(ent, MobCommand.Follow(ent.Comp.Leader, ent.Comp.Range, issuer: ent.Comp.Issuer, priority: MobCommand.Encounter));
    }

    /// <summary>They stand where they are, with their own mind.</summary>
    private void Stop(Entity<WGGoesAlongComponent> ent)
    {
        ent.Comp.Going = false;
        if (ent.Comp.Waits != null && !TerminatingOrDeleted(ent) && _commands.Kind(ent) == MobCommandKind.StandDown)
            _commands.Clear(ent, ent.Comp.Issuer);

        ent.Comp.Waits = null;
        if (ent.Comp.Walks == null)
            return;

        ent.Comp.Walks = null;
        if (TerminatingOrDeleted(ent))
            return;

        ent.Comp.Moving = _table.Step(ent.Owner, Vector2.Zero, ent.Comp.Moving);
        if (TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent, htn), true);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var all = EntityQueryEnumerator<WGGoesAlongComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var comp, out var xform))
        {
            Entity<WGGoesAlongComponent> ent = (uid, comp);
            if (TerminatingOrDeleted(comp.Leader) || !_mobs.IsAlive(uid))
            {
                RemCompDeferred<WGGoesAlongComponent>(uid);
                continue;
            }

            Watch(comp);
            if (Obeys(ent) && xform.GridUid is { } grid)
                GoOn(ent, xform, grid, now);
        }
    }

    /// <summary>Notes where whoever they go with is, and where they have gone through to somewhere else.</summary>
    private void Watch(WGGoesAlongComponent comp)
    {
        if (Firm(comp.Leader) is not { } at)
            return;

        if (comp.Last is { } last && last.EntityId != at.EntityId)
        {
            // Nobody can come after somebody who was simply gone.
            if (!Walkable(last, at))
                comp.Way.Clear();
            else
                comp.Way.Add(new WGPassage(last, at));
        }

        comp.Last = at;
    }

    /// <summary>Where somebody stands, if it is on a floor with neither a door nor a stair on it.</summary>
    private EntityCoordinates? Firm(EntityUid uid)
    {
        if (Transform(uid).GridUid is not { } on || !TryComp<MapGridComponent>(on, out var grid))
            return null;

        var at = _transform.GetWorldPosition(uid);
        var tile = _maps.WorldToTile(on, grid, at);
        if (_maps.GetTileRef(on, grid, tile).Tile.IsEmpty)
            return null;

        var there = _maps.GetAnchoredEntities(on, grid, tile);
        while (there.MoveNext(out var thing))
        {
            if (HasComp<DoorComponent>(thing) || HasComp<CEZLevelHighGroundComponent>(thing))
                return null;
        }

        return _transform.ToCoordinates(on, new MapCoordinates(at, Transform(uid).MapID));
    }

    /// <summary>Whether the ends of a passage are still where one can walk from the one to the other.</summary>
    private bool Walkable(EntityCoordinates from, EntityCoordinates to)
    {
        if (!from.IsValid(EntityManager) || !to.IsValid(EntityManager))
            return false;

        var (here, there) = (_transform.ToMapCoordinates(from), _transform.ToMapCoordinates(to));
        if ((here.Position - there.Position).Length() > Farthest)
            return false;

        if (here.MapId == there.MapId)
            return true;

        return _transform.GetMap(from) is { } map && _transform.GetMap(to) is { } other
               && (_levels.TryMapOffset(map, 1, out var up) && up.Owner == other || _levels.TryMapOffset(map, -1, out var down) && down.Owner == other);
    }

    /// <summary>Whether they still go with somebody. A player may have told them to stay, or to go with somebody else.</summary>
    private bool Obeys(Entity<WGGoesAlongComponent> ent)
    {
        var kind = _commands.Kind(ent);
        if (ent.Comp.Walks != null || kind == MobCommandKind.None || kind is MobCommandKind.Retreat or MobCommandKind.StandDown && ent.Comp.Going)
            return true;

        if (kind != MobCommandKind.Follow)
        {
            Stop(ent);
            return false;
        }

        if (Comp<MobCommandComponent>(ent).Target is { } target && target != ent.Comp.Leader)
        {
            Stop(ent);
            ent.Comp.Leader = target;
            ent.Comp.Last = null;
            ent.Comp.Way.Clear();
        }

        return true;
    }

    private void GoOn(Entity<WGGoesAlongComponent> ent, TransformComponent xform, EntityUid grid, TimeSpan now)
    {
        var comp = ent.Comp;
        if (comp.Walks is { } since)
        {
            Walk(ent, xform, grid, now - since);
            return;
        }

        // Whatever led round to where they are needn't be walked.
        comp.Way.RemoveRange(0, comp.Way.FindLastIndex(passage => passage.Out.EntityId == grid) + 1);
        if (comp.Way.Count > 0 && (comp.Way[0].In.EntityId != grid || !Walkable(comp.Way[0].In, comp.Way[0].Out)))
            comp.Way.Clear();

        if (comp.Way.Count == 0)
        {
            if (!comp.Going)
                return;

            Stop(ent);
            Follow(ent);
            return;
        }

        var (from, to) = comp.Way[0];
        if ((_transform.ToWorldPosition(from) - _transform.GetWorldPosition(xform)).Length() > Before)
        {
            comp.Waits = null;
            if (_commands.Kind(ent) == MobCommandKind.Retreat || now < comp.NextSent)
                return;

            comp.Going = true;
            comp.NextSent = now + SendEvery;
            _commands.Command(ent, MobCommand.Retreat(from, Before / 2f, issuer: comp.Issuer, priority: MobCommand.Encounter));
            return;
        }

        comp.Going = true;
        if (comp.Waits == null)
        {
            // They stand there, and don't look for something else to do meanwhile.
            comp.Waits = now;
            _commands.Command(ent, MobCommand.StandDown(issuer: comp.Issuer, priority: MobCommand.Encounter));
        }

        if (_transform.GetMap(from) != _transform.GetMap(to))
        {
            if (now - comp.Waits < Stair)
                return;

            _transform.SetCoordinates(ent, to);
            _levels.SetZPosition(ent.Owner, 0f);
            _levels.SetZVelocity(ent.Owner, 0f);
            comp.Way.RemoveAt(0);
            Stop(ent);
            Follow(ent);
            return;
        }

        if (!Opens(ent, from, to))
            return;

        comp.Walks = now;
        comp.Crossing = to;
        comp.Way.RemoveAt(0);
        if (TryComp<HTNComponent>(ent, out var htn))
            _htn.SetHTNEnabled((ent, htn), false);
    }

    /// <summary>Has them walk straight over a threshold, to where the floor behind it is clear.</summary>
    private void Walk(Entity<WGGoesAlongComponent> ent, TransformComponent xform, EntityUid grid, TimeSpan walked)
    {
        var to = ent.Comp.Crossing;
        if (!to.IsValid(EntityManager) || _transform.GetMap(to) != xform.MapUid)
        {
            Stop(ent);
            return;
        }

        var way = _transform.ToWorldPosition(to) - _transform.GetWorldPosition(xform);
        var over = grid == to.EntityId && way.Length() < Through;
        if (!over && walked < Longest)
        {
            ent.Comp.Moving = _table.Step(ent.Owner, way, ent.Comp.Moving);
            return;
        }

        if (!over)
            _transform.SetCoordinates(ent, to);
        Stop(ent);
        Follow(ent);
    }

    /// <summary>Whether every door between two places is open. Whoever they go with holds it for them, if they are near enough.</summary>
    private bool Opens(Entity<WGGoesAlongComponent> ent, EntityCoordinates from, EntityCoordinates to)
    {
        var (here, there) = (_transform.ToMapCoordinates(from), _transform.ToMapCoordinates(to));
        var way = there.Position - here.Position;
        var steps = (int) MathF.Ceiling(way.Length() / 0.5f);
        var held = (_transform.GetWorldPosition(ent.Comp.Leader) - there.Position).Length() < Holds;
        var open = true;
        foreach (var on in new[] { from.EntityId, to.EntityId })
        {
            if (!TryComp<MapGridComponent>(on, out var grid))
                continue;

            for (var i = 0; i <= steps; i++)
            {
                var anchored = _maps.GetAnchoredEntities(on, grid, _maps.WorldToTile(on, grid, here.Position + way * i / Math.Max(1, steps)));
                while (anchored.MoveNext(out var uid))
                {
                    if (!TryComp<DoorComponent>(uid, out var door) || door.State == DoorState.Open)
                        continue;

                    open = false;
                    if (door.State == DoorState.Closed)
                        _doors.TryOpen(uid.Value, door, held ? ent.Comp.Leader : ent.Owner, quiet: true);
                }
            }
        }

        return open;
    }
}

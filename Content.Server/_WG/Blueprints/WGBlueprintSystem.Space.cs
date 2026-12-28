using System.Linq;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Lattice;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Polymorph.Components;
using Content.Server.Shuttles.Components;
using Content.Server.StationEvents.Components;
using Content.Server.StationEvents.Events;
using Content.Server.Storage.Components;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Blueprints;

/// <summary>
/// Sites in space: a derelict put at the tier's depth in the Lattice as an encounter the scheduler never starts itself.
/// Its hull only stands there while somebody is near, and goes when its hunt is over and nobody is aboard.
/// </summary>
public sealed partial class WGBlueprintSystem
{
    [Dependency] private CryoSleepSystem _cryoSleep = default!;
    [Dependency] private LinkedLifecycleGridSystem _gridBodies = default!;
    [Dependency] private WGCrewPlannerSystem _planner = default!;
    [Dependency] private WGEncounterSchedulerSystem _scheduler = default!;
    [Dependency] private WGEncounterSystem _encounters = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;

    private static readonly string[] Derelicts =
    {
        "WGEncounterPatternDerelictRecovered",
        "WGEncounterPatternDerelictLost",
        "WGEncounterPatternDerelictForgotten",
    };

    /// <summary>How near its derelict a crew counts as having arrived.</summary>
    private const float DerelictRange = 400f;

    /// <summary>How near a living player keeps a finished hunt's derelict there, and how long it stays after the last left.</summary>
    private const float DerelictKeepRange = 1500f;
    private static readonly TimeSpan DerelictQuiet = TimeSpan.FromMinutes(5);

    /// <summary>The share of its parts' value a derelict's hull appraises at.</summary>
    private const float HullWorth = 0.01f;

    private const float DerelictClearance = 600f;
    private const int DerelictTries = 24;

    /// <summary>Finds open space for a tier's derelict, unless as many are out there as may be; error is a loc id.</summary>
    private bool TryPlaceDerelict(EntityUid server, int tier, out HuntPlace place, out string error)
    {
        place = default;
        var count = 0;
        var query = AllEntityQuery<WGBlueprintDerelictComponent>();
        while (query.MoveNext(out _, out var derelict))
        {
            // One that a body keeps there after its hunt takes nobody's place.
            if (!derelict.Done)
                count++;
        }

        var id = Derelicts[Math.Clamp(tier, 1, Derelicts.Length) - 1];
        error = "wg-blueprint-locator-no-space";
        if (count >= _cfg.GetCVar(WGBlueprintCVars.SpaceSites))
            return false;

        error = "wg-blueprint-locator-no-clear-space";
        if (!_proto.TryIndex<WGEncounterPrototype>(id, out var prototype))
            return false;

        // Measured from the Lattice's middle, or from the ship where there is no Lattice.
        var here = _transform.GetMapCoordinates(server);
        var centres = new List<MapCoordinates>();
        _lattice.GetCentres(centres);
        var hasLattice = centres.Count > 0;
        if (!hasLattice)
            centres.Add(here);

        MapCoordinates? best = null;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < DerelictTries; i++)
        {
            var centre = _random.Pick(centres);
            var distance = _random.NextFloat(prototype.MinDistance, MathF.Max(prototype.MinDistance, prototype.MaxDistance));
            var point = centre.Position + _random.NextAngle().ToVec() * distance;
            if (!_scheduler.IsClearSpace(centre.MapId, point, DerelictClearance, prototype.StationClearance)
                || hasLattice && _lattice.Locate(_map.GetMapOrInvalid(centre.MapId), point).Band < prototype.LatticeBand)
                continue;

            var at = new MapCoordinates(point, centre.MapId);
            // The first place that will do, but for a Recovered hunt: that is the easy one, so the nearest of those tried.
            if (tier > 1 || here.MapId != at.MapId)
            {
                place = new HuntPlace(EntityUid.Invalid, -1, id, at);
                return true;
            }

            var away = (point - here.Position).LengthSquared();
            if (away >= bestDistance)
                continue;

            bestDistance = away;
            best = at;
        }

        if (best is not { } nearest)
            return false;

        place = new HuntPlace(EntityUid.Invalid, -1, id, nearest);
        return true;
    }

    /// <summary>Puts the derelict there. Pinned, only this system removes it, and it costs the storyteller nothing.</summary>
    private bool ClaimDerelict(EntityUid server, WGBlueprintHunt hunt, string id, MapCoordinates at)
    {
        if (!_encounters.TrySpawn(_proto.Index<WGEncounterPrototype>(id), at, out var encounter, pinned: true))
            return false;

        EnsureComp<WGBlueprintDerelictComponent>(encounter);
        hunt.Encounter = encounter;
        hunt.Position = at;
        hunt.Site = Name(encounter);
        hunt.World = Loc.GetString("wg-blueprint-hunt-space");
        hunt.Pending = hunt.Patterns.ToList();
        FillDerelict(server, hunt);
        return true;
    }

    /// <summary>A derelict's hull has just been built: the shards go aboard now that it is there.</summary>
    private void OnShipSpawned(ref WGEncounterShipSpawnedEvent args)
    {
        if (!HasComp<WGBlueprintDerelictComponent>(args.Encounter))
            return;

        var query = AllEntityQuery<WGBlueprintServerComponent>();
        while (query.MoveNext(out var uid, out var state))
        {
            if (state.Hunt is not { } hunt || hunt.Encounter != args.Encounter)
                continue;

            FillDerelict(uid, hunt);
            UpdateConsoles(uid);
            return;
        }
    }

    private WGEncounterShipState? DerelictShip(EntityUid? encounter)
    {
        return TryComp<WGEncounterComponent>(encounter, out var comp) ? comp.Ships.Values.FirstOrDefault() : null;
    }

    private void FillDerelict(EntityUid server, WGBlueprintHunt hunt)
    {
        if (hunt.Pending.Count == 0 || DerelictShip(hunt.Encounter) is not { } ship || ship.Virtual || ship.Building
            || TerminatingOrDeleted(ship.Grid) || !TryComp<MapGridComponent>(ship.Grid, out var grid))
            return;

        // Sent back to simulation it would be built again without its shards.
        ship.Touched = true;
        hunt.Derelict = ship.Grid;
        MakeWorthless(ship.Grid);
        var box = grid.LocalAABB;
        hunt.Area = new Box2i((int) MathF.Floor(box.Left), (int) MathF.Floor(box.Bottom), (int) MathF.Ceiling(box.Right), (int) MathF.Ceiling(box.Top));

        if (hunt.CrewShare < 1f)
            ThinOut(ship.Grid, hunt.CrewShare);

        // Fresh from the yard, so everything aboard is its own.
        var storages = new List<EntityUid>();
        var query = AllEntityQuery<EntityStorageComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var storage, out var xform))
        {
            if (xform.ParentUid == ship.Grid && !IsShut(uid) && HidesShards(uid, storage))
                storages.Add(uid);
        }

        var patterns = new List<WGBlueprintPatternPrototype>();
        foreach (var id in hunt.Pending)
        {
            if (_proto.TryIndex(id, out var pattern))
                patterns.Add(pattern);
        }

        hunt.Pending.Clear();
        // Listed from the middle of the hold outwards, which would put several shards side by side.
        var floor = _planner.HoldTiles(ship.Grid, int.MaxValue);
        _random.Shuffle(floor);
        HideShards(server, hunt, patterns, storages, floor, box.Center);
    }

    /// <summary>Leaves a small faction's crew a share of the squatters a derelict was built with.</summary>
    private void ThinOut(EntityUid hull, float share)
    {
        var squatters = new List<EntityUid>();
        var query = AllEntityQuery<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.ParentUid == hull && !HasComp<ActorComponent>(uid))
                squatters.Add(uid);
        }

        _random.Shuffle(squatters);
        foreach (var squatter in squatters.Skip((int) MathF.Ceiling(squatters.Count * share)))
        {
            QueueDel(squatter);
        }
    }

    /// <summary>
    /// Leaves a derelict nothing to earn but what it was hunted for, as its hull lists for more than the hunt costs. Drydocks
    /// and chop shops refuse it and every piece broken off it, as they do bluespace event grids, and it appraises at next to
    /// nothing. Its pieces go when it does.
    /// </summary>
    private void MakeWorthless(EntityUid hull)
    {
        EnsureComp<WGBluespaceEventGridComponent>(hull);
        EnsureComp<WGSalvagedShipComponent>(hull).Resale = HullWorth;
        EnsureComp<LinkedLifecycleGridParentComponent>(hull);
        // So cheap a hull would be swept up before its crew comes back for it.
        EnsureComp<CleanupImmuneComponent>(hull);
    }

    /// <summary>
    /// Whether the game took the place away, not a player: only then is a fee given back. A hull broken up or blown apart
    /// leaves its encounter behind, with a ship that was never removed.
    /// </summary>
    private bool TakenByTheGame(WGBlueprintHunt hunt)
    {
        return hunt.SiteIndex >= 0 || hunt.Pending.Count > 0 || DerelictShip(hunt.Encounter) is not { } ship || ship.Removed;
    }

    /// <summary>Whether a hunt's derelict is gone: removed, or destroyed before anybody found what was in it.</summary>
    private bool DerelictGone(WGBlueprintHunt hunt)
    {
        return DerelictShip(hunt.Encounter) is not { } ship || ship.Removed || TerminatingOrDeleted(ship.Grid);
    }

    /// <summary>Keeps the hunt's position on a derelict that drifts.</summary>
    private void FollowDerelict(WGBlueprintHunt hunt)
    {
        if (hunt.Derelict is { } derelict && !TerminatingOrDeleted(derelict))
            hunt.Position = _transform.GetMapCoordinates(derelict);
    }

    private void ReleaseDerelict(WGBlueprintHunt hunt)
    {
        if (TryComp<WGBlueprintDerelictComponent>(hunt.Encounter, out var derelict))
            derelict.Done = true;
    }

    /// <summary>
    /// Removes the derelicts of finished hunts: at once if the hull was never built, else once it has been left alone for a
    /// while, with no player or body aboard it, a piece of it or a vehicle there, nothing docked to it and nobody near.
    /// </summary>
    public void TendDerelicts()
    {
        var gone = new List<EntityUid>();
        var query = AllEntityQuery<WGBlueprintDerelictComponent>();
        while (query.MoveNext(out var uid, out var derelict))
        {
            if (!derelict.Done)
                continue;

            if (DerelictShip(uid) is not { } ship || ship.Virtual || TerminatingOrDeleted(ship.Grid))
            {
                gone.Add(uid);
                continue;
            }

            if (ship.Building || InUse(ship.Grid))
            {
                derelict.Quiet = null;
                continue;
            }

            derelict.Quiet ??= _timing.CurTime;
            if (_timing.CurTime - derelict.Quiet >= DerelictQuiet)
                gone.Add(uid);
        }

        foreach (var uid in gone)
        {
            _encounters.End(uid);
        }
    }

    /// <summary>Whether a derelict still matters to a player, alive or dead: nobody may be lost with it.</summary>
    public bool InUse(EntityUid grid)
    {
        var hulls = HullsOf(grid);
        // A ghost over it is put back where it was when the hull goes.
        if (hulls.Any(hull => _gridBodies.GetEntitiesToReparent(hull).Any(found => !HasComp<GhostComponent>(found.Entity))) || KeepsSomebody(hulls))
            return true;

        var docks = AllEntityQuery<DockingComponent, TransformComponent>();
        while (docks.MoveNext(out _, out var dock, out var xform))
        {
            if (dock.Docked && xform.GridUid is { } hull && hulls.Contains(hull))
                return true;
        }

        var here = _transform.GetMapCoordinates(grid);
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } body || HasComp<GhostComponent>(body))
                continue;

            // An AI's eye or a remote helm's view counts as its player, and so does the core an AI left to drive a borg.
            if (Reaches(body) || Reaches(CompOrNull<EyeComponent>(body)?.Target)
                || Reaches(CompOrNull<AiRemoteControllerComponent>(body)?.AiHolder))
                return true;
        }

        return false;

        bool Reaches(EntityUid? who)
        {
            if (who is not { } uid || TerminatingOrDeleted(uid))
                return false;

            var outside = Outside(uid);
            if (Transform(outside).GridUid is { } on && hulls.Contains(on))
                return true;

            var at = _transform.GetMapCoordinates(outside);
            return at.MapId == here.MapId && (at.Position - here.Position).LengthSquared() <= DerelictKeepRange * DerelictKeepRange;
        }
    }

    /// <summary>A hull, the pieces broken off it, and the cabin of every vehicle aboard, which is a grid on a map of its own.</summary>
    private HashSet<EntityUid> HullsOf(EntityUid grid)
    {
        var hulls = new HashSet<EntityUid> { grid };
        if (TryComp<LinkedLifecycleGridParentComponent>(grid, out var pieces))
            hulls.UnionWith(pieces.LinkedEntities.Where(piece => !TerminatingOrDeleted(piece)));

        // Again for as long as it finds one, as a cabin may hold another vehicle.
        bool found;
        do
        {
            found = false;
            var vehicles = AllEntityQuery<VehicleInteriorComponent, TransformComponent>();
            while (vehicles.MoveNext(out _, out var interior, out var xform))
            {
                if (xform.GridUid is { } hull && hulls.Contains(hull) && !TerminatingOrDeleted(interior.Grid))
                    found |= hulls.Add(interior.Grid);
            }
        }
        while (found);

        return hulls;
    }

    /// <summary>Whether something aboard is somebody's way back: a pod they sleep in, or the shape their body was turned into.</summary>
    private bool KeepsSomebody(HashSet<EntityUid> hulls)
    {
        var pods = AllEntityQuery<CryoSleepComponent, TransformComponent>();
        while (pods.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } hull && hulls.Contains(hull) && _cryoSleep.WGHoldsSleeper(uid))
                return true;
        }

        var storages = AllEntityQuery<CryostorageComponent, TransformComponent>();
        while (storages.MoveNext(out _, out var storage, out var xform))
        {
            if (storage.StoredPlayers.Count > 0 && xform.GridUid is { } hull && hulls.Contains(hull))
                return true;
        }

        var shapes = AllEntityQuery<PolymorphedEntityComponent, TransformComponent>();
        while (shapes.MoveNext(out _, out var shape, out var xform))
        {
            if (xform.GridUid is { } hull && hulls.Contains(hull) && HasComp<BankAccountComponent>(shape.Parent))
                return true;
        }

        return false;
    }

    /// <summary>Where somebody is to the world outside: for whoever sits in a vehicle's cabin that is the vehicle.</summary>
    private EntityUid Outside(EntityUid uid)
    {
        // No deeper than a vehicle in a vehicle, and never round in circles.
        for (var depth = 0; depth < 3; depth++)
        {
            if (!TryComp<VehicleInteriorLinkComponent>(Transform(uid).MapUid, out var link) || TerminatingOrDeleted(link.Vehicle))
                break;

            uid = link.Vehicle;
        }

        return uid;
    }
}

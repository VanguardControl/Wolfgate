using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server.Construction.Components;
using Content.Server.Morgue.Components;
using Content.Server.Power.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.PlanetCities;
using Content.Shared._WG.Planets;
using Content.Shared.Burial.Components;
using Content.Shared.Database;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.Lock;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Morgue.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Content.Shared.Salvage;
using Content.Shared.Tools.Systems;
using Content.Shared.Wall;
using Content.Server.Storage.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Blueprints;

/// <summary>Sites on worlds: which a hunt may take, where it hides its shards, their guards, and giving them back.</summary>
public sealed partial class WGBlueprintSystem
{
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private WeldableSystem _weldable = default!;

    public static readonly EntProtoId ShardProto = "WGBlueprintShard";

    /// <summary>How long a site counts as used after a hunt or expedition, as the expedition consoles have it.</summary>
    public static TimeSpan SalvageRecovery => Content.Server.Salvage.SalvageSystem.WgSiteRecovery;

    /// <summary>How many tiles outside a site count as having reached it.</summary>
    private const int ArrivalMargin = 24;

    /// <summary>How strong a hunt's guards are next to an expedition's of the same rating.</summary>
    private const float LostGuards = 0.5f;
    private const float ForgottenGuards = 0.75f;

    /// <summary>The share of an expedition's guards a hunt meets on a world: by its tier, and less for a small faction's crew.</summary>
    public static float GuardScale(int tier, float crewShare)
    {
        return (tier == 2 ? LostGuards : ForgottenGuards) * crewShare;
    }

    /// <summary>Somewhere a hunt can go: a site on a ground, or a derelict still to be placed.</summary>
    private readonly record struct HuntPlace(EntityUid Ground, int Index, string? Derelict = null, MapCoordinates At = default);

    /// <summary>
    /// Picks a free place for a tier, in space or on a world as the crew chose and never the other; error is a loc id that
    /// says why there is none.
    /// </summary>
    private bool TryPickSite(EntityUid server, int tier, bool inSpace, out HuntPlace place, out string error)
    {
        error = string.Empty;
        if (inSpace)
        {
            if (!TryPlaceDerelict(server, tier, out place, out error))
                return false;

            error = string.Empty;
            return true;
        }

        var forming = false;
        var free = new List<HuntPlace>();
        var query = AllEntityQuery<WGPlanetPoiComponent, MapGridComponent>();
        while (query.MoveNext(out var uid, out var record, out _))
        {
            if (IsPocketWorld(uid))
                continue;

            if (!record.NetworkReady)
            {
                forming = true;
                continue;
            }

            for (var i = 0; i < record.Sites.Count; i++)
            {
                var site = record.Sites[i];
                _salvage.WgRecoverSite(site);
                if (IsFree(site) && TierOf(site.Difficulty) == tier)
                    free.Add(new HuntPlace(uid, i));
            }
        }

        if (free.Count > 0)
        {
            place = _random.Pick(free);
            return true;
        }

        place = default;
        error = forming ? "wg-blueprint-locator-forming" : "wg-blueprint-locator-no-site";
        return false;
    }

    /// <summary>
    /// Whether a hunt may take a site: one expeditions use, a camp or a wreck, that no expedition, contract or other hunt
    /// holds and nobody has searched lately. Cities, depots and operations are left alone.
    /// </summary>
    private static bool IsFree(WGPlanetPoiSite site)
    {
        return site is { City: false, Cleared: false, BlueprintClaim: null, ExpeditionClaim: null, ContractClaim: null }
            && (site.Expeditions || site.Hideout);
    }

    /// <summary>
    /// Whether a ground is a pocket world's (Rests), built mid-round for the first ship through its rift. Most crews can't
    /// reach one, so no hunt is sent there.
    /// </summary>
    private bool IsPocketWorld(EntityUid ground)
    {
        return _contracts.GroundWorld(ground) is { } world
            && _proto.TryIndex<WGPlanetSurfacePrototype>(world, out var surface)
            && !surface.BuildAtRoundStart;
    }

    /// <summary>A per-tier value, the last one standing in for higher tiers; default when the list is empty.</summary>
    public static T ByTier<T>(T[] values, int tier) where T : struct
    {
        return values.Length == 0 ? default : values[Math.Clamp(tier - 1, 0, values.Length - 1)];
    }

    /// <summary>The hunt tier a site's rating belongs to.</summary>
    public static int TierOf(DifficultyRating rating)
    {
        return rating switch
        {
            DifficultyRating.Extreme => 3,
            DifficultyRating.Hazardous => 2,
            _ => 1,
        };
    }

    /// <summary>The site a hunt holds on a world, or null for one in space or a world that is gone.</summary>
    private WGPlanetPoiSite? SiteOf(WGBlueprintHunt hunt)
    {
        return hunt.SiteIndex >= 0 && !TerminatingOrDeleted(hunt.Ground) && TryComp<WGPlanetPoiComponent>(hunt.Ground, out var record)
            && hunt.SiteIndex < record.Sites.Count
            ? record.Sites[hunt.SiteIndex]
            : null;
    }

    /// <summary>Whether the world or derelict a hunt was sent to is no longer there.</summary>
    private bool SiteGone(WGBlueprintHunt hunt)
    {
        return hunt.SiteIndex >= 0 ? SiteOf(hunt) == null : DerelictGone(hunt);
    }

    /// <summary>Takes the picked place for the hunt and hides its shards there; false if it can't be had after all.</summary>
    private bool Claim(EntityUid server, WGBlueprintHunt hunt, HuntPlace place, List<WGBlueprintPatternPrototype> patterns)
    {
        if (place.Derelict is { } derelict)
            return ClaimDerelict(server, hunt, derelict, place.At);

        hunt.Ground = place.Ground;
        hunt.SiteIndex = place.Index;
        if (SiteOf(hunt) is not { } site || !IsFree(site) || !TryComp<MapGridComponent>(hunt.Ground, out var grid))
            return false;

        site.BlueprintClaim = server;
        hunt.Site = Loc.GetString(site.Name);
        hunt.World = Name(hunt.Ground);
        hunt.Area = site.Bounds;
        var middle = new Vector2((site.Bounds.Left + site.Bounds.Right) / 2f, (site.Bounds.Bottom + site.Bounds.Top) / 2f);
        hunt.Position = _transform.ToMapCoordinates(new EntityCoordinates(hunt.Ground, middle));

        // With nobody near, the site's terrain may be put away, and its rocks laid again later over whatever lies there.
        // Held, it stands before a shard is placed and stays until the site is given back.
        if (TryComp<BiomeComponent>(hunt.Ground, out var biome))
            hunt.HeldChunks = _biome.WgHoldArea((hunt.Ground, biome, grid), site.Bounds);

        MarkHidingPlaces(hunt.Ground);
        HideShards(server, hunt, patterns, HidingPlaces((hunt.Ground, grid), site), SiteFloor((hunt.Ground, grid), site), middle);

        // A camp has its own guards and a wreck its own wildlife.
        if (hunt.Tier >= 2 && site.Expeditions && _cfg.GetCVar(WGBlueprintCVars.Guards))
            _salvage.WgGuardSite(hunt.Ground, site, GuardScale(hunt.Tier, hunt.CrewShare), hunt.Guards);

        return true;
    }

    /// <summary>One shard a pattern: inside crates and lockers first, then on open floor, and notes which squares are empty.</summary>
    private void HideShards(EntityUid server, WGBlueprintHunt hunt, List<WGBlueprintPatternPrototype> patterns, List<EntityUid> storages,
        List<EntityCoordinates> floor, Vector2 middle)
    {
        _random.Shuffle(storages);
        var full = new HashSet<int>();
        var nextStorage = 0;
        var nextFloor = 0;
        foreach (var pattern in patterns)
        {
            EntityUid? storage = nextStorage < storages.Count ? storages[nextStorage++] : null;
            var spot = storage is { } chest ? Transform(chest).Coordinates
                : nextFloor < floor.Count ? floor[nextFloor++]
                // No free floor: the shard lies at the middle.
                : new EntityCoordinates(hunt.SiteIndex >= 0 ? hunt.Ground : hunt.Derelict!.Value, middle);

            var shard = SpawnFor(ShardProto, pattern, spot, "wg-blueprint-shard-name");
            if (storage is { } into)
                _entityStorage.Insert(shard, into);

            Comp<WGBlueprintShardComponent>(shard).Server = server;
            hunt.Shards.Add(shard);
            hunt.There.Add(shard);
            var tile = TileOf(hunt, spot);
            if (hunt.Area is { } area)
                full.Add(WGBlueprintRules.SquareOf(area, tile));

            // For staff who are asked where it is.
            var where = storage is { } inside ? $"in {ToPrettyString(inside)}" : "on the floor";
            _adminLog.Add(LogType.WGBlueprints, LogImpact.Low,
                $"The shard {ToPrettyString(shard)} of pattern {pattern.ID} was hidden {where} at {hunt.Site} ({hunt.World}), tile {tile}");
        }

        hunt.EmptySquares = Enumerable.Range(0, WGBlueprintRules.SearchSide * WGBlueprintRules.SearchSide).Where(square => !full.Contains(square)).ToList();
        _random.Shuffle(hunt.EmptySquares);
    }

    /// <summary>A spot as a tile of the ground or hull a hunt's squares are counted on.</summary>
    private Vector2i TileOf(WGBlueprintHunt hunt, EntityCoordinates spot)
    {
        var grid = hunt.SiteIndex >= 0 ? hunt.Ground : hunt.Derelict;
        return grid is { } uid && TryComp<MapGridComponent>(uid, out var comp)
            ? _map.WorldToTile(uid, comp, _transform.ToMapCoordinates(spot).Position)
            : default;
    }

    #region Hiding places

    /// <summary>
    /// Marks the crates and lockers a formed world's sites came with. Only these hide shards, so what a player brings to a
    /// site or builds there later is left alone.
    /// </summary>
    public void MarkHidingPlaces(EntityUid ground)
    {
        if (HasComp<WGBlueprintGroundComponent>(ground) || !TryComp<WGPlanetPoiComponent>(ground, out var record) || !record.NetworkReady
            || !TryComp<MapGridComponent>(ground, out var grid) || Transform(ground).MapUid is not { } map)
            return;

        EnsureComp<WGBlueprintGroundComponent>(ground);
        // A site nobody is near sleeps with all it holds (Dormancy), so its crates are paused.
        var query = AllEntityQuery<EntityStorageComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var storage, out var xform))
        {
            if (xform.MapUid != map || !OnSiteGrid(ground, xform.ParentUid) || !HidesShards(uid, storage))
                continue;

            var tile = _map.WorldToTile(ground, grid, _transform.GetWorldPosition(xform));
            if (record.Sites.Any(site => Inside(site.Bounds, tile)))
                EnsureComp<WGBlueprintHidingPlaceComponent>(uid);
        }
    }

    private static bool Inside(Box2i bounds, Vector2i tile)
    {
        return tile.X >= bounds.Left && tile.X < bounds.Right && tile.Y >= bounds.Bottom && tile.Y < bounds.Top;
    }

    /// <summary>Whether a grid is a world's ground, or the hull of a camp or wreck that has become part of it; never a ship.</summary>
    private bool OnSiteGrid(EntityUid ground, EntityUid grid)
    {
        return grid == ground || HasComp<WGPlanetCityGridComponent>(grid);
    }

    /// <summary>The site's own crates and lockers that open without a key.</summary>
    private List<EntityUid> HidingPlaces(Entity<MapGridComponent> ground, WGPlanetPoiSite site)
    {
        var found = new List<EntityUid>();
        var map = Transform(ground).MapUid;
        var query = AllEntityQuery<WGBlueprintHidingPlaceComponent, EntityStorageComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.MapUid == map && OnSiteGrid(ground, xform.ParentUid) && !IsShut(uid)
                && Inside(site.Bounds, _map.WorldToTile(ground, ground.Comp, _transform.GetWorldPosition(xform))))
                found.Add(uid);
        }

        return found;
    }

    /// <summary>
    /// Whether a storage is a crate or locker a crew would think to open. Machines that hold things, morgues, folded bags and
    /// the small cabinets on walls are storages too, and a shard in one of those is as good as lost.
    /// </summary>
    private bool HidesShards(EntityUid uid, EntityStorageComponent storage)
    {
        return storage.Whitelist == null && !HasComp<WallMountComponent>(uid) && !HasComp<ItemComponent>(uid)
            && !HasComp<MachineComponent>(uid) && !HasComp<ApcPowerReceiverComponent>(uid)
            && !HasComp<MorgueComponent>(uid) && !HasComp<CrematoriumComponent>(uid)
            && !HasComp<GraveComponent>(uid) && !HasComp<MobStateComponent>(uid);
    }

    /// <summary>Whether a storage is locked or welded shut.</summary>
    private bool IsShut(EntityUid uid) => TryComp<LockComponent>(uid, out var locked) && locked.Locked || _weldable.IsWelded(uid);

    /// <summary>Free floor of a site to lay shards on, in random order: decks and covered floor first, then open ground.</summary>
    private List<EntityCoordinates> SiteFloor(Entity<MapGridComponent> ground, WGPlanetPoiSite site)
    {
        var covered = new List<EntityCoordinates>();
        var open = new List<EntityCoordinates>();
        var under = new HashSet<Vector2i>();
        var map = Transform(ground).MapUid;

        // The deck of a camp's ship or a wreck; the ground it lies on is out of reach.
        var hulls = AllEntityQuery<WGPlanetCityGridComponent, MapGridComponent, TransformComponent>();
        while (hulls.MoveNext(out var hull, out var city, out var hullGrid, out var xform))
        {
            if (hull == ground.Owner || city.City.Id != null || xform.MapUid != map)
                continue;

            foreach (var tile in _map.GetAllTiles(hull, hullGrid))
            {
                var spot = _map.GridTileToLocal(hull, hullGrid, tile.GridIndices);
                var below = _map.WorldToTile(ground, ground.Comp, _transform.ToMapCoordinates(spot).Position);
                if (!Inside(site.Bounds, below))
                    continue;

                // A hull lies at any angle, so the tiles round it are left out too: nothing may slip under its edge.
                for (var x = -1; x <= 1; x++)
                for (var y = -1; y <= 1; y++)
                {
                    under.Add(below + new Vector2i(x, y));
                }

                if (!_turf.IsTileBlocked(hull, tile.GridIndices, CollisionGroup.Impassable, hullGrid))
                    covered.Add(spot);
            }
        }

        TryComp<RoofComponent>(ground, out var roof);
        TryComp<BiomeComponent>(ground, out var biome);
        for (var x = site.Bounds.Left; x < site.Bounds.Right; x++)
        for (var y = site.Bounds.Bottom; y < site.Bounds.Top; y++)
        {
            var tile = new Vector2i(x, y);
            if (under.Contains(tile) || _map.GetTileRef(ground, ground.Comp, tile).Tile.IsEmpty
                || _turf.IsTileBlocked(ground, tile, CollisionGroup.Impassable, ground.Comp))
                continue;

            if (roof != null && _roof.IsRooved((ground.Owner, ground.Comp, roof), tile))
                covered.Add(_map.GridTileToLocal(ground, ground.Comp, tile));
            else if (biome == null || !_biome.WgIsWater((ground.Owner, biome), tile))
                open.Add(_map.GridTileToLocal(ground, ground.Comp, tile));
        }

        _random.Shuffle(covered);
        _random.Shuffle(open);
        covered.AddRange(open);
        return covered;
    }

    #endregion

    #region Watching and giving back

    /// <summary>Whether a shard is still inside the hunt's site, carried or not. One aboard a ship parked there is not.</summary>
    public bool AtSite(WGBlueprintHunt hunt, EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return false;

        var xform = Transform(uid);
        if (hunt.SiteIndex < 0)
            return hunt.Derelict is { } derelict && xform.GridUid == derelict;

        if (SiteOf(hunt) is not { } site || !TryComp<MapGridComponent>(hunt.Ground, out var grid)
            || xform.MapUid != Transform(hunt.Ground).MapUid || xform.GridUid is { } on && !OnSiteGrid(hunt.Ground, on))
            return false;

        return Inside(site.Bounds, _map.WorldToTile(hunt.Ground, grid, _transform.GetWorldPosition(xform)));
    }

    private bool IsCarried(EntityUid uid)
    {
        var current = uid;
        while (_container.TryGetContainingContainer(current, out var container))
        {
            if (HasComp<MobStateComponent>(container.Owner))
                return true;

            current = container.Owner;
        }

        return false;
    }

    /// <summary>
    /// Whether the crew has reached its site: its ship landed there, low over it or alongside, or one of the hunters there
    /// alive, in a vehicle too.
    /// </summary>
    private bool CrewArrived(WGBlueprintHunt hunt)
    {
        if (FlownShip(hunt) is { } ship && Near(hunt, ship, true))
            return true;

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } body && HasComp<MobStateComponent>(body) && !_mobs.IsDead(body)
                && IsHunter(body, hunt) && Near(hunt, body, false))
                return true;
        }

        return false;
    }

    private bool Near(WGBlueprintHunt hunt, EntityUid uid, bool lowLayers)
    {
        var xform = Transform(Outside(uid));
        if (xform.MapUid is not { } map)
            return false;

        var at = _transform.GetWorldPosition(xform);
        if (hunt.SiteIndex < 0)
            return xform.MapID == hunt.Position.MapId && (at - hunt.Position.Position).LengthSquared() <= DerelictRange * DerelictRange;

        if (SiteOf(hunt) is not { } site)
            return false;

        var ground = Transform(hunt.Ground).MapUid;
        var network = CompOrNull<WGPlanetLayerComponent>(hunt.Ground)?.Network;
        var here = map == ground
            || lowLayers && network != null && !HasComp<WGOrbitLayerComponent>(map) && CompOrNull<WGPlanetLayerComponent>(map)?.Network == network;
        var area = new Box2(site.Bounds.Left - ArrivalMargin, site.Bounds.Bottom - ArrivalMargin,
            site.Bounds.Right + ArrivalMargin, site.Bounds.Top + ArrivalMargin);
        return here && area.Contains(at);
    }

    /// <summary>
    /// Gives a hunt's site back: its claim goes, and its ground may unload again but for chunks another hunt, a contract or
    /// an expedition still holds. A searched site counts as used for a while; the guards of one nobody came to leave it.
    /// </summary>
    private void ReleaseSite(EntityUid server, WGBlueprintHunt hunt)
    {
        if (hunt.SiteReleased)
            return;

        hunt.SiteReleased = true;
        hunt.ReleasedAt = _timing.CurTime;
        // Nothing is left there to announce.
        hunt.SignalAt = null;
        ReleaseDerelict(hunt);

        // Emptied first, so the hunt's own chunks don't count as still held.
        var held = hunt.HeldChunks;
        hunt.HeldChunks = new List<Vector2i>();
        if (held.Count > 0 && !TerminatingOrDeleted(hunt.Ground))
        {
            var shared = HeldChunksOn(hunt.Ground)
                .Concat(_contracts.HeldChunksOn(hunt.Ground))
                .Concat(_salvage.WgHeldChunksOn(hunt.Ground))
                .ToHashSet();
            _biome.WgReleaseChunks(hunt.Ground, held.Where(chunk => !shared.Contains(chunk)));
        }

        var used = hunt.Searched || hunt.EndsAt != null;
        if (SiteOf(hunt) is { } site && site.BlueprintClaim == server)
        {
            site.BlueprintClaim = null;
            if (used)
            {
                site.Cleared = true;
                site.ClearedAt = _timing.CurTime;
                site.Leftovers.AddRange(hunt.Guards);
            }
        }

        if (used)
            return;

        foreach (var guard in hunt.Guards)
        {
            if (!TerminatingOrDeleted(guard) && !_mobs.IsDead(guard))
                QueueDel(guard);
        }
    }

    /// <summary>Ground chunks the running hunts hold on a ground.</summary>
    public IEnumerable<Vector2i> HeldChunksOn(EntityUid ground)
    {
        var query = AllEntityQuery<WGBlueprintServerComponent>();
        while (query.MoveNext(out var state))
        {
            if (state.Hunt is not { } hunt || hunt.SiteIndex < 0 || hunt.Ground != ground)
                continue;

            foreach (var chunk in hunt.HeldChunks)
                yield return chunk;
        }
    }

    #endregion
}

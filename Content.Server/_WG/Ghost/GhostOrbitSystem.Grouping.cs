using System.Linq;
using System.Numerics;
using Content.Server._WG.Ordnance;
using Content.Server._WG.Planets;
using Content.Server.Administration.Systems;
using Content.Server.GameTicking;
using Content.Server.Nuke;
using Content.Server.Station.Systems;
using Content.Server.Warps;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.Planets;
using Content.Shared.Mobs.Components;
using Content.Shared.Nuke;
using Content.Shared.Shuttles.Components;
using Robust.Server.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;

namespace Content.Server._WG.Ghost;

// The faction, place and hull each target is listed under, for the menu's groups.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private AdminSystem _accountInfo = default!;
    [Dependency] private ContainerSystem _containers = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private GhostNoticeSystem _notices = default!;
    [Dependency] private StationSystem _station = default!;

    /// <summary>How old the caches below may be when one target is built on its own.</summary>
    private static readonly TimeSpan GroupingAge = TimeSpan.FromSeconds(10);

    private const int PlaceSector = 0;
    private const int PlaceWorld = 1;
    private const int PlaceTransit = 2;
    private const int PlaceOther = 3;

    /// <summary>Each map's place for the request being built, so every target on a map shares one lookup.</summary>
    private readonly Dictionary<EntityUid, (string Name, int Order)> _places = new();

    /// <summary>Each world's orbit map, so an orbiting target is listed under its world.</summary>
    private readonly Dictionary<EntityUid, string> _orbitWorlds = new();

    /// <summary>Each site with something listed aboard, or null for a hull with no name to list it by.</summary>
    private readonly Dictionary<EntityUid, GhostOrbitSite?> _sites = new();

    /// <summary>Hulls whose every warp point is for admins only.</summary>
    private readonly HashSet<EntityUid> _hiddenHulls = new();

    /// <summary>The listed target of each account, for an admin's owner links.</summary>
    private readonly Dictionary<NetUserId, GhostOrbitTarget> _accounts = new();

    private TimeSpan? _groupedAt;

    /// <summary>Clears the per-build caches and notes every world's orbit map and which hulls only admins may warp to.</summary>
    private void BeginGrouping()
    {
        _groupedAt = _timing.CurTime;
        _places.Clear();
        _orbitWorlds.Clear();
        _sites.Clear();
        _accounts.Clear();
        NoteHiddenHulls();
        var bodies = AllEntityQuery<WGSectorPlanetComponent, MetaDataComponent>();
        while (bodies.MoveNext(out _, out var body, out var meta))
        {
            if (TryGetEntity(body.OrbitMap, out var orbit))
                _orbitWorlds[orbit.Value] = meta.EntityName;
        }
    }

    /// <summary>Fills in a target's faction from the company of the entity or grid that carries one.</summary>
    private void SetFaction(ref GhostOrbitTarget target, EntityUid? holder)
    {
        if (!TryComp<CompanyComponent>(holder, out var company))
            return;

        var family = WGCompanyFamily.Of(company.CompanyName);
        if (family.Length == 0)
            return;

        // A family's own id names it when it is a company (TSF, PDV); otherwise the company itself does.
        var source = _proto.TryIndex<CompanyPrototype>(family, out var root) ? root
            : _proto.TryIndex<CompanyPrototype>(company.CompanyName, out var own) ? own
            : null;
        target.Faction = Loc.TryGetString($"wg-ghost-orbit-faction-{family.ToLowerInvariant()}", out var named)
            ? named
            : source?.Name ?? family;
        target.FactionColor = source?.Color;
        target.FactionTag = Loc.TryGetString($"wg-ghost-orbit-tag-{family.ToLowerInvariant()}", out var tag)
            ? tag
            : ShortTag(target.Faction);
    }

    /// <summary>A tag for a faction that has none of its own: its initials, or the start of a one-word name.</summary>
    private static string ShortTag(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tag = words.Length > 1 ? string.Concat(words.Take(4).Select(word => word[..1])) : name[..Math.Min(4, name.Length)];
        return tag.ToUpperInvariant();
    }

    /// <summary>Fills in where a target is: the sector, a world (surface, caves or orbit), or in transit.</summary>
    private void SetPlace(ref GhostOrbitTarget target, TransformComponent xform)
    {
        if (xform.MapUid is not { } map)
            return;

        if (!_places.TryGetValue(map, out var place))
        {
            place = PlaceOf(map);
            _places[map] = place;
        }

        target.Place = place.Name;
        target.PlaceOrder = place.Order;
        target.Map = xform.MapID;
        target.Position = Rounded(_transform.GetWorldPosition(xform));
    }

    private (string Name, int Order) PlaceOf(EntityUid map)
    {
        if (TryComp<WGPlanetLayerComponent>(map, out var layer) && TryGetEntity(layer.Network, out var network)
            && TryComp<WGPlanetNetworkComponent>(network, out var networkComp) && networkComp.Planet is { } body
            && !TerminatingOrDeleted(body))
            return (Name(body), PlaceWorld);

        if (_orbitWorlds.TryGetValue(map, out var world))
            return (world, PlaceWorld);

        if (HasComp<FTLMapComponent>(map) || HasComp<CEZTransitMapComponent>(map))
            return (Loc.GetString("wg-ghost-orbit-place-transit"), PlaceTransit);

        if (Transform(map).MapID == _ticker.DefaultMap)
            return (Loc.GetString("wg-ghost-orbit-place-sector"), PlaceSector);

        return (Name(map), PlaceOther);
    }

    /// <summary>
    /// Whether a point of interest is worth listing now: a nuke only while armed, the disk only out loose or in someone's
    /// hands or pockets, a drop beacon only once planted. The rest always are.
    /// </summary>
    private bool InterestActive(EntityUid uid)
    {
        if (TryComp<NukeComponent>(uid, out var nuke))
            return nuke.Status == NukeStatus.ARMED;

        if (TryComp<WGOrdnanceBeaconComponent>(uid, out var beacon))
            return beacon.LandsAt != null;

        if (HasComp<NukeDiskComponent>(uid))
        {
            return !_containers.TryGetOuterContainer(uid, Transform(uid), out var outer)
                   || HasComp<MobStateComponent>(outer.Owner);
        }

        return true;
    }

    /// <summary>Renews the caches for a target built on its own, unless a list was built just now.</summary>
    private void RefreshGrouping()
    {
        if (_groupedAt is not { } at || _timing.CurTime < at || _timing.CurTime - at > GroupingAge)
            BeginGrouping();
    }

    private void NoteHiddenHulls()
    {
        _hiddenHulls.Clear();
        var open = new HashSet<EntityUid>();
        var warps = AllEntityQuery<WarpPointComponent, TransformComponent>();
        while (warps.MoveNext(out _, out var warp, out var xform))
        {
            if (xform.GridUid is not { } grid)
                continue;

            if (warp.AdminOnly)
                _hiddenHulls.Add(grid);
            else
                open.Add(grid);
        }

        _hiddenHulls.ExceptWith(open);
    }

    private bool HullHidden(EntityUid grid) => _hiddenHulls.Contains(grid);

    /// <summary>Whether a grid is somebody's ship. A station, an outpost or a planet's ground is a site instead.</summary>
    private bool IsShip(EntityUid grid)
    {
        return HasComp<MapGridComponent>(grid) && !HasComp<MapComponent>(grid)
            && (HasComp<ShuttleDeedComponent>(grid) || HasComp<ShipOwnershipComponent>(grid));
    }

    /// <summary>
    /// Fills in the ship or site a target is aboard, and notes the site. Ordinary ghosts aren't told of a hull only
    /// admins may warp to.
    /// </summary>
    private void SetHull(ref GhostOrbitTarget target, EntityUid? grid, bool isAdmin)
    {
        if (grid is not { } hull || HasComp<MapComponent>(hull) || !isAdmin && HullHidden(hull))
            return;

        if (!IsShip(hull) && NoteSite(hull) == null)
            return;

        target.Hull = GetNetEntity(hull);
    }

    private GhostOrbitSite? NoteSite(EntityUid grid)
    {
        if (_sites.TryGetValue(grid, out var known))
            return known;

        GhostOrbitSite? site = null;
        var name = HullName(grid);
        if (!string.IsNullOrWhiteSpace(name))
        {
            var xform = Transform(grid);
            var place = new GhostOrbitTarget();
            SetPlace(ref place, xform);
            site = new GhostOrbitSite
            {
                Grid = GetNetEntity(grid),
                Name = name,
                Place = place.Place,
                PlaceOrder = place.PlaceOrder,
                Map = place.Map,
                Position = HullCentre(grid, xform),
            };
        }

        _sites[grid] = site;
        return site;
    }

    /// <summary>A hull's name: a ship's own, or the station a site belongs to.</summary>
    private string HullName(EntityUid grid)
    {
        return !IsShip(grid) && _station.GetOwningStation(grid) is { } station ? Name(station) : Name(grid);
    }

    private List<GhostOrbitSite> TakeSites()
    {
        var sites = new List<GhostOrbitSite>();
        foreach (var site in _sites.Values)
        {
            if (site is { } known)
                sites.Add(known);
        }

        return sites;
    }

    /// <summary>The middle of a hull, whose origin can lie off it.</summary>
    private Vector2 HullCentre(EntityUid grid, TransformComponent xform)
    {
        return TryComp<MapGridComponent>(grid, out var comp)
            ? Rounded(Vector2.Transform(comp.LocalAABB.Center, _transform.GetWorldMatrix(xform)))
            : Rounded(_transform.GetWorldPosition(xform));
    }

    private static Vector2 Rounded(Vector2 position) => new(MathF.Round(position.X), MathF.Round(position.Y));

    /// <summary>Fills in what only admins get: whose account plays the target, their playtime and whether they are an antagonist.</summary>
    private void SetAccount(ref GhostOrbitTarget target, NetUserId? user, EntityUid? mindId)
    {
        if (user is not { } id)
            return;

        var info = _accountInfo.GetCachedPlayerInfo(id);
        target.Username = info?.Username ?? (_player.TryGetPlayerData(id, out var data) ? data.UserName : null);
        target.Playtime = info?.OverallPlaytime;
        target.Antagonist = mindId != null && _roles.MindIsAntagonist(mindId);
    }

    /// <summary>Remembers which target an account plays, a living body before a dead one.</summary>
    private void NoteAccount(NetUserId user, GhostOrbitTarget target)
    {
        if (!_accounts.TryGetValue(user, out var known) || known.Category == GhostOrbitCategory.Dead && IsLivingPlayer(target.Category))
            _accounts[user] = target;
    }

    /// <summary>
    /// Points each ship at its owner. An admin's list goes by the owner's account. Everybody else's goes by the name on the
    /// deed, and only when exactly one listed character has it: the account would show that two characters are one player.
    /// </summary>
    private void LinkOwners(List<GhostOrbitTarget> targets, bool isAdmin)
    {
        var byName = new Dictionary<string, NetEntity>();
        foreach (var target in targets)
        {
            if (!IsLivingPlayer(target.Category) && target.Category != GhostOrbitCategory.Dead)
                continue;

            if (!byName.TryAdd(target.Name, target.Entity))
                byName[target.Name] = NetEntity.Invalid;
        }

        for (var i = 0; i < targets.Count; i++)
        {
            var ship = targets[i];
            if (ship.Category != GhostOrbitCategory.Ship)
                continue;

            if (isAdmin && TryGetEntity(ship.Entity, out var grid) && TryComp<ShipOwnershipComponent>(grid, out var ownership)
                && _accounts.TryGetValue(ownership.OwnerUserId, out var player))
                ship.Owner = player.Entity;
            else if (ship.OwnerName is { } name && byName.TryGetValue(name, out var named))
                ship.Owner = named;

            targets[i] = ship;
        }
    }

    private static bool IsLivingPlayer(GhostOrbitCategory category)
    {
        return category is GhostOrbitCategory.Alive or GhostOrbitCategory.Critical or GhostOrbitCategory.Xenonid
            or GhostOrbitCategory.Disconnected;
    }
}

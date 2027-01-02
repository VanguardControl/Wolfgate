using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Gatherable.Components;
using Content.Server._WG.Cathedral.Strange;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mining.Components;
using Content.Shared._WG.Cathedral.Relics;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Relics;

/// <summary>The Shipwright's Nail: driven into a hull it remembers how that was all round it, and puts it right, a piece at a time.</summary>
public sealed partial class WGRelicSystem
{
    /// <summary>Tiles round it that it minds.</summary>
    private const float Minds = 5f;

    /// <summary>How much it puts right before it has to be drawn and driven again.</summary>
    private const int MostMends = 40;

    private static readonly TimeSpan MendEvery = TimeSpan.FromSeconds(30), Driving = TimeSpan.FromSeconds(4);

    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private WGMirrorDockSystem _dock = default!;

    private void InitializeNail()
    {
        SubscribeLocalEvent<WGRelicComponent, WGDriveNailDoAfterEvent>(OnDriven);
        SubscribeLocalEvent<WGRelicComponent, WGDrawNailDoAfterEvent>(OnDrawn);
        SubscribeLocalEvent<WGDrivenNailComponent, InteractHandEvent>(OnGrasped);
    }

    private bool StartDriving(Entity<WGRelicComponent> ent, EntityUid user, EntityCoordinates at)
    {
        if (!TryHull(at, out var grid, out var tile))
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-relic-nail-nowhere"), user, user);
            return true;
        }

        var middle = _maps.GridTileToLocal(grid, grid, tile);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, Driving, new WGDriveNailDoAfterEvent(GetNetCoordinates(middle)), ent, null, ent) { BreakOnMove = true, NeedHand = true });
    }

    /// <summary>Whether there is a floor of some hull at a place, and not of a world.</summary>
    private bool TryHull(EntityCoordinates at, out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        (grid, tile) = (default, default);
        if (_transform.GetGrid(at) is not { } uid || HasComp<MapComponent>(uid) || !TryComp<MapGridComponent>(uid, out var comp))
            return false;

        grid = (uid, comp);
        tile = _maps.TileIndicesFor(uid, comp, at);
        return _maps.TryGetTileRef(uid, comp, tile, out var floor) && !Gone(floor.Tile);
    }

    private void OnDriven(Entity<WGRelicComponent> ent, ref WGDriveNailDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !TryHull(GetCoordinates(args.At), out var grid, out var tile) || !_hands.TryDrop(args.User, ent, checkActionBlocker: false))
            return;

        args.Handled = true;
        _transform.SetCoordinates(ent, _maps.GridTileToLocal(grid, grid, tile));
        _transform.AnchorEntity(ent, Transform(ent));
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _appearance.SetData(ent, WGRelicVisuals.Driven, true);
        var nail = EnsureComp<WGDrivenNailComponent>(ent);
        nail.Next = _timing.CurTime + MendEvery;
        nail.Left = MostMends;
        nail.Hull.Clear();
        foreach (var round in _maps.GetLocalTilesIntersecting(grid, grid, new Circle(tile + new Vector2(0.5f, 0.5f), Minds)))
        {
            var walls = _maps.GetAnchoredEntities(grid, grid, round.GridIndices).Where(IsHull).Select(wall => (EntProtoId) MetaData(wall).EntityPrototype!.ID).ToList();
            nail.Hull[round.GridIndices] = (round.Tile, walls);
        }

        // Hers is the ship that lies at the Mirror Dock from now on.
        _dock.Remember(grid);
    }

    /// <summary>Whether something is part of a hull that keeps the air in, and can be put up again as it was. Rock with something in it can't.</summary>
    private bool IsHull(EntityUid uid)
    {
        return HasComp<AirtightComponent>(uid) && HasComp<DamageableComponent>(uid) && !HasComp<DoorComponent>(uid) && !HasComp<OreVeinComponent>(uid)
               && !HasComp<GatherableComponent>(uid) && MetaData(uid).EntityPrototype is { } proto
               && !proto.Components.ContainsKey("Thruster") && !HasComp<ContainerManagerComponent>(uid);
    }

    private void OnGrasped(Entity<WGDrivenNailComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, Driving, new WGDrawNailDoAfterEvent(), ent, ent) { BreakOnMove = true, NeedHand = true });
    }

    private void OnDrawn(Entity<WGRelicComponent> ent, ref WGDrawNailDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !HasComp<WGDrivenNailComponent>(ent))
            return;

        args.Handled = true;
        RemComp<WGDrivenNailComponent>(ent);
        _appearance.SetData(ent, WGRelicVisuals.Driven, false);
        _transform.Unanchor(ent, Transform(ent));
        _hands.TryPickupAnyHand(args.User, ent);
    }

    private void UpdateNails(TimeSpan now)
    {
        var nails = EntityQueryEnumerator<WGDrivenNailComponent, WGRelicComponent, TransformComponent>();
        while (nails.MoveNext(out var uid, out var nail, out var relic, out var xform))
        {
            if (now < nail.Next || nail.Left <= 0)
                continue;

            nail.Next = now + MendEvery;
            if (xform.GridUid is { } hull && TryComp<MapGridComponent>(hull, out var grid) && Mend((uid, nail), (hull, grid), _maps.TileIndicesFor(hull, grid, xform.Coordinates)) is { } mended)
            {
                nail.Left--;
                _audio.PlayPvs(relic.Sound, _maps.GridTileToLocal(hull, grid, mended));
            }
        }
    }

    /// <summary>Puts one thing right, the nearest first: a floor that is gone, then a wall. Where it was; null if all is well.</summary>
    private Vector2i? Mend(Entity<WGDrivenNailComponent> ent, Entity<MapGridComponent> grid, Vector2i from)
    {
        foreach (var (tile, (floor, walls)) in ent.Comp.Hull.OrderBy(cell => (cell.Key - from).LengthSquared))
        {
            var now = _maps.TryGetTileRef(grid, grid, tile, out var under) ? under.Tile : Tile.Empty;
            if (Gone(now) && !Gone(floor))
            {
                _maps.SetTile(grid, grid, tile, floor);
                return tile;
            }

            if (walls.Count == 0 || Gone(now) || _maps.GetAnchoredEntities(grid, grid, tile).Any(HasComp<AirtightComponent>))
                continue;

            foreach (var wall in walls)
            {
                SpawnAtPosition(wall, _maps.GridTileToLocal(grid, grid, tile));
            }

            return tile;
        }

        return null;
    }

    /// <summary>Whether a tile is no floor: nothing at all, or only the lattice under one.</summary>
    private bool Gone(Tile tile) => tile.IsEmpty || _tiles[tile.TypeId] is ContentTileDefinition { ID: "Lattice" };
}

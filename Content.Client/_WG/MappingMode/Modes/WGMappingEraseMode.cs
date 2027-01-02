using System.Linq;
using Content.Client._WG.MappingTools;
using Content.Shared._WG.MappingMode;
using Content.Shared._WG.MappingTools;
using Content.Shared.Decals;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Robust.Client.ComponentTrees;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Placement;

namespace Content.Client._WG.MappingMode.Modes;

/// <summary>
/// Erase: a click removes the entity, tile or decal under the cursor, as the sub-choice says; a drag removes them
/// over a rectangle, on a grid or off every grid. Everything removes entities, decals and tiles; its click takes the
/// entity under the cursor, or the tile and its decals when there is none. Where several entities overlap and none is
/// hit exactly, a list of them lets the mapper pick one; a right click lists the decals and the tile as well.
/// </summary>
public sealed partial class WGMappingEraseMode(WGMappingBuildModeSystem modes) : WGMappingDragModeBase(modes)
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>Most entities the list under the cursor shows.</summary>
    private const int MaxListed = 12;

    /// <summary>Side of the box round the cursor that sprites must touch to count as under it.</summary>
    private const float CursorBox = 0.02f;

    public override WGMappingBuildMode Mode => WGMappingBuildMode.Erase;

    protected override Color PreviewColor => Color.FromHex("#ef5350");

    /// <summary>A drag may start in space, so loose entities off every grid can be erased too.</summary>
    protected override bool ResolvesGrid => true;

    protected override Box2i? Preview(EntityUid? grid, Vector2i start, Vector2i end, List<Vector2i> cells,
        ref Color color)
    {
        var box = Corners(start, end);
        if ((long) box.Width * box.Height > WGMappingModeLimits.MaxDrawCells)
            color = Color.FromHex("#ff1744");

        return box;
    }

    public override bool Secondary(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (Pressing || !IsDown(args))
            return base.Secondary(args);

        var position = Modes.ToMap(args.Coordinates);
        OpenList(EntitiesUnder(position), Modes.TryGetGridCell(position, out var grid, out var cell)
            ? (grid.Owner, cell)
            : null);
        return true;
    }

    protected override void Release(EntityUid? grid, Vector2i start, Vector2i end)
    {
        if (start == end)
        {
            Click(grid, start);
            return;
        }

        var box = Corners(start, end);
        if ((long) box.Width * box.Height > WGMappingModeLimits.MaxDrawCells)
        {
            Modes.Popup("wg-mapping-screen-too-many", ("max", WGMappingModeLimits.MaxDrawCells));
            return;
        }

        var target = Modes.EraseTarget;
        var all = target == WGMappingEraseTarget.Everything;

        // Everything goes top down: entities and decals before the floor under them.
        if (all || target == WGMappingEraseTarget.Entity)
        {
            var erase = new MappingToolsDrawEvent(grid is { } onGrid ? _entities.GetNetEntity(onGrid) : null,
                MappingDrawOp.EraseEntities, MappingToolsShapes.Rect(start, end, false), null, 0, null, Angle.Zero);
            if (grid == null)
                erase.Map = _entities.GetNetEntity(Modes.MapUid(PressPosition.MapId));

            Modes.SendDraw(erase);
        }

        if (grid is not { } gridUid)
            return;

        var net = _entities.GetNetEntity(gridUid);
        if (all || target == WGMappingEraseTarget.Decal)
        {
            Modes.SendDraw(new MappingToolsDrawEvent(net, MappingDrawOp.EraseDecals,
                MappingToolsShapes.Rect(start, end, false), null, 0, null, Angle.Zero));
        }

        if (all || target == WGMappingEraseTarget.Tile)
        {
            Modes.SendDraw(new MappingToolsDrawEvent(net, MappingDrawOp.SetTiles,
                MappingToolsShapes.Rect(start, end, false), ContentTileDefinition.SpaceID, 0, null, Angle.Zero));
        }
    }

    private void Click(EntityUid? grid, Vector2i cell)
    {
        var target = Modes.EraseTarget;
        if (target == WGMappingEraseTarget.Everything)
        {
            if (TryEraseClicked())
                return;

            if (grid is { } tileGrid && HasTile(tileGrid, cell))
            {
                SendEraseDecals(tileGrid, cell, null);
                SendEraseTile(tileGrid, cell);
            }

            return;
        }

        switch (target)
        {
            case WGMappingEraseTarget.Entity:
                TryEraseClicked();
                break;
            case WGMappingEraseTarget.Tile:
                if (grid is { } gridUid && HasTile(gridUid, cell))
                    SendEraseTile(gridUid, cell);

                break;
            case WGMappingEraseTarget.Decal:
                if (PressCoordinates.IsValid(_entities))
                    Modes.Send(new RequestDecalRemovalEvent(_entities.GetNetCoordinates(PressCoordinates)));

                break;
        }
    }

    /// <summary>
    /// Asks to remove the entity the press landed on: the one clicked exactly, else the only sprite under the cursor;
    /// with several and none clicked exactly, lists them. False when there was none.
    /// </summary>
    private bool TryEraseClicked()
    {
        var clicked = PressClicked;
        if (clicked.IsValid() && _entities.EntityExists(clicked) && Erasable(clicked))
        {
            SendErase(clicked);
            return true;
        }

        var under = EntitiesUnder(PressPosition);
        switch (under.Count)
        {
            case 0:
                return false;
            case 1:
                SendErase(under[0]);
                return true;
            default:
                OpenList(under, null);
                return true;
        }
    }

    private void SendErase(EntityUid target)
    {
        _entities.EntityNetManager.SendSystemNetworkMessage(new RequestEraseEntityEvent
        {
            Entity = _entities.GetNetEntity(target),
        });
    }

    /// <summary>Asks to remove a cell's decals, or only those of one id.</summary>
    private void SendEraseDecals(EntityUid grid, Vector2i cell, string? id)
    {
        Modes.SendDraw(new MappingToolsDrawEvent(_entities.GetNetEntity(grid), MappingDrawOp.EraseDecals,
            new List<Vector2i> { cell }, null, 0, id, Angle.Zero));
    }

    private void SendEraseTile(EntityUid grid, Vector2i cell)
    {
        Modes.SendDraw(new MappingToolsDrawEvent(_entities.GetNetEntity(grid), MappingDrawOp.SetTiles,
            new List<Vector2i> { cell }, ContentTileDefinition.SpaceID, 0, null, Angle.Zero));
    }

    /// <summary>
    /// The entities whose sprite bounds hold a map position, topmost first, as the engine eraser finds them; not only
    /// those whose origin is in the clicked cell. Players, ghosts and observers are left out.
    /// </summary>
    private List<EntityUid> EntitiesUnder(MapCoordinates position)
    {
        var found = new List<(EntityUid Uid, int Depth)>();
        if (position.MapId == MapId.Nullspace)
            return new List<EntityUid>();

        var tree = _entities.System<SpriteTreeSystem>();
        var box = Box2.CenteredAround(position.Position, new System.Numerics.Vector2(CursorBox));
        foreach (var entry in tree.QueryAabb(position.MapId, box, approx: false))
        {
            if (entry.Component.Visible && Erasable(entry.Uid))
                found.Add((entry.Uid, entry.Component.DrawDepth));
        }

        found.Sort((a, b) => b.Depth.CompareTo(a.Depth));
        return found.ConvertAll(f => f.Uid);
    }

    /// <summary>Whether the client would ask to erase an entity; the server checks again.</summary>
    private bool Erasable(EntityUid uid)
    {
        return uid != _player.LocalEntity &&
               !_entities.HasComponent<MapGridComponent>(uid) &&
               !_entities.HasComponent<MapComponent>(uid) &&
               !_entities.HasComponent<GhostComponent>(uid) &&
               !_entities.HasComponent<WGMappingObserverComponent>(uid);
    }

    /// <summary>
    /// A list at the mouse of the entities under the cursor, by name and prototype, and of a <paramref name="floor"/>
    /// cell's decals and tile; a pick erases it. Nothing opens when there is nothing to list.
    /// </summary>
    private void OpenList(List<EntityUid> entities, (EntityUid Grid, Vector2i Cell)? floor)
    {
        var decals = new List<string>();
        var tile = false;
        if (floor is { } at)
        {
            decals = _entities.System<MappingToolsSystem>().DecalsInCell(at.Grid, at.Cell);
            tile = HasTile(at.Grid, at.Cell);
        }

        if (entities.Count == 0 && decals.Count == 0 && !tile)
            return;

        var popup = new Popup();
        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#1b1b1e"),
                BorderColor = Color.FromHex("#4a4a55"),
                BorderThickness = new Thickness(1),
            },
        };
        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            MinWidth = 220,
            Margin = new Thickness(6),
        };
        list.AddChild(new Label { Text = Loc.GetString("wg-mapping-screen-erase-under-title") });

        void Add(string text, Action erase)
        {
            var button = new Button { Text = text, ClipText = true };
            button.OnPressed += _ =>
            {
                popup.Close();
                erase();
            };
            list.AddChild(button);
        }

        foreach (var uid in entities.Take(MaxListed))
        {
            var meta = _entities.GetComponent<MetaDataComponent>(uid);
            var target = uid;
            Add(Loc.GetString("wg-mapping-screen-erase-under-entry", ("name", meta.EntityName),
                    ("prototype", meta.EntityPrototype?.ID ?? "-")),
                () =>
                {
                    if (_entities.EntityExists(target))
                        SendErase(target);
                });
        }

        if (entities.Count > MaxListed)
        {
            list.AddChild(new Label
            {
                Text = Loc.GetString("wg-mapping-screen-erase-under-more", ("count", entities.Count - MaxListed)),
            });
        }

        if (floor is { } erased)
        {
            foreach (var id in decals)
            {
                Add(Loc.GetString("wg-mapping-screen-kind-decal", ("id", id)),
                    () => SendEraseDecals(erased.Grid, erased.Cell, id));
            }

            if (tile)
            {
                Add(Loc.GetString("wg-mapping-screen-kind-tile", ("id", Modes.TileIdAt(erased.Grid, erased.Cell))),
                    () => SendEraseTile(erased.Grid, erased.Cell));
            }
        }

        panel.AddChild(list);
        popup.AddChild(panel);
        popup.OpenAtMouse();
    }

    private bool HasTile(EntityUid grid, Vector2i cell)
    {
        return _entities.TryGetComponent(grid, out MapGridComponent? comp) && Modes.TileTypeAt((grid, comp), cell) != 0;
    }
}

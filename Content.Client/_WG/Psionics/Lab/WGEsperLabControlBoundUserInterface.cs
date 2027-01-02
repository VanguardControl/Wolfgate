using System.Numerics;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Doors.Components;
using Content.Shared.Tag;
using Robust.Client.UserInterface;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>The lab control console's window.</summary>
public sealed class WGEsperLabControlBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private static readonly ProtoId<TagPrototype> Window = "Window";

    /// <summary>Tiles round the console whose walls are drawn: the desk's reach, and the wall past it.</summary>
    private const int Reach = 16;

    [ViewVariables]
    private WGEsperLabControlWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGEsperLabControlWindow>();
        _window.OnSend += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not WGEsperLabControlState lab || _window == null)
            return;

        _window.UpdateState(lab);
        Survey(_window);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is WGEsperRegisterMessage register)
            _window?.UpdateRegister(register);
    }

    /// <summary>Reads the room off the grid the player can already see, so the plan has walls to stand its marks in.</summary>
    private void Survey(WGEsperLabControlWindow window)
    {
        var xform = EntMan.GetComponent<TransformComponent>(Owner);
        if (xform.GridUid is not { } grid || !EntMan.TryGetComponent<MapGridComponent>(grid, out var comp))
            return;

        var maps = EntMan.System<SharedMapSystem>();
        var tags = EntMan.System<TagSystem>();
        var centre = maps.TileIndicesFor(grid, comp, xform.Coordinates);
        var cells = new Dictionary<Vector2i, WGEsperLabCell>();
        for (var x = -Reach; x <= Reach; x++)
        {
            for (var y = -Reach; y <= Reach; y++)
            {
                var offset = new Vector2i(x, y);
                if (!maps.TryGetTileRef(grid, comp, centre + offset, out var tile) || tile.Tile.IsEmpty)
                    continue;

                var cell = WGEsperLabCell.Floor;
                foreach (var uid in maps.GetAnchoredEntities(grid, comp, centre + offset))
                {
                    if (EntMan.HasComponent<DoorComponent>(uid))
                        cell = WGEsperLabCell.Door;
                    else if (EntMan.TryGetComponent<OccluderComponent>(uid, out var occluder) && occluder.Enabled)
                        cell = WGEsperLabCell.Wall;
                    else if (tags.HasTag(uid, Window))
                        cell = WGEsperLabCell.Glass;
                    else
                        continue;

                    break;
                }

                cells[offset] = cell;
            }
        }

        // The marks are measured from the desk's own position; this is where its tile starts.
        var corner = maps.GridTileToLocal(grid, comp, centre).Position - xform.LocalPosition - new Vector2(0.5f);
        window.ShowRoom(cells, corner);
    }
}

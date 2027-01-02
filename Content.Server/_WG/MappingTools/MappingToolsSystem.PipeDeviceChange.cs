using Content.Server.Atmos.Piping.Components;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._WG.MappingTools;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Database;
using Content.Shared.NodeContainer;
using Content.Shared.NodeContainer.NodeGroups;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.MappingTools;

public sealed partial class MappingToolsSystem
{
    private const string HalfPipe = "GasPipeHalf";

    /// <summary>
    /// Moves the atmos device on a cell to the spec's pipe layer and paints it, keeping the entity and so its links
    /// and settings. One undoable edit.
    /// </summary>
    private void ChangePipeDevice(ICommonSession session, Entity<MapGridComponent> grid, EntityUid map,
        MappingToolsDrawEvent ev)
    {
        LastPipeReport = null;
        if (ev.Pipes is not { } spec || !Enum.IsDefined(spec.Layer) || ev.Cells.Count != 1)
        {
            RefusePipes(session, ev, "wg-mapping-tools-draw-bad");
            return;
        }

        var cell = ev.Cells[0];
        if (DeviceToChange(grid, cell, spec.Layer, out var refusal) is not { } device)
        {
            RefusePipes(session, ev, refusal, ("layer", (int) spec.Layer + 1));
            return;
        }

        if (!IsSelectable(device))
        {
            RefusePipes(session, ev, "wg-mapping-tools-protected");
            return;
        }

        var edit = new MappingEdit("wg-mapping-tools-edit-change-pipe-device");
        if (TryComp(device, out AtmosPipeLayersComponent? layers) && layers.CurrentPipeLayer != spec.Layer)
            edit.PipeLayers.Add(new MappingPipeLayerChange(GetRef(device), layers.CurrentPipeLayer, spec.Layer));

        var color = spec.Color ?? (spec.AutoColor ? ColorBeside(grid, cell, device, spec.Layer) : null);
        if (color is { } wanted && TryComp(device, out AtmosPipeColorComponent? paint) && paint.Color != wanted)
            edit.PipeColors.Add(new MappingPipeColorChange(GetRef(device), paint.Color, wanted));

        if (edit.IsEmpty)
        {
            RefusePipes(session, ev, "wg-mapping-tools-pipes-change-nothing");
            return;
        }

        var check = new WGMappingCanEditEvent(session, map, WGMappingEditKind.Edit)
        {
            Grid = grid.Owner,
            Cells = Bounds(ev.Cells),
            SelectionCells = 1,
            TouchedEntities = 1,
        };

        if (!CanDrawPipes(session, ev, check))
            return;

        Commit(session, edit);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{session:player} used mapping tools to change {ToPrettyString(device):device} to layer {spec.Layer}");
    }

    /// <summary>
    /// The device on a cell a layer change is meant for: one on another layer with room on the wanted one, else the
    /// one already there. Null with the reason when there is none.
    /// </summary>
    private EntityUid? DeviceToChange(Entity<MapGridComponent> grid, Vector2i cell, AtmosPipeLayer layer,
        out string refusal)
    {
        refusal = "wg-mapping-tools-pipes-change-none";
        var taken = PipeDirection.None;
        var wanted = new List<PipeNode>();
        CollectNodes(grid, cell, layer, wanted);
        foreach (var node in wanted)
        {
            taken |= node.CurrentPipeDirection;
        }

        EntityUid? there = null;
        var anchored = new List<EntityUid>();
        _map.GetAnchoredEntities(grid, cell, anchored);
        foreach (var uid in anchored)
        {
            // A half pipe is in the device box but is a pipe's end here, which a device can't move onto.
            var id = PrimaryIdOf(uid);
            if (!MappingToolsPipeDevices.Contains(id) || id == HalfPipe)
                continue;

            var ports = PortsOf(uid);
            if (TryComp(uid, out AtmosPipeLayersComponent? layers) && layers.CurrentPipeLayer == layer)
            {
                there ??= uid;
                continue;
            }

            if (layers == null || layers.PipeLayersLocked || (int) layer >= layers.NumberOfPipeLayers)
            {
                refusal = "wg-mapping-tools-pipes-change-no-layer";
                continue;
            }

            if ((ports & taken) != PipeDirection.None)
            {
                refusal = "wg-mapping-tools-pipes-change-blocked";
                continue;
            }

            return uid;
        }

        return there;
    }

    /// <summary>A device's prototype on the primary layer, for one placed from a layer alternative.</summary>
    private string? PrimaryIdOf(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } prototype)
            return null;

        return TryComp(uid, out AtmosPipeLayersComponent? layers) &&
               _pipeLayers.TryGetAlternativePrototype(layers, AtmosPipeLayer.Primary, out var primary)
            ? primary.Id
            : prototype.ID;
    }

    /// <summary>The sides an entity's pipe nodes open to as it stands.</summary>
    private PipeDirection PortsOf(EntityUid uid)
    {
        var ports = PipeDirection.None;
        if (!TryComp(uid, out NodeContainerComponent? container))
            return ports;

        foreach (var node in container.Nodes.Values)
        {
            if (node is PipeNode { NodeGroupID: NodeGroupID.Pipe } pipe)
                ports |= pipe.CurrentPipeDirection;
        }

        return ports;
    }

    /// <summary>The colour of the first pipe on a layer that faces one of an entity's ports.</summary>
    private Color? ColorBeside(Entity<MapGridComponent> grid, Vector2i cell, EntityUid uid, AtmosPipeLayer layer)
    {
        var ports = PortsOf(uid);
        var nodes = new List<PipeNode>();
        foreach (var side in MappingToolsPipes.Sides)
        {
            if (!ports.HasDirection(side))
                continue;

            nodes.Clear();
            CollectNodes(grid, MappingToolsPipes.Step(cell, side), layer, nodes);
            foreach (var node in nodes)
            {
                if (node.CurrentPipeDirection.HasDirection(side.GetOpposite()) &&
                    TryComp(node.Owner, out AtmosPipeColorComponent? paint))
                {
                    return paint.Color;
                }
            }
        }

        return null;
    }

    /// <summary>Puts a device on a pipe layer, if it still exists.</summary>
    private void SetPipeDeviceLayer(EntityUid uid, AtmosPipeLayer layer)
    {
        if (!TerminatingOrDeleted(uid) && TryComp(uid, out AtmosPipeLayersComponent? layers))
            _pipeLayers.SetPipeLayer((uid, layers), layer);
    }
}

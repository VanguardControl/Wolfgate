using Content.Client.Power.Visualizers;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Shared.Map.Components;

namespace Content.Client._WG.MappingTools;

/// <summary>
/// Joins a cable the client has placed ahead of the server to the cables beside it. Only the server works out cable
/// connections, so until it answers the cable would show as a loose coil.
/// </summary>
public sealed partial class WGPredictedCableSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private static readonly (Vector2i Offset, WireVisDirFlags Side, WireVisDirFlags Opposite)[] Sides =
    {
        (new Vector2i(0, 1), WireVisDirFlags.North, WireVisDirFlags.South),
        (new Vector2i(0, -1), WireVisDirFlags.South, WireVisDirFlags.North),
        (new Vector2i(1, 0), WireVisDirFlags.East, WireVisDirFlags.West),
        (new Vector2i(-1, 0), WireVisDirFlags.West, WireVisDirFlags.East),
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CableVisualizerComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<CableVisualizerComponent> ent, ref ComponentStartup args)
    {
        if (!IsClientSide(ent))
            return;

        var xform = Transform(ent);
        if (!xform.Anchored || !TryComp(xform.GridUid, out MapGridComponent? grid))
            return;

        var gridUid = xform.GridUid.Value;
        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var mask = WireVisDirFlags.None;
        foreach (var (offset, side, opposite) in Sides)
        {
            foreach (var other in _map.GetAnchoredEntities(gridUid, grid, tile + offset))
            {
                if (!TryComp(other, out CableVisualizerComponent? cable) || cable.StatePrefix != ent.Comp.StatePrefix)
                    continue;

                mask |= side;
                _appearance.TryGetData(other, WireVisVisuals.ConnectedMask, out WireVisDirFlags joined);
                // A change made while predicting is undone when the server's state arrives.
                _appearance.SetData(other, WireVisVisuals.ConnectedMask, joined | opposite);
            }
        }

        _appearance.SetData(ent, WireVisVisuals.ConnectedMask, mask);
    }
}

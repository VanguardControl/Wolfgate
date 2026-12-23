using Content.Shared._WG.DockingTube;
using Robust.Shared.Map;

namespace Content.Shared._Mono.ShipRepair;

public abstract partial class SharedShipRepairSystem
{
    [Dependency] private ITileDefinitionManager _wgTiles = default!;

    /// <summary>Whether a tile is the floor of an extended docking tube, which a repair snapshot leaves out.</summary>
    private bool WgIsPassageFloor(Tile tile) => tile.TypeId == _wgTiles[WGDockingTubeFloor.Id.Id].TileId;
}

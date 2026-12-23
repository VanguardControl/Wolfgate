using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.DockingTube;

/// <summary>The floor of an extended docking tube. Nothing else uses it, so a tile of it always belongs to a tube.</summary>
public static class WGDockingTubeFloor
{
    public static readonly ProtoId<ContentTileDefinition> Id = "WGDockingTubeFloor";
}

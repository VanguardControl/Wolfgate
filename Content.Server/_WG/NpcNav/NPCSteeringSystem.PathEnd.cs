using Content.Server.NPC.Components;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCSteeringSystem
{
    /// <summary>
    /// Whether a path to the goal would end on the tile the NPC stands on. The pathfinder measures the goal's range from
    /// the middle of a tile, so the NPC itself can still be a step out of range there. It walks that step straight.
    /// </summary>
    private bool WgPathEndsHere(NPCSteeringComponent steering, TransformComponent xform)
    {
        return _pathfindingSystem.GetPoly(xform.Coordinates) is { } here
               && here.Coordinates.TryDistance(EntityManager, steering.Coordinates, out var distance)
               && distance <= steering.Range;
    }
}

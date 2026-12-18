using Content.Shared._WG.Barricades;
using Content.Shared._WG.Wolfmed.Autodoc;

namespace Content.Server.NPC.Pathfinding;

public sealed partial class PathfindingSystem
{
    /// <summary>Whether a climbable thing turns every climber away: it is topped with barbed wire, or is an autodoc.</summary>
    private bool WgRefusesClimbers(EntityUid uid)
    {
        return TryComp<BarbedComponent>(uid, out var barbed) && barbed.IsBarbed || HasComp<AutodocComponent>(uid);
    }

    /// <summary>Has the navmesh read the ground round an entity again, after a change that moved nothing.</summary>
    public void WgReread(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is { } grid)
            DirtyChunk(grid, xform.Coordinates);
    }
}

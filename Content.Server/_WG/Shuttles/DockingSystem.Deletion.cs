using Content.Server.Shuttles.Components;

namespace Content.Server.Shuttles.Systems;

public sealed partial class DockingSystem
{
    /// <summary>
    /// Undocks a port that is being deleted, while both ends still have their transforms. The engine says nothing about the
    /// anchor of a deleted entity, so without this the other port would stay docked with an entity that is gone.
    /// </summary>
    public void WgUndockDeleted(Entity<DockingComponent> dock)
    {
        if (dock.Comp.DockedWith is not { } with)
            return;

        var other = TerminatingOrDeleted(with) ? null : CompOrNull<DockingComponent>(with);
        if (other != null && Transform(dock).GridUid is { } grid && !Terminating(grid) && Transform(with).GridUid != null)
        {
            Undock(dock);
            return;
        }

        // Nobody is told about a port whose whole ship goes: they would work on a grid that is being deleted.
        _pathfinding.RemovePortal(dock.Comp.PathfindHandle);
        dock.Comp.DockedWith = null;
        if (other == null || other.DockedWith != dock.Owner)
            return;

        other.DockedWith = null;
        other.DockJoint = null;
        other.DockJointId = null;
        if (Transform(with).MapUid is not { } map || Terminating(map))
            return;

        OnUndock(with);
        _console.RefreshShuttleConsoles();
    }
}
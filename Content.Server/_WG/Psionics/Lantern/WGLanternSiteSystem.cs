using Content.Server.Research.Systems;
using Content.Shared.Popups;
using Content.Shared.Research.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lantern;

/// <summary>
/// Where the Lantern anchor can stand. A mapper sets the footing down in the middle of Lantern Post; nobody can see or touch
/// it until the research server aboard knows the anchor. Then it draws itself on the floor, to be built there and nowhere else.
/// </summary>
public sealed partial class WGLanternSiteSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ResearchSystem _research = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGLanternSiteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var site, out var xform))
        {
            Tick((uid, site), xform);
        }
    }

    /// <summary>Offers the research to the ASF's servers aboard, and lays the footing once one of them has it.</summary>
    private void Tick(Entity<WGLanternSiteComponent> ent, TransformComponent xform)
    {
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var known = !ent.Comp.NeedsResearch;
        var servers = EntityQueryEnumerator<ResearchServerComponent, TechnologyDatabaseComponent, TransformComponent>();
        while (servers.MoveNext(out var server, out _, out var db, out var at))
        {
            if (at.GridUid != grid)
                continue;

            if (_research.Studies((server, db), ent.Comp.Beside))
                _research.AddDiscipline((server, db), ent.Comp.Discipline);
            known |= _research.IsTechnologyUnlocked(server, ent.Comp.Technology, db);
        }

        if (!known || Standing((grid, gridComp), xform))
            return;

        SpawnAttachedTo(ent.Comp.Plan, xform.Coordinates);
        _popup.PopupCoordinates(Loc.GetString("wg-lantern-site-wakes"), xform.Coordinates, PopupType.Medium);
    }

    /// <summary>Whether the anchor stands here already, at any stage. If it is ever destroyed, the footing lies bare again.</summary>
    private bool Standing(Entity<MapGridComponent> grid, TransformComponent site)
    {
        foreach (var other in _map.GetAnchoredEntities(grid, site.Coordinates))
        {
            if (HasComp<WGLanternAnchorComponent>(other) && !TerminatingOrDeleted(other))
                return true;
        }

        return false;
    }
}

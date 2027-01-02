using Content.Server._WG.RaceSkrell.Dream;
using Content.Server._WG.Srom;

namespace Content.Server._WG.Lattice;

/// <summary>
/// A player who walks a shared dream is still where their sleeping body lies. The Lattice counts that body, and what hits it
/// hard takes them back to it.
/// </summary>
public sealed partial class WGLatticeSystem
{
    [Dependency] private WGSkrellDreamSystem _dreams = default!;
    [Dependency] private WGSromSystem _srom = default!;

    /// <summary>The body a player is really in: their own, or the one that sleeps while they walk a dream.</summary>
    private EntityUid BodyOf(EntityUid attached)
    {
        return CompOrNull<WGSkrellDreamSelfComponent>(attached)?.Body ?? _srom.BodyOf(attached) ?? attached;
    }

    /// <summary>Wakes every dreamer the shockwave goes through, so that it hits them like anyone else.</summary>
    private void WakeDreamers(EntityUid? map, float from, float front)
    {
        var reached = new List<EntityUid>();
        var dreamers = EntityQueryEnumerator<WGSkrellDreamerComponent, TransformComponent>();
        while (dreamers.MoveNext(out var uid, out _, out var xform))
        {
            if (Reaches(xform))
                reached.Add(uid);
        }

        foreach (var uid in reached)
        {
            _dreams.Wake(uid, "wg-shared-dream-hurt");
        }

        reached.Clear();
        var sleepers = EntityQueryEnumerator<WGSromSleeperComponent, TransformComponent>();
        while (sleepers.MoveNext(out var uid, out _, out var xform))
        {
            if (Reaches(xform))
                reached.Add(uid);
        }

        foreach (var uid in reached)
        {
            _srom.WakeBody(uid);
        }

        return;

        bool Reaches(TransformComponent xform)
        {
            if (xform.GridUid is { } grid)
                return _waveGrids.Contains(grid);

            var distance = _transform.GetWorldPosition(xform).Length();
            return map != null && xform.MapUid == map && distance > from && distance <= front;
        }
    }
}

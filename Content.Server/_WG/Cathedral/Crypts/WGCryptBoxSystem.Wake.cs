using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Laws;

namespace Content.Server._WG.Cathedral.Crypts;

/// <summary>What a playing box does: a pilgrim who hears two lines wakes for good, and a player who joined opens their eyes.</summary>
public sealed partial class WGCryptBoxSystem
{
    /// <summary>Tiles at which a box knows whoever is on it, and within which they hear that it is them.</summary>
    private const float Knows = 12f, Hears = 2f;

    /// <summary>Lines in a row it takes.</summary>
    private const int Wakes = 2;

    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;

    /// <summary>The body of whoever is on a box, if there is one.</summary>
    private EntityUid? Owner(WGRecorderComponent box)
    {
        if (box.Kind == WGRecorderKind.Joined)
            return box.Body;

        return box.Walks >= 0 && _table.TryGetTable(out var ground) && box.Walks < ground.Value.Comp.Bodies.Length ? ground.Value.Comp.Bodies[box.Walks] : null;
    }

    private bool Near(EntityUid box, EntityUid? owner, float reach)
    {
        if (owner is not { } who || TerminatingOrDeleted(who) || !_mobs.IsAlive(who))
            return false;

        var (here, there) = (_transform.GetMapCoordinates(box), _transform.GetMapCoordinates(who));
        return here.MapId == there.MapId && (here.Position - there.Position).Length() <= reach;
    }

    /// <summary>A line has been played: what whoever is on it makes of that, if they are beside it.</summary>
    private void Reaches(Entity<WGRecorderComponent> ent, EntityUid by, TimeSpan now)
    {
        if (ent.Comp.Kind == WGRecorderKind.Ship || Owner(ent.Comp) is not { } owner || !Near(ent, owner, Hears))
        {
            ent.Comp.Heard = 0;
            return;
        }

        if (ent.Comp.Kind == WGRecorderKind.Joined)
        {
            // Once a breath, or somebody could hold their eyes open with it.
            if (ent.Comp.Opened != WGCathedralBreath.Count(now))
                _sight.Glimpse(owner, now + LineTakes);
            ent.Comp.Opened = WGCathedralBreath.Count(now);
            return;
        }

        if (++ent.Comp.Heard >= Wakes && TryComp<WGTimetableWalkerComponent>(owner, out var walker) && !walker.Led)
            Wake(ent, (owner, walker), by);
    }

    /// <summary>They stop, out of step, and are themselves again. Nobody walks in their place.</summary>
    private void Wake(Entity<WGRecorderComponent> ent, Entity<WGTimetableWalkerComponent> walker, EntityUid by)
    {
        var uid = walker.Owner;
        _table.Lose(walker);
        _table.Release(walker);
        _meta.SetEntityName(uid, ent.Comp.Whose);
        _dissenters.Free(uid, by, Loc.GetString($"wg-cathedral-recorder-{ent.Comp.Set}-woken"));
        ent.Comp.Walks = -1;
        Log.Info($"{ToPrettyString(by)} woke {ToPrettyString(uid)}.");
    }
}

using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.People;

/// <summary>Has the Shard's people go home and stay there for a while: what is left on the roads isn't one of them.</summary>
public sealed partial class WGTimetableSystem
{
    /// <summary>Seconds of the turn between two looks at where somebody lives.</summary>
    private const int HomeEvery = 3;

    /// <summary>Whether everybody has been called in.</summary>
    public bool CalledIn(WGTimetableComponent table) => _timing.CurTime < table.CalledIn;

    /// <summary>Calls everybody in until so late, or lets them out again if that is now.</summary>
    public void CallIn(Entity<WGTimetableComponent> ground, TimeSpan until)
    {
        ground.Comp.CalledIn = until;
        // They look about them at once.
        ground.Comp.NextLook = TimeSpan.Zero;
    }

    /// <summary>Sends one line home while everybody is called in. True once it is done.</summary>
    private bool KeepIn(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, int line, TimeSpan now)
    {
        if (now >= ground.Comp.CalledIn || ground.Comp.Table!.SquadOf(line) >= 0)
            return false;

        if (ground.Comp.Bodies[line] is not { } body)
            return true;

        if (TerminatingOrDeleted(body))
            return false;

        if (!IsLoose(ground, body) || !TryComp<WGTimetableWalkerComponent>(body, out var walker) || walker.Led)
            return true;

        if (!walker.Lost)
        {
            Lose((body, walker));
            // It isn't trouble: they needn't calm down first.
            walker.Troubled = now - CalmFor;
        }

        var at = _transform.GetWorldPosition(body) - layer.Centre;
        var home = walker.FallIn is { } door && door.TryDistance(EntityManager, _transform, Transform(body).Coordinates, out var left) && left < 1.5f;
        if (Nearest(at) <= Near && (!home || OnScreen(at)) || !_mobs.IsAlive(body) || _senses.InContact(body))
            return true;

        Settle((body, walker));
        PutAway(ground, body);
        return true;
    }

    /// <summary>Whether a place is on any player's screen.</summary>
    private bool OnScreen(Vector2 at)
    {
        foreach (var (mob, player, ghost) in _near)
        {
            if (!ghost && _eyes.IsOnScreen(mob, at - player))
                return true;
        }

        return false;
    }

    /// <summary>Has somebody who has been called in make for their own door.</summary>
    private void GoHome(Entity<WGTimetableWalkerComponent> ent, Vector2 at, WGCathedralLayerComponent layer, WGTimetableComponent table)
    {
        if (ent.Comp.FallIn != null)
            return;

        var spot = HomeOf(ent.Comp.Ground, table, ent.Comp.Line, at) ?? at;
        ent.Comp.FallIn = new EntityCoordinates(ent.Comp.Ground, layer.Centre + spot);
        ent.Comp.FallInAt = table.CalledIn;
        ent.Comp.Revision++;
    }

    /// <summary>Where somebody lives, from the middle of the church: the door their line goes in by, or else the nearest village.</summary>
    private Vector2? HomeOf(EntityUid ground, WGTimetableComponent table, int line, Vector2 at)
    {
        for (var walked = 0; walked < WGTimetableLine.Turn; walked += HomeEvery)
        {
            var place = table.Table!.Lines[line].WhereWalked(walked);
            if (place.Doing == WGDoing.Home)
                return place.At;
        }

        return CompOrNull<WGCathedralLandComponent>(ground)?.Plan?.Sites.Where(site => site.Kind == WGCathedralSiteKind.Village)
            .OrderBy(site => ((Vector2) site.Heart - at).LengthSquared()).Select(site => (Vector2?) site.Heart).FirstOrDefault();
    }
}

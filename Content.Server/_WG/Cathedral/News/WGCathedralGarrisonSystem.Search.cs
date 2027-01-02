using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;

namespace Content.Server._WG.Cathedral.News;

/// <summary>The search: half the squads that are free walk out from a place, further each time, and look at whatever they come upon.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    /// <summary>Tiles from the middle that each round of a search goes out to, and how far round a squad goes on the last one.</summary>
    private static readonly float[] Rings = { 0f, 12f, 28f, 44f };

    private static readonly Angle Onward = Angle.FromDegrees(50);

    /// <summary>How long a search goes on once they are there, and how long they stand and look at each place.</summary>
    private static readonly TimeSpan SearchFor = TimeSpan.FromMinutes(3), LooksAbout = TimeSpan.FromSeconds(8);

    /// <summary>Sends the nearest half of the idle squads to search round a place on the map. Returns how many went.</summary>
    public int Search(Vector2 middle)
    {
        if (!TryGet(out var ground, out var garrison) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return 0;

        var now = _timing.CurTime;
        var free = garrison.Squads.Where(squad => IsFree(ground, squad))
            .Select(squad => (Squad: squad, Place: Place(ground, layer, squad, now)))
            .Where(pair => pair.Place != null)
            .OrderBy(pair => (pair.Place!.Value - middle).LengthSquared())
            .Select(pair => pair.Squad).ToList();
        var going = free.Take((free.Count + 1) / 2).ToList();
        for (var i = 0; i < going.Count; i++)
        {
            Send(ground, layer, going[i], middle, true, now);
            if (going[i].Errand is { } errand)
                errand.Search = new WGBeadleSearch { Middle = middle, Angle = Angle.FromDegrees(360f * i / going.Count), Until = errand.Due + SearchFor };
        }

        return going.Count(squad => squad.Errand != null);
    }

    /// <summary>Has a squad go on to the next place of its search. False once they have looked for long enough.</summary>
    private bool SearchOn(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, WGBeadleSearch search, TimeSpan now)
    {
        if (now >= search.Until)
            return false;

        search.Leg++;
        if (search.Leg >= Rings.Length)
            search.Angle += Onward;

        var to = search.Middle + search.Angle.ToVec() * Rings[Math.Min(search.Leg, Rings.Length - 1)];
        // Nobody looks for anybody past the edge of the world.
        if ((to - layer.Centre).Length() > layer.Radius - 4f)
            to = layer.Centre + Vector2.Normalize(to - layer.Centre) * (layer.Radius - 4f);

        Send(ground, layer, squad, _transform.ToMapCoordinates(_squads.Footing(ground, to)).Position, true, now);
        if (squad.Errand is not { } errand)
            return false;

        errand.Search = search;
        return true;
    }
}

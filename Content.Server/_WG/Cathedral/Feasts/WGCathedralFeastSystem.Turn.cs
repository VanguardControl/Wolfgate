using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.News;
using Content.Server.Pointing.EntitySystems;
using Content.Shared._WG.Cathedral.Land;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Feasts;

/// <summary>What the Shard's people do on the evening of alms for whoever gives them something.</summary>
public sealed partial class WGCathedralFeastSystem
{
    /// <summary>Tiles off that beadles are sent the wrong way, and that a chapel has to be for the way to it to be worth showing.</summary>
    private const float Astray = 45f, WorthShowing = 24f;

    /// <summary>How often they show somebody the way, how far from themselves they point, and how many ways they have to lie.</summary>
    private const float Shows = 0.5f, Points = 4f;
    private const int Lies = 3;

    [Dependency] private PointingSystem _pointing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;

    /// <summary>One turn for one gift. They send whoever is after somebody the wrong way, or show them to a chapel. Returns what they say, or null if they do no more than look away.</summary>
    private string? Turn(EntityUid pilgrim, EntityUid giver)
    {
        var here = _transform.GetWorldPosition(giver);
        if (_news.After(giver) is { } after)
        {
            // Nobody believes it who can see for themselves.
            if (after.Sees)
                return Loc.GetString("wg-cathedral-feast-turn-seen");

            var back = _transform.GetWorldPosition(after.Who) - here;
            back = back.LengthSquared() < 0.01f ? _random.NextAngle().ToVec() : Vector2.Normalize(back);
            _garrison.Mislead(giver, here + back * Astray);
            _news.Forgive(giver);
            Point(pilgrim, back);
            return Loc.GetString($"wg-cathedral-feast-turn-away-{_random.Next(Lies) + 1}");
        }

        if (!_random.Prob(Shows) || !_world.TryGetGround(out var ground) || ground.Value.Owner != Transform(giver).MapUid || ground.Value.Comp.Plan is not { } plan
            || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return null;

        var chapel = plan.Chapels.MinBy(one => (one.Centre + layer.Centre - here).LengthSquared());
        var way = chapel.Centre + layer.Centre - here;
        if (way.Length() < WorthShowing)
            return null;

        Point(pilgrim, Vector2.Normalize(way));
        return Loc.GetString("wg-cathedral-feast-turn-shows", ("chapel", _news.NameOf(chapel.Kind)));
    }

    private void Point(EntityUid pilgrim, Vector2 way)
    {
        _pointing.PointAt(pilgrim, _transform.ToCoordinates(new MapCoordinates(_transform.GetWorldPosition(pilgrim) + way * Points, Transform(pilgrim).MapID)));
    }
}

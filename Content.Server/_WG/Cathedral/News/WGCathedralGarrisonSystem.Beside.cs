using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.NpcSquads;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What a squad does about a crew it may not strike at for the Sultan's hymn: it walks level with them, out of the truce, until the music stops.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    /// <summary>Tiles to the side of the hymn at which they walk, how much further out each squad after the first does, and how far ahead of it they make for while it moves.</summary>
    private const float Level = WGCathedralProcessionSystem.Truce + 2f, Further = 3.5f, Ahead = 5f;

    /// <summary>Tiles from the hymn past which one of them no longer has it in mind.</summary>
    private const float LosesHymn = 24f;

    /// <summary>Lines they have for it in <c>news.ftl</c>.</summary>
    private const int BesideLines = 3;

    private static readonly TimeSpan WordAgain = TimeSpan.FromMinutes(1);

    [Dependency] private WGCathedralProcessionSystem _procession = default!;

    /// <summary>Has a squad keep beside somebody it minds and may not strike at. False if there is nobody like that, or somebody it may.</summary>
    private bool WalksBeside(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, List<EntityUid> men, TimeSpan now)
    {
        if (squad.Question != null || squad.Errand is { Stage: not WGErrandStage.In } || !TryComp<WGSquadComponent>(squad.Order, out var order)
            || men.Any(man => _senses.InContact(man)) || KeptFrom(ground, men) is not { } hymn)
        {
            squad.Hymn = null;
            return false;
        }

        squad.Troubled = now;
        squad.FallIn = null;
        if (squad.Errand != null)
            Return(ground, squad, now);

        var at = At(hymn);
        if (squad.Hymn != hymn)
        {
            (squad.Hymn, squad.HymnAt, squad.NextLed) = (hymn, at, now);
            if (now >= squad.NextWord && !_stroke.Held && _feasts.On?.Mute != true)
            {
                squad.NextWord = now + WordAgain;
                Say(men[0], $"wg-cathedral-beadle-beside-{_random.Next(BesideLines) + 1}");
            }
        }

        // Once they are there they stand and look, for as long as it takes.
        if (order.Order == WGSquadOrder.Hold)
        {
            foreach (var man in men)
            {
                _face.TryFaceCoordinates(man, at);
            }
        }

        if (now < squad.NextLed)
            return true;

        squad.NextLed = now + LedAgain;
        var way = at - squad.HymnAt;
        squad.HymnAt = at;
        var off = Middle(men) - at;
        var side = off.LengthSquared() < 0.01f ? Vector2.UnitX : Vector2.Normalize(off);
        var moves = way.Length() > LedMoved;
        if (moves)
        {
            way = Vector2.Normalize(way);
            side = new Vector2(-way.Y, way.X) * (Vector2.Dot(off, new Vector2(-way.Y, way.X)) < 0f ? -1f : 1f);
        }
        // Whoever has stopped is waited for where they stand, unless that is too near or too far.
        else if (men.All(man => (At(man) - at).Length() >= WGCathedralProcessionSystem.Truce) && off.Length() <= Out(ground, squad) + 2f)
            return true;

        var to = at + side * Out(ground, squad) + (moves ? way * Ahead : Vector2.Zero);
        _squads.Command((squad.Order!.Value, order), WGSquadOrder.Move, _squads.Footing(ground, to, Middle(men)), new List<EntityCoordinates>(), together: true);
        return true;
    }

    /// <summary>How far from the hymn a squad walks: the first beside it nearest, and the others outside that.</summary>
    private float Out(Entity<WGTimetableComponent> ground, WGBeadleSquad squad)
    {
        return Level + Further * Comp<WGCathedralGarrisonComponent>(ground).Squads.Count(other => other.Index < squad.Index && other.Hymn == squad.Hymn);
    }

    /// <summary>Whoever carries the hymn that keeps a squad from somebody it wonders about.</summary>
    private EntityUid? KeptFrom(Entity<WGTimetableComponent> ground, List<EntityUid> men)
    {
        foreach (var man in men)
        {
            if (!TryComp<WGWatcherComponent>(man, out var watcher))
                continue;

            foreach (var (visitor, value) in watcher.Known)
            {
                if (value >= WGSuspicion.Stranger && CompOrNull<WGCathedralVisitorComponent>(visitor)?.Spared == true && _procession.SparedBy(visitor) is { } hymn
                    && Transform(hymn).MapUid == ground.Owner && (At(hymn) - At(man)).Length() < LosesHymn)
                    return hymn;
            }
        }

        return null;
    }
}

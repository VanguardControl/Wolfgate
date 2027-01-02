using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.People;

/// <summary>The lines nobody walks and the spaces nobody closes: who they are kept for, what is done about whoever ought to be there, and who takes theirs up.</summary>
public sealed partial class WGTimetableSystem
{
    /// <summary>Tiles from where somebody ought to be on the road at which they are in their place.</summary>
    public const float OwnPlace = 1.8f;

    /// <summary>Two breaths of walking, in which it is looked for which line comes nearest to somebody, and the seconds between two looks.</summary>
    private const double ChosenAhead = WGCathedralBreath.Stroke * 2, ChosenEvery = 4;

    /// <summary>What it counts for, in square tiles, that a line is somebody else's. It is taken only if there is no other.</summary>
    private const float OtherPeoples = 1e6f;

    /// <summary>Tiles from a space in a file at which somebody fills it, and from anybody in the file at which a robe walks with them.</summary>
    private const float InGap = 1.3f, WithFile = 2.5f;

    /// <summary>With fewer left than this a file is only people on the same road.</summary>
    private const int LeastFile = 4;

    /// <summary>How long somebody has to have been in a file for it to be minded that they leave.</summary>
    private static readonly TimeSpan WasInFile = TimeSpan.FromSeconds(4);

    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;

    /// <summary>Where somebody ought to be now and isn't, from the middle of the church.</summary>
    private readonly List<Vector2> _empty = new();

    /// <summary>The space in a file that each visitor fills, and since when.</summary>
    private readonly Dictionary<EntityUid, (int Gap, TimeSpan Since)> _inGap = new();

    private void InitializeKept()
    {
        SubscribeLocalEvent<WGChoirJoinedEvent>((ref WGChoirJoinedEvent args) => Stay(args.Mob));
        SubscribeLocalEvent<MobStateChangedEvent>(args =>
        {
            if (args.NewMobState == MobState.Dead)
                Stay(args.Target);
        });
    }

    /// <summary>Whether a place, from the middle of the church, is within so many tiles of where somebody ought to be. It can be twice as many where they hurry.</summary>
    public static bool IsAt(WGTimetablePlace place, Vector2 at, float within) => (place.At - at).Length() < (place.Hurries ? within * 2f : within);

    /// <summary>Where a visitor ought to be on the road now. Null for one with no line of their own, and for one who isn't on the ground.</summary>
    public WGTimetablePlace? PlaceOf(EntityUid visitor, TimeSpan now)
    {
        if (!TryGetTable(out var ground) || Transform(visitor).MapUid != ground.Value.Owner || KeptLine(ground.Value, visitor, now) is not { } line)
            return null;

        return ground.Value.Comp.Table!.Kept[line].WhereWalked(Walked(ground.Value, now));
    }

    /// <summary>The line that is kept for a visitor. As they set foot on the ground they are given the free one that comes nearest to them soon.</summary>
    private int? KeptLine(Entity<WGTimetableComponent> ground, EntityUid visitor, TimeSpan now)
    {
        var (table, kept) = (ground.Comp.Table!, ground.Comp.KeptFor);
        if (kept.TryGetValue(visitor, out var has))
            return has;

        if (table.Kept.Length == 0 || Transform(visitor).MapUid != ground.Owner || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return null;

        var at = _transform.GetWorldPosition(visitor) - layer.Centre;
        var walked = Walked(ground, now);
        return kept[visitor] = Enumerable.Range(0, table.Kept.Length).MinBy(line => ComesTo(table.Kept[line], at, walked)
            + (ground.Comp.Stayed.ContainsKey(line) ? OtherPeoples * 2f : kept.ContainsValue(line) ? OtherPeoples : 0f));
    }

    /// <summary>How near to a place a line comes in the next two breaths, in square tiles. Indoors it comes to nobody.</summary>
    private static float ComesTo(WGTimetableLine line, Vector2 at, double walked)
    {
        var best = OtherPeoples / 2f;
        for (var ahead = 0.0; ahead <= ChosenAhead; ahead += ChosenEvery)
        {
            var place = line.WhereWalked((walked + ahead) % WGTimetableLine.Moving);
            if (place.Doing != WGDoing.Home)
                best = Math.Min(best, (place.At - at).LengthSquared());
        }

        return best;
    }

    /// <summary>Tells every visitor's own client which line is theirs, and what time it is for those who walk.</summary>
    private void HandOut(Entity<WGTimetableComponent> ground, TimeSpan now)
    {
        var clock = ClockOf(ground.Comp);
        foreach (var (_, mob) in _world.Visitors())
        {
            if (_world.Belongs(mob) || HasComp<GhostComponent>(mob) || _mobs.IsDead(mob) || KeptLine(ground, mob, now) is not { } line)
                continue;

            // It is told again when it goes round a ship.
            var kept = ground.Comp.Table!.Kept[line];
            if (!EnsureComp<WGOwnLineComponent>(mob, out var own) || own.Told != kept)
            {
                (own.Told, own.Line, own.Offset, own.Side, own.Clock, own.Look) = (kept, line, kept.Offset, kept.Side, clock, _faces.LookOf(mob));
                (own.Way, own.Along, own.Stops) = (kept.Way.ToArray(), kept.Distances.ToArray(), kept.Stops.ToArray());
                Dirty(mob, own);
            }
            else if (own.Clock != clock)
            {
                own.Clock = clock;
                Dirty(mob, own);
            }
        }

        var others = EntityQueryEnumerator<WGOwnLineComponent, TransformComponent>();
        while (others.MoveNext(out var uid, out _, out var xform))
        {
            if (!_world.OnWorld(xform.MapUid) || _world.Belongs(uid))
                RemCompDeferred<WGOwnLineComponent>(uid);
        }
    }

    /// <summary>There are no lines any more.</summary>
    private void TakeBack()
    {
        var all = EntityQueryEnumerator<WGOwnLineComponent>();
        while (all.MoveNext(out var uid, out _))
        {
            RemCompDeferred<WGOwnLineComponent>(uid);
        }
    }

    /// <summary>Finds out where near anybody somebody ought to be and isn't. Whoever comes that way walks round them.</summary>
    private void Miss(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, TimeSpan now)
    {
        if (_near.Count == 0)
            return;

        var walked = Walked(ground, now);
        foreach (var (visitor, line) in ground.Comp.KeptFor)
        {
            var place = ground.Comp.Table!.Kept[line].WhereWalked(walked);
            if (place.Doing != WGDoing.Home && Nearest(place.At) <= Near && !IsIn(ground, layer, visitor, place))
                _empty.Add(place.At);
        }
    }

    /// <summary>Whether a visitor is in their place.</summary>
    private bool IsIn(EntityUid ground, WGCathedralLayerComponent layer, EntityUid visitor, WGTimetablePlace place)
    {
        return !TerminatingOrDeleted(visitor) && Transform(visitor).MapUid == ground && IsAt(place, _transform.GetWorldPosition(visitor) - layer.Centre, OwnPlace);
    }

    /// <summary>Has somebody who passes a place that is kept say good evening to whoever it is kept for, there or not, and wait for an answer.</summary>
    private void Greet(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGTimetableMeet greet, bool mute, TimeSpan now)
    {
        if (InPlace(ground, layer, greet.Caller) is not { } caller || Expected(ground, greet.Answerer) is not { } who)
            return;

        Stand(caller, now);
        // Nobody knows whose place is whose once there is nobody to say the names, or behind a mask.
        if (mute || _feasts.On?.Challenge == WGFeastChallenge.None || !_chapels.Kept(WGCathedralChapelKind.Kennel))
            return;

        var call = Call(greet) + 1;
        Say(caller, Loc.GetString("wg-cathedral-kept-greets", ("name", who.Name), ("call", Loc.GetString($"wg-cathedral-call-{call}"))));
        if (IsIn(ground, layer, who.Visitor, ground.Comp.Table!.Kept[greet.Answerer].WhereWalked(Walked(ground, now))))
            _news.Put(who.Visitor, call, caller);
    }

    /// <summary>Whom a line is kept for, and the name they are expected by. Null if it is nobody's, or nobody has a name for them.</summary>
    private (EntityUid Visitor, string Name)? Expected(WGTimetableComponent table, int line)
    {
        foreach (var (visitor, kept) in table.KeptFor)
        {
            if (kept == line && !TerminatingOrDeleted(visitor) && !HasComp<WGNamelessComponent>(visitor) && CompOrNull<WGPlaceKeptComponent>(visitor)?.Name is { Length: > 0 } name)
                return (visitor, name);
        }

        return null;
    }

    /// <summary>
    /// Whether whoever walks with a file has to hurry just there: in the space where another pair would be, or in a robe and
    /// near any of them. Null if they don't walk with one. The place is from the middle of the church.
    /// </summary>
    public bool? InFile(EntityUid mob, Vector2 at, bool robed, TimeSpan now)
    {
        if (!TryGetTable(out var ground) || Transform(mob).MapUid != ground.Value.Owner || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return null;

        var table = ground.Value.Comp.Table!;
        if (GapAt(ground.Value, at, now) is >= 0 and var gap)
            return table.Gaps[gap].WhereWalked(Walked(ground.Value, now)).Hurries;

        if (!robed)
            return null;

        for (var line = table.Files; line < table.Beadles; line++)
        {
            if (Walks(ground.Value, line) is { } body && (_transform.GetWorldPosition(body) - layer.Centre - at).Length() < WithFile
                && Left(ground.Value, FileOf(table, line)) >= LeastFile)
                return Where(ground.Value, line, now).Hurries;
        }

        return null;
    }

    /// <summary>The space in a file that a place is in, or -1.</summary>
    private int GapAt(Entity<WGTimetableComponent> ground, Vector2 at, TimeSpan now)
    {
        var walked = Walked(ground, now);
        var gaps = ground.Comp.Table!.Gaps;
        for (var gap = 0; gap < gaps.Length; gap++)
        {
            if (IsAt(gaps[gap].WhereWalked(walked), at, InGap) && Left(ground, gap / GapsInFile) >= LeastFile)
                return gap;
        }

        return -1;
    }

    private const int InFileAll = WGTimetableBuilder.FilePairs * 2, GapsInFile = WGTimetableBuilder.FilePairs / WGTimetableBuilder.FileGap;

    private static int FileOf(WGCathedralTimetable table, int line) => (line - table.Files) / InFileAll;

    /// <summary>How many of a file are on the ground and in their place.</summary>
    private int Left(Entity<WGTimetableComponent> ground, int file)
    {
        var first = ground.Comp.Table!.Files + file * InFileAll;
        return Enumerable.Range(first, InFileAll).Count(line => Walks(ground, line) != null);
    }

    /// <summary>The body of a line, if it is on the ground and in its place.</summary>
    private EntityUid? Walks(Entity<WGTimetableComponent> ground, int line)
    {
        return ground.Comp.Bodies[line] is { } body && !TerminatingOrDeleted(body) && Transform(body).MapUid == ground.Owner
               && TryComp<WGTimetableWalkerComponent>(body, out var walker) && !walker.Lost ? body : null;
    }

    /// <summary>Has whoever comes behind the space in a file say something when a visitor steps out of it.</summary>
    private void MindGaps(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, TimeSpan now)
    {
        foreach (var gone in _inGap.Keys.Where(uid => _near.All(one => one.Uid != uid)).ToArray())
        {
            _inGap.Remove(gone);
        }

        foreach (var (mob, at, ghost) in _near)
        {
            if (ghost)
                continue;

            var gap = GapAt(ground, at, now);
            if (_inGap.TryGetValue(mob, out var was) && was.Gap == gap)
                continue;

            if (gap >= 0)
                _inGap[mob] = (gap, now);
            else if (_inGap.Remove(mob) && now - was.Since >= WasInFile && was.Gap % GapsInFile == 0 && !_stroke.Held && _feasts.On?.Mute != true
                     && Walks(ground, ground.Comp.Table!.Files + was.Gap / GapsInFile * InFileAll + WGTimetableBuilder.FileGap * 2) is { } behind)
                Say(behind, Loc.GetString("wg-cathedral-file-step"));
        }
    }

    /// <summary>A visitor has stayed. From the next bell on somebody walks the line that was kept for them, and looks like all the others.</summary>
    public void Stay(EntityUid mob)
    {
        if (TerminatingOrDeleted(mob) || !_world.OnWorld(Transform(mob).MapUid) || !TryGetTable(out var ground) || !ground.Value.Comp.KeptFor.Remove(mob, out var line))
            return;

        var now = _timing.CurTime;
        var look = CompOrNull<WGOwnLineComponent>(mob)?.Look ?? _faces.LookOf(mob);
        RemComp<WGOwnLineComponent>(mob);
        // Somebody walks it already, with more of them ashore than there are lines.
        if (ground.Value.Comp.Stayed.ContainsKey(line))
            return;

        var t = WGCathedralBreath.At(now);
        ground.Value.Comp.Stayed[line] = new WGStayer
        {
            Name = Name(mob),
            Sex = CompOrNull<HumanoidAppearanceComponent>(mob)?.Sex ?? Sex.Unsexed,
            From = now + TimeSpan.FromSeconds((t < WGCathedralBreath.Stroke ? 0 : WGCathedralBreath.Length) + WGCathedralBreath.Stroke - t),
            Look = look,
        };
        // Whoever had the same line gets another.
        foreach (var other in ground.Value.Comp.KeptFor.Where(pair => pair.Value == line).Select(pair => pair.Key).ToArray())
        {
            ground.Value.Comp.KeptFor.Remove(other);
        }

        Log.Info($"{ToPrettyString(mob)} has stayed. Line {line} is walked from the next bell.");
    }

    /// <summary>Those who have stayed set out with the bell.</summary>
    private static void SetOut(WGTimetableComponent table, TimeSpan now)
    {
        foreach (var (line, who) in table.Stayed)
        {
            if (who.Walks || now < who.From)
                continue;

            who.Walks = true;
            table.Gone[table.Table!.Stays + line] = false;
        }
    }

    /// <summary>Somebody who has stayed. It is a robe like any other, and only as it is sung can it be seen who is in it.</summary>
    private EntityUid MakeStayed(Entity<WGTimetableComponent> ground, int line, EntityCoordinates at)
    {
        var who = ground.Comp.Stayed.GetValueOrDefault(line - ground.Comp.Table!.Stays);
        var seed = line;
        while (who is { Sex: Sex.Male or Sex.Female } && SexOf(seed) != who.Sex)
        {
            seed += ground.Comp.Table.Lines.Length;
        }

        var body = MakePilgrim(ground, seed, at, walks: true);
        if (who == null)
            return body;

        var stayed = EnsureComp<WGStayedComponent>(body);
        (stayed.Name, stayed.Look) = (who.Name, who.Look);
        Dirty(body, stayed);
        return body;
    }
}

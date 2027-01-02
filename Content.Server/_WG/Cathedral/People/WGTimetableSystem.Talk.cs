using System.Linq;
using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Relics;
using Content.Shared.Chat;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.People;

/// <summary>What is said on the road: half of a call to whoever comes the other way, and the same words all over the world at once.</summary>
public sealed partial class WGTimetableSystem
{
    /// <summary>Calls that have an answer, and lines for the road, as they are numbered in <c>voices.ftl</c>.</summary>
    public const int Calls = 12, Lines = 30;

    /// <summary>The line that says where the hand is, and those that are said in one place instead of the world's line.</summary>
    private const int AtTheCells = 27;
    private const string Coming = "coming", Waiting = "waiting";

    /// <summary>Seconds before the hand is over somebody at which they may be told that it is coming.</summary>
    private static readonly double[] Before = { 4, 8 };

    /// <summary>The call that nobody answers, one pair in how many has it, and how long after it an answer would still be one.</summary>
    public const int Missing = 13;
    private const int MissingTo = 14;
    private static readonly TimeSpan MissingFor = TimeSpan.FromSeconds(9);

    /// <summary>Tiles within which somebody has to be for a word to be worth saying.</summary>
    private const float Earshot = 11f;

    /// <summary>Seconds from a call to its answer.</summary>
    private static readonly TimeSpan AnswerAfter = TimeSpan.FromSeconds(1.8);

    /// <summary>How long two of them stand when nothing is answered: as long as an answer would take.</summary>
    private static readonly TimeSpan StandFor = TimeSpan.FromSeconds(3);

    /// <summary>The least and most seconds between two lines, and how long before one is said again.</summary>
    private const float LineSoonest = 20f, LineLatest = 60f;
    private static readonly TimeSpan LineAgain = TimeSpan.FromMinutes(10);

    /// <summary>How often a line is one that somebody who has died this round once said.</summary>
    private const float OfTheDead = 0.4f;

    /// <summary>How often it is said in a voice that the Reed of the Throat has kept.</summary>
    private const float InKeptVoice = 0.25f;

    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralSystem _rites = default!;
    [Dependency] private WGRelicSystem _relics = default!;

    private readonly List<(TimeSpan At, EntityUid Who, string Text)> _answers = new();
    private readonly List<(TimeSpan Until, EntityUid Who)> _missing = new();
    private readonly Dictionary<string, TimeSpan> _said = new();
    private TimeSpan _nextLine;

    /// <summary>Has everyone whose time it is to pass somebody say their half, whether or not the other is there.</summary>
    private void Meet(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, TimeSpan now)
    {
        var walked = Walked(ground, now);
        var from = ground.Comp.Met;
        if (walked == from)
            return;

        ground.Comp.Met = walked;
        if (_near.Count == 0)
            return;

        // On one evening they stop, and wait the length of a call and of an answer, and nobody says either.
        var mute = _feasts.On?.Mute == true;
        foreach (var greet in ground.Comp.Table!.Greets)
        {
            if (IsPast(greet, from, walked))
                Greet(ground, layer, greet, mute, now);
        }

        foreach (var meet in ground.Comp.Table.Meets)
        {
            if (!IsPast(meet, from, walked))
                continue;

            // One pair has the question that has no answer. They wait as long as one would take, and go on.
            if (mute || IsMissing(meet))
            {
                var asks = InPlace(ground, layer, meet.Caller);
                Stand(asks, now);
                Stand(InPlace(ground, layer, meet.Answerer), now);
                if (!mute && asks is { } one)
                {
                    Say(one, Loc.GetString($"wg-cathedral-call-{Missing}"));
                    WaitFor(one, now);
                }

                continue;
            }

            var call = Call(meet) + 1;
            if (InPlace(ground, layer, meet.Caller) is { } caller)
                Say(caller, Loc.GetString($"wg-cathedral-call-{call}"));
            if (InPlace(ground, layer, meet.Answerer) is { } answerer)
                _answers.Add((now + AnswerAfter, answerer, Loc.GetString($"wg-cathedral-answer-{call}")));
        }
    }

    /// <summary>Whether it was time for a meeting since it was last asked. Over the end of the turn that is what was left of it and what has begun.</summary>
    private static bool IsPast(WGTimetableMeet meet, double from, double walked)
    {
        return walked > from ? meet.At > from && meet.At <= walked : meet.At > from || meet.At <= walked;
    }

    /// <summary>Which call two people have between them: always the same.</summary>
    private static int Call(WGTimetableMeet meet)
    {
        return (int) (((uint) meet.Caller * 2654435761u ^ (uint) meet.Answerer * 40503u) >> 7) % Calls;
    }

    private static bool IsMissing(WGTimetableMeet meet) => ((uint) meet.Caller * 73856093u ^ (uint) meet.Answerer * 19349663u) % MissingTo == 0;

    /// <summary>Has one of them stand where they are for as long as an answer would take, or so many times as long. They catch up afterwards.</summary>
    public void Stand(EntityUid? who, TimeSpan now, double times = 1)
    {
        if (TryComp<WGTimetableWalkerComponent>(who, out var walker))
            walker.StandsUntil = now + StandFor * times;
    }

    /// <summary>Has one of them stop for somebody, with their face turned to them. Whoever is out of their place has other things to do.</summary>
    public void StopFor(EntityUid who, EntityUid to, TimeSpan now, double times = 1)
    {
        if (!TryComp<WGTimetableWalkerComponent>(who, out var walker) || walker.Lost)
            return;

        Stand(who, now, times);
        _face.TryFaceCoordinates(who, _transform.GetWorldPosition(to));
    }

    /// <summary>Has one of the Shard's own say something as soon as an answer would come, or sooner.</summary>
    public void SaySoon(EntityUid who, string text, TimeSpan now, double share = 1)
    {
        _answers.Add((now + AnswerAfter * share, who, text));
    }

    /// <summary>Somebody has asked who is missing.</summary>
    public void WaitFor(EntityUid who, TimeSpan now)
    {
        _missing.RemoveAll(one => now >= one.Until);
        _missing.Add((now + MissingFor, who));
    }

    /// <summary>Whether somebody near has just been asked who is missing, or anybody beside them.</summary>
    public bool AsksWhoIsMissing(EntityUid mob, float range)
    {
        var now = _timing.CurTime;
        return _missing.Any(one => now < one.Until && !TerminatingOrDeleted(one.Who) && _transform.InRange(Transform(mob).Coordinates, Transform(one.Who).Coordinates, range));
    }

    /// <summary>The body of a line that is in its place, awake to nobody, with a player in earshot.</summary>
    private EntityUid? InPlace(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, int line)
    {
        if (ground.Comp.Bodies[line] is not { } body || TerminatingOrDeleted(body) || Transform(body).MapUid != ground.Owner
            || !TryComp<WGTimetableWalkerComponent>(body, out var walker) || walker.Lost
            || Nearest(_transform.GetWorldPosition(body) - layer.Centre) > Earshot || _quiet.IsQuiet(body))
            return null;

        return body;
    }

    private void Answer(TimeSpan now)
    {
        // What the bell cuts off is said after it.
        if (_answers.Count == 0 || _stroke.Held)
            return;

        for (var i = _answers.Count - 1; i >= 0; i--)
        {
            var (at, who, text) = _answers[i];
            if (now < at)
                continue;

            _answers.RemoveAt(i);
            if (!TerminatingOrDeleted(who))
                Say(who, text);
        }
    }

    /// <summary>Now and then one line for the whole world, said near each player by whoever is nearest to them, in the same second.</summary>
    private void Murmur(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, TimeSpan now)
    {
        if (now < _nextLine)
            return;

        _nextLine = now + TimeSpan.FromSeconds(_random.NextFloat(LineSoonest, LineLatest));
        if (_near.Count == 0 || _feasts.On?.Mute == true)
            return;

        // What somebody who has died this round really said, or, on one evening, only who they were.
        var words = _feasts.On?.NamesLit == true && _rites.DeadThisRound() is { Count: > 0 } names ? _random.Pick(names.ToList())
            : _random.Prob(OfTheDead) ? _rites.SaidByTheDead() : null;
        var number = _random.Next(Lines) + 1;
        var plan = CompOrNull<WGCathedralLandComponent>(ground)?.Plan;
        // They say where the hand is only while it is there.
        if (number == AtTheCells && !(layer.Bearings.Count > 0 && plan?.Chapels.Any(one => one.Kind == WGCathedralChapelKind.Cells
                && one.Road == WGCathedralBreath.Over(now, layer.Bearings.Count)) == true))
            number++;
        var line = words == null && MaySay($"{number}", now) ? $"{number}" : null;

        var spoke = new HashSet<EntityUid>();
        foreach (var (_, spot, ghost) in _near)
        {
            if (ghost)
                continue;

            EntityUid? nearest = null;
            var best = Earshot * Earshot;
            var count = 1;
            foreach (var body in ground.Comp.Bodies)
            {
                if (body is not { } one || TerminatingOrDeleted(one) || Transform(one).MapUid != ground.Owner
                    || !TryComp<WGTimetableWalkerComponent>(one, out var walker) || walker.Lost || walker.Squad >= 0)
                    continue;

                var off = (_transform.GetWorldPosition(one) - layer.Centre - spot).LengthSquared();
                if (off < 225f)
                    count++;
                if (off >= best)
                    continue;

                best = off;
                nearest = one;
            }

            if (nearest is not { } speaker || _quiet.IsQuiet(speaker) || spoke.Contains(speaker))
                continue;

            var says = words == null ? Fits(layer, plan, spot, now) ?? line : null;
            if (words == null && says == null)
                continue;

            spoke.Add(speaker);
            // Everyone within sight, the one who listens as well, and one more.
            Say(speaker, words ?? Loc.GetString($"wg-cathedral-road-{says}", ("count", count + 1)), _random.Prob(InKeptVoice) ? _relics.KeptVoice() : null);
        }
    }

    /// <summary>What is said in one place instead of the world's line: that the hand is coming over, or who it is that stands about the close.</summary>
    private string? Fits(WGCathedralLayerComponent layer, WGCathedralPlan? plan, Vector2 spot, TimeSpan now)
    {
        var rests = layer.Keeps(WGCathedralChapelKind.Belfry);
        if (!WGCathedralBreath.InHand(spot, now, layer.Bearings, layer.Radius, rests)
            && Before.Any(wait => WGCathedralBreath.InHand(spot, now + TimeSpan.FromSeconds(wait), layer.Bearings, layer.Radius, rests)) && MaySay(Coming, now))
            return Coming;

        var tile = new Vector2i((int) MathF.Round(spot.X), (int) MathF.Round(spot.Y));
        return plan?.Cells.GetValueOrDefault(tile) == WGCathedralCell.Close && MaySay(Waiting, now) ? Waiting : null;
    }

    /// <summary>Whether a line hasn't been said for a while. If it hasn't, it is now.</summary>
    private bool MaySay(string line, TimeSpan now)
    {
        if (_said.TryGetValue(line, out var last) && now - last < LineAgain)
            return false;

        _said[line] = now;
        return true;
    }

    /// <summary>Whoever goes by a visitor now, near enough to speak to them and in their place.</summary>
    public EntityUid? WhoPasses(EntityUid visitor, float range)
    {
        if (!TryGetTable(out var ground) || Transform(visitor).MapUid != ground.Value.Owner)
            return null;

        var at = _transform.GetWorldPosition(visitor);
        EntityUid? nearest = null;
        foreach (var body in ground.Value.Comp.Bodies)
        {
            if (body is not { } one || !TryComp<WGTimetableWalkerComponent>(one, out var walker) || walker.Lost || !walker.Moving || walker.Squad >= 0
                || Transform(one).MapUid != ground.Value.Owner)
                continue;

            var distance = (_transform.GetWorldPosition(one) - at).Length();
            if (distance > range || !_news.Sees(one, visitor, range))
                continue;

            range = distance;
            nearest = one;
        }

        return nearest;
    }

    /// <summary>Has one of the Shard's own say something aloud, in a voice that isn't theirs if one is given.</summary>
    public void Say(EntityUid who, string text, string? voice = null)
    {
        // On the evening when nobody speaks they don't either, whatever for. Those who have left them do, and those the song doesn't reach.
        if (_feasts.On?.Mute == true && !HasComp<WGDissenterComponent>(who) && _world.OnWorld(Transform(who).MapUid) && !_quiet.IsQuiet(who))
            return;

        _chat.TrySendInGameICMessage(who, text, InGameICChatType.Speak, ChatTransmitRange.GhostRangeLimit, hideLog: true, nameOverride: voice, checkRadioPrefix: false, ignoreActionBlocker: true);
    }

    /// <summary>Has one of the Shard's own do something that is only told of them.</summary>
    public void Do(EntityUid who, string text)
    {
        _chat.TrySendInGameICMessage(who, text, InGameICChatType.Emote, ChatTransmitRange.GhostRangeLimit, hideLog: true, ignoreActionBlocker: true);
    }
}

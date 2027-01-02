using System.Linq;
using System.Text;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Lattice;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Lattice;
using Content.Shared.Paper;
using Content.Shared.Speech.Muting;
using Content.Shared.Standing;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What is said to visitors, and what they say back: the name kept for them, the call that has an answer, and the challenge.</summary>
public sealed partial class WGCathedralNewsSystem
{
    /// <summary>How each thing that is said to a visitor is numbered in <c>news.ftl</c>.</summary>
    public const int Greetings = 7, OwnGreetings = 5;

    /// <summary>Tiles from which a pilgrim speaks to somebody, and a beadle.</summary>
    private const float SpeaksFrom = 4.5f, AsksFrom = 8f;

    /// <summary>Seconds between two things said to one visitor on the road, and that a call waits for its other half.</summary>
    private static readonly TimeSpan GreetEvery = TimeSpan.FromSeconds(45), CallWaits = TimeSpan.FromSeconds(9);

    /// <summary>How much longer than for each other they stand for a visitor who has yet to answer.</summary>
    private const double StandsLonger = 2;

    /// <summary>One line in this long counts.</summary>
    private static readonly TimeSpan WordEvery = TimeSpan.FromSeconds(3);

    /// <summary>Drift that comes with a right answer.</summary>
    private const float AnswerDrift = 4f;

    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCathedralUncannySystem _uncanny = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGExchangeSystem _exchange = default!;

    /// <summary>Now and then a pilgrim who goes by speaks to a visitor: by the name kept for them, or with half of a call.</summary>
    private void Greet(TimeSpan now)
    {
        if (_stroke.Held || _feasts.On?.Mute == true)
            return;

        foreach (var (mob, visitor, at) in _visitors)
        {
            if (visitor.Unasked)
                continue;

            // To go down on the road is half an answer, and a whole one from somebody who has no voice.
            if (visitor.Asked is not (null or WGTimetableSystem.Missing) && now < visitor.AskedUntil && _standing.IsDown(mob))
                Answered((mob, visitor), HasComp<MutedComponent>(mob) ? 1f : 0.5f);

            if (visitor.Asked != null && now >= visitor.AskedUntil)
            {
                // To one of them there isn't one, and from whoever is in their place nobody waits for it.
                if (visitor.Asked != WGTimetableSystem.Missing && (visitor.Conduct & WGConduct.InLine) == 0)
                    Heard(mob, WGSuspicion.NoAnswer, SpeaksFrom);
                visitor.Asked = null;
            }

            if (visitor.Quiet || visitor.Nameless || visitor.Hides != null || now < visitor.Called + GreetEvery || visitor.Worst >= WGSuspicion.Stranger || visitor.Asked != null
                || !_uncanny.CanSpend(mob) || _table.WhoPasses(mob, SpeaksFrom) is not { } pilgrim)
                continue;

            _uncanny.Spend(mob);
            visitor.Called = now;
            if (_caller.Thanks(mob))
            {
                _table.StopFor(pilgrim, mob, now);
                _table.Say(pilgrim, Loc.GetString("wg-cathedral-caller-thanks"));
                continue;
            }

            // Nobody knows whose place is whose once there is nobody to say the names, or behind a mask.
            if (_random.Prob(0.35f) || !_chapels.Kept(WGCathedralChapelKind.Kennel) || _feasts.On?.Challenge == WGFeastChallenge.None)
            {
                var call = _random.Next(WGTimetableSystem.Missing) + 1;
                (visitor.Asked, visitor.AskedUntil, visitor.AskedBy) = (call, now + CallWaits, pilgrim);
                _table.StopFor(pilgrim, mob, now, StandsLonger);
                if (call == WGTimetableSystem.Missing)
                    _table.WaitFor(pilgrim, now);
                _table.Say(pilgrim, Loc.GetString($"wg-cathedral-call-{call}"));
                continue;
            }

            var line = visitor.Own ? $"wg-cathedral-greet-own-{_random.Next(OwnGreetings) + 1}" : $"wg-cathedral-greet-{_random.Next(Greetings) + 1}";
            _table.Say(pilgrim, Loc.GetString(line, ("name", visitor.Kept)));
        }
    }

    /// <summary>Somebody has put a call to a visitor, who has a while to give the other half of it. From a player it counts no more often than from the pilgrims.</summary>
    public void Put(EntityUid mob, int call, EntityUid by)
    {
        var now = _timing.CurTime;
        if (!TryComp<WGCathedralVisitorComponent>(mob, out var visitor) || visitor.Asked != null || HasComp<ActorComponent>(by) && now < visitor.Called + GreetEvery)
            return;

        visitor.Called = now;
        (visitor.Asked, visitor.AskedUntil, visitor.AskedBy) = (call, now + CallWaits, by);
    }

    /// <summary>A visitor has given the other half of a call, or as much of it as they could. Whoever asked lets them know that it will do.</summary>
    private void Answered(Entity<WGCathedralVisitorComponent> visitor, float share)
    {
        visitor.Comp.Asked = null;
        var (by, now) = (visitor.Comp.AskedBy, _timing.CurTime);
        if (!TerminatingOrDeleted(by) && !HasComp<ActorComponent>(by) && _mobs.IsAlive(by) && _senses.CanSeeEntity(by, visitor, AsksFrom))
        {
            _table.StopFor(by, visitor, now, 0.3);
            if (share < 1f)
                _table.Do(by, Loc.GetString("wg-cathedral-manners-2"));
            else
                _table.SaySoon(by, Loc.GetString("wg-cathedral-call-right"), now, 0.4);
        }

        Heard(visitor, RightAnswer * share, WGSuspicion.WordReach);
        _drift.Add(visitor, AnswerDrift * share, WGDriftFlavour.Unmooring);
    }

    /// <summary>What a right answer takes off now.</summary>
    private float RightAnswer => WGSuspicion.RightAnswer * (_feasts.On?.Answers ?? 1f);

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (!TryComp<WGCathedralVisitorComponent>(args.Source, out var visitor))
            return;

        var now = _timing.CurTime;
        var words = _words.Meant(args);
        // Whoever says the name of the place kept for them, when it is asked who is missing, has taken it.
        if (!visitor.Nameless && !args.IsWhisper && args.Channel == null && Says(words, visitor.Kept) && _table.AsksWhoIsMissing(args.Source, AsksFrom))
        {
            visitor.Asked = null;
            _exchange.Take(args.Source, "wg-cathedral-kept-said");
            return;
        }

        if (visitor.Asked is { } call and not WGTimetableSystem.Missing && now < visitor.AskedUntil && Says(words, Loc.GetString($"wg-cathedral-answer-{call}")))
        {
            Answered((args.Source, visitor), 1f);
            return;
        }

        // A sign can be an answer like any other, and makes no sound.
        if (_garrison.Answers(args.Source, words, now) || !args.IsVoiced())
            return;

        var quiet = args.IsWhisper || args.Channel != null;
        var breath = WGCathedralBreath.Count(now);
        if (!quiet && !visitor.Quiet && _stroke.Into >= WGCathedralBreath.Free)
        {
            // While everybody stands still a word is as good as a step, or worse on the evening when nobody says anything.
            if (visitor.Stroke == breath)
                return;

            (visitor.Stroke, visitor.Spoke) = (breath, now);
            var (word, reach) = (Math.Max(WGSuspicion.OnTheStroke, _feasts.On?.Word ?? 0f), Math.Max(WGSuspicion.StrokeReach, WordCarries(args.Source)));
            if (Heard(args.Source, word, reach, walls: false) && _hints.Tell(args.Source, WGCathedralHint.Spoke))
                _hints.Learn(args.Source, WGCathedralHint.Stroke);
            return;
        }

        // A call is what anybody on the road would say. Whether it gets an answer is another matter (WGCallSystem).
        if (now < visitor.Spoke + WordEvery || args.Channel == null && _calls.Number(words) != null)
            return;

        visitor.Spoke = now;
        if (quiet)
            Heard(args.Source, WGSuspicion.Whisper, WGSuspicion.WhisperReach);
        else
            Heard(args.Source, _feasts.On?.Word ?? WGSuspicion.Word, WordCarries(args.Source));
    }

    /// <summary>Whether somebody said these words, give or take what is between them and how they are spelt out.</summary>
    public static bool Says(string message, string words)
    {
        var said = Plain(message);
        var want = Plain(words);
        return want.Length > 0 && said.Contains(want, StringComparison.Ordinal);
    }

    /// <summary>Whether any part of somebody's name, of three letters or more, is a word of what was said.</summary>
    public static bool Names(string message, string name)
    {
        var said = Said(message);
        return Plain(name).Split(' ').Any(part => part.Length >= 3 && said.Contains($" {part} ", StringComparison.Ordinal));
    }

    /// <summary>What was said, or a name, so that one can be looked for in the other: its words in small letters, a space round each.</summary>
    public static string Said(string text) => $" {Plain(text)} ";

    /// <summary>The letters and digits of a line, in small letters, one space between words.</summary>
    private static string Plain(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var letter in text)
        {
            // An apostrophe is no gap: "it's" and "its" are one word.
            if (letter is '\'' or '’')
                continue;

            if (char.IsLetterOrDigit(letter))
                plain.Append(char.ToLowerInvariant(letter));
            else if (plain.Length > 0 && plain[^1] != ' ')
                plain.Append(' ');
        }

        return plain.ToString().Trim();
    }

    /// <summary>The beadles' question, for each squad that has one to put.</summary>
    private void Challenge(TimeSpan now)
    {
        foreach (var (mob, visitor, _) in _visitors)
        {
            // Nobody is called there by a name that isn't theirs, or by none.
            if (visitor.Quiet || visitor.Nameless || visitor.Unasked)
                continue;

            // Of somebody in a grave they ask it only if they can see them there.
            _garrison.Ask((mob, visitor), visitor is { Hides: { } hides, Found: false } ? Math.Min(AsksFrom, hides) : AsksFrom, now);
            // The name on a piece of paper that is held up is the name said.
            if (_hands.TryGetActiveItem(mob, out var held) && TryComp<PaperComponent>(held, out var paper) && Says(paper.Content, visitor.Kept))
                _garrison.Answers(mob, visitor.Kept, now);
        }
    }
}

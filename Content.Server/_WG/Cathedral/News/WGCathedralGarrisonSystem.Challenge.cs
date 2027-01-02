using System.Linq;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Music;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What a squad does about a visitor it has noticed: it asks who walks, and only then strikes.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    /// <summary>What walking off without a word adds, a wrong name, and no answer.</summary>
    private const float WalkedOff = 30f, WrongName = 30f, NoName = 20f;

    /// <summary>Tiles a visitor may shift about while they are being asked, and from which an answer is heard.</summary>
    private const float MayShift = 3.5f, HearsAnswer = 10f;

    /// <summary>What a squad won't rise above over somebody who has answered.</summary>
    private const float LetBy = WGSuspicion.Stranger - 1f;

    private static readonly TimeSpan AnswerWithin = TimeSpan.FromSeconds(8), AskAgainAfter = TimeSpan.FromMinutes(5), Remembers = TimeSpan.FromSeconds(60);

    [Dependency] private WGCathedralFacesSystem _faces = default!;

    /// <summary>One of a squad makes this much of a visitor, and all of it knows. Where they are only if it has <paramref name="noticed"/> them now.</summary>
    public void Notices(EntityUid beadle, EntityUid visitor, float value, bool noticed = true)
    {
        if (value < WGSuspicion.Stranger || SquadOf(beadle) is not { } squad || !TryGet(out var ground, out _))
            return;

        var now = _timing.CurTime;
        if (value < WGSuspicion.Hunted && squad.Passed.TryGetValue(visitor, out var until) && now < until)
        {
            _news.Put(beadle, visitor, LetBy);
            return;
        }

        var men = Men(ground, squad);
        // One who has only just come walks the round still.
        if (squad.Order == null || men.Exists(KeepsUp))
            Rouse(ground, squad, men, now);

        squad.Troubled = now;
        if (value < WGSuspicion.Hunted)
            return;

        squad.Passed.Remove(visitor);
        if (squad.Question?.Visitor == visitor)
            squad.Question = null;

        foreach (var man in men)
        {
            _news.Put(man, visitor, Math.Max(value, _news.Suspicion(man, visitor)));
            // Out of sight, each of them has only where it was told of last.
            if (noticed)
                _senses.Report(man, visitor, Transform(visitor).Coordinates, now, now + Remembers, alert: true);
        }
    }

    /// <summary>Has whichever squad is near enough put its question to a visitor, or press the one it has put.</summary>
    public void Ask(Entity<WGCathedralVisitorComponent> visitor, float range, TimeSpan now)
    {
        // With nobody at the Kennel there are no names, and no right answer to ask for.
        if (_stroke.Held || !_chapels.Kept(WGCathedralChapelKind.Kennel) || _feasts.On?.Challenge == WGFeastChallenge.None || !TryGet(out var ground, out var garrison))
            return;

        foreach (var squad in garrison.Squads)
        {
            if (squad.Question is { } question)
            {
                if (question.Visitor == visitor.Owner)
                    Press(ground, squad, question, visitor, now);
                continue;
            }

            if (squad.Order == null || squad.Asked.TryGetValue(visitor, out var asked) && now < asked + AskAgainAfter)
                continue;

            // Those who have come to hear them play wait for the end.
            var men = Men(ground, squad);
            if (men.Exists(man => CompOrNull<WGListeningComponent>(man)?.To == visitor.Owner))
                continue;

            var asker = men
                .Where(man => _news.Suspicion(man, visitor) is >= WGSuspicion.Stranger and < WGSuspicion.Hunted && _news.Sees(man, visitor, range))
                .OrderBy(man => (At(man) - At(visitor)).LengthSquared())
                .Select(man => (EntityUid?) man)
                .FirstOrDefault();
            if (asker is not { } who)
                continue;

            squad.Asked[visitor] = now;
            squad.Question = new WGChallenge { Visitor = visitor, Asker = who, At = At(visitor), Until = now + AnswerWithin };
            _face.TryFaceCoordinates(who, At(visitor));
            // Near a picture of somebody they know who it is, and ask all the same.
            if (visitor.Comp.Least > 0f && _faces.Called(visitor) is { } called)
                Say(who, "wg-cathedral-beadle-ask-known", ("name", called));
            else
                Say(who, "wg-cathedral-beadle-ask");
        }
    }

    private void Press(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, WGChallenge question, Entity<WGCathedralVisitorComponent> visitor, TimeSpan now)
    {
        if (!_mobs.IsAlive(question.Asker) || TerminatingOrDeleted(question.Asker))
        {
            squad.Question = null;
            return;
        }

        squad.Troubled = now;
        _face.TryFaceCoordinates(question.Asker, At(visitor));
        if (!question.Moved && (At(visitor) - question.At).Length() > MayShift)
        {
            question.Moved = true;
            Raise(ground, squad, visitor, WalkedOff);
        }

        if (now < question.Until || squad.Question != question)
            return;

        if (question.Again)
        {
            Refuse(ground, squad, question, visitor);
            return;
        }

        question.Again = true;
        question.Until = now + AnswerWithin;
        Say(question.Asker, "wg-cathedral-beadle-again");
        Doubt(ground, squad, visitor, NoName);
    }

    /// <summary>Hears what somebody said as an answer to a squad's question, for themselves or for one of theirs. Whether it was one.</summary>
    public bool Answers(EntityUid speaker, string message, TimeSpan now)
    {
        if (!TryGet(out var ground, out var garrison))
            return false;

        var answered = false;
        foreach (var squad in garrison.Squads)
        {
            if (squad.Question is not { } question || TerminatingOrDeleted(question.Asker) || (At(speaker) - At(question.Asker)).Length() > HearsAnswer
                || !TryComp<WGCathedralVisitorComponent>(question.Visitor, out var visitor))
                continue;

            // One who goes round the chapels needs no other name.
            var named = WGCathedralNewsSystem.Says(message, visitor.Kept);
            if (named || speaker == question.Visitor && _penitents.OnTheWay(speaker) && WGCathedralNewsSystem.Says(message, Loc.GetString("wg-cathedral-penitent-word")))
            {
                answered = true;
                squad.Question = null;
                squad.Passed[question.Visitor] = now + AskAgainAfter;
                foreach (var man in Men(ground, squad))
                {
                    _news.Put(man, question.Visitor, 0f);
                }

                Say(question.Asker, named ? "wg-cathedral-beadle-pass" : "wg-cathedral-beadle-pass-penitent", ("name", visitor.Kept));
                continue;
            }

            // Whatever a crewmate says that isn't the name is just talk.
            if (speaker != question.Visitor)
                continue;

            answered = true;
            if (question.Again)
            {
                Refuse(ground, squad, question, (question.Visitor, visitor));
                continue;
            }

            question.Again = true;
            question.Until = now + AnswerWithin;
            Say(question.Asker, "wg-cathedral-beadle-wrong");
            Doubt(ground, squad, (question.Visitor, visitor), WrongName);
        }

        return answered;
    }

    private void Refuse(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, WGChallenge question, Entity<WGCathedralVisitorComponent> visitor)
    {
        squad.Question = null;
        Raise(ground, squad, visitor, WGSuspicion.Most);
        // One who goes round the chapels is let by all the same, and they keep an eye on them.
        var penitent = _penitents.OnTheWay(visitor) && _news.Suspicion(question.Asker, visitor) < WGSuspicion.Hunted;
        Say(question.Asker, penitent ? "wg-cathedral-beadle-pass-penitent" : "wg-cathedral-beadle-refuse");
    }

    private void Raise(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, Entity<WGCathedralVisitorComponent> visitor, float amount)
    {
        foreach (var man in Men(ground, squad))
        {
            _news.Raise(man, visitor, amount);
        }
    }

    /// <summary>A visitor has done one of a squad a good turn, and all of it thinks the better of them.</summary>
    public void Soften(EntityUid beadle, Entity<WGCathedralVisitorComponent> visitor, float amount)
    {
        if (SquadOf(beadle) is { } squad && TryGet(out var ground, out _))
            Raise(ground, squad, visitor, amount);
        else
            _news.Raise(beadle, visitor, amount);
    }

    /// <summary>Raises what a squad makes of somebody it is about to ask again: never so far that it strikes first.</summary>
    private void Doubt(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, Entity<WGCathedralVisitorComponent> visitor, float amount)
    {
        foreach (var man in Men(ground, squad))
        {
            _news.Raise(man, visitor, Math.Clamp(WGSuspicion.Hunted - 1f - _news.Suspicion(man, visitor), 0f, amount));
        }
    }

    /// <summary>Whether a beadle's squad has put its question to somebody and waits for the answer.</summary>
    public bool Waits(EntityUid beadle, EntityUid visitor)
    {
        return SquadOf(beadle)?.Question?.Visitor == visitor;
    }

    private void Say(EntityUid who, string line, params (string, object)[] args)
    {
        _table.Say(who, Loc.GetString(line, args));
    }
}

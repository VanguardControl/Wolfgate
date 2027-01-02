using System.Linq;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>The three trials the console runs on its plates, and the report they go into.</summary>
public sealed partial class WGEsperLabControlSystem
{
    private const int BlindRounds = 5;
    private const int CastRounds = 3;

    /// <summary>Seconds on a plate that count as choosing it.</summary>
    private const float ChooseSeconds = 1.5f;

    /// <summary>How far someone can shift on a plate and still be standing still, in tiles.</summary>
    private const float StillSlack = 0.2f;

    private static readonly TimeSpan ResultTime = TimeSpan.FromSeconds(1.5);

    // By difficulty, 1 to 3.
    private static readonly float[] StillSeconds = { 20f, 40f, 60f };
    private static readonly float[] HintSeconds = { 2f, 4f, 7f };
    private static readonly float[] CastSeconds = { 40f, 25f, 15f };

    /// <summary>Whether someone is standing on a plate: over its tile, on the floor.</summary>
    private bool Standing(EntityUid uid, EntityUid plate)
    {
        var xform = Transform(uid);
        if (xform.ParentUid != Transform(plate).ParentUid)
            return false;

        var delta = xform.LocalPosition - Transform(plate).LocalPosition;
        return MathF.Abs(delta.X) <= 0.5f && MathF.Abs(delta.Y) <= 0.5f;
    }

    private void SetPlate(Entity<WGEsperTestPlateComponent> ent, WGEsperPlateState state, TimeSpan? until = null)
    {
        ent.Comp.State = state;
        ent.Comp.Until = until;
        _appearance.SetData(ent, WGEsperLabVisuals.Level, (int) state);
    }

    private void SetPlates(List<Entity<WGEsperTestPlateComponent>> plates, WGEsperPlateState state)
    {
        foreach (var plate in plates)
        {
            SetPlate(plate, state);
        }
    }

    /// <summary>Starts a trial on the chosen subject, or says why it can't.</summary>
    public bool StartTrial(Entity<WGEsperLabControlComponent> ent, WGEsperTrialKind kind, out string refusal, EntityUid? by = null)
    {
        refusal = string.Empty;
        if (ent.Comp.Subject is not { } subject || TerminatingOrDeleted(subject))
        {
            refusal = Loc.GetString("wg-esper-trial-no-subject");
            return false;
        }

        var plates = Find<WGEsperTestPlateComponent>(ent);
        var needed = kind == WGEsperTrialKind.BlindPlate ? 2 : 1;
        if (plates.Count < needed)
        {
            refusal = Loc.GetString("wg-esper-trial-no-plates", ("count", needed));
            return false;
        }

        if (ent.Comp.Before != null)
        {
            refusal = Loc.GetString("wg-esper-trial-contained");
            return false;
        }

        EndTrial(ent, null);
        var trial = new WGEsperTrial
        {
            Kind = kind,
            Subject = subject,
            Operator = by,
            Name = Identity.Name(subject, EntityManager),
            Difficulty = ent.Comp.Difficulty,
            Rounds = kind switch
            {
                WGEsperTrialKind.BlindPlate => BlindRounds,
                WGEsperTrialKind.ControlledCast => CastRounds,
                _ => 1,
            },
        };
        ent.Comp.Trial = trial;
        Note(ent, Loc.GetString("wg-esper-log-trial", ("trial", Loc.GetString(NameOf(kind))), ("name", trial.Name), ("level", trial.Difficulty)));
        _popup.PopupEntity(Loc.GetString($"{NameOf(kind)}-brief"), subject, subject, PopupType.Medium);
        BeginRound(trial, plates);
        return true;
    }

    private static string NameOf(WGEsperTrialKind kind)
    {
        return kind switch
        {
            WGEsperTrialKind.Stillness => "wg-esper-trial-stillness",
            WGEsperTrialKind.BlindPlate => "wg-esper-trial-blind",
            _ => "wg-esper-trial-cast",
        };
    }

    private void BeginRound(WGEsperTrial trial, List<Entity<WGEsperTestPlateComponent>> plates)
    {
        trial.On = null;
        trial.Held = 0f;
        trial.Resting = false;
        trial.Plate = null;
        SetPlates(plates, trial.Kind == WGEsperTrialKind.ControlledCast ? WGEsperPlateState.Idle : WGEsperPlateState.Armed);
        if (trial.Kind == WGEsperTrialKind.Stillness)
            return;

        var plate = _random.Pick(plates);
        trial.Plate = plate;
        trial.NextHint = _timing.CurTime + TimeSpan.FromSeconds(1);
        if (trial.Kind != WGEsperTrialKind.ControlledCast)
            return;

        SetPlate(plate, WGEsperPlateState.Armed);
        trial.Ends = _timing.CurTime + TimeSpan.FromSeconds(CastSeconds[trial.Difficulty - 1]);
    }

    /// <summary>Ends a trial without a score, saying why unless there is nothing to say.</summary>
    private void EndTrial(Entity<WGEsperLabControlComponent> ent, string? why)
    {
        if (ent.Comp.Trial == null)
            return;

        ent.Comp.Trial = null;
        SetPlates(Find<WGEsperTestPlateComponent>(ent), WGEsperPlateState.Idle);
        if (why != null)
            Note(ent, why);
    }

    /// <summary>Ends a trial with a result, which goes in the log, the report and to the subject.</summary>
    private void Finish(Entity<WGEsperLabControlComponent> ent, WGEsperTrial trial, string result)
    {
        ent.Comp.Trial = null;
        var until = _timing.CurTime + ResultTime;
        foreach (var plate in Find<WGEsperTestPlateComponent>(ent))
        {
            if (plate.Comp.State == WGEsperPlateState.Armed)
                SetPlate(plate, WGEsperPlateState.Idle);
            else if (plate.Comp.State != WGEsperPlateState.Idle)
                plate.Comp.Until = until;
        }

        var line = Loc.GetString("wg-esper-trial-result", ("trial", Loc.GetString(NameOf(trial.Kind))), ("level", trial.Difficulty), ("result", result));
        ent.Comp.Results.Add((trial.Subject, line));
        Note(ent, Loc.GetString("wg-esper-log-result", ("name", trial.Name), ("result", line)));
        if (!TerminatingOrDeleted(trial.Subject))
            _popup.PopupEntity(result, trial.Subject, trial.Subject, PopupType.Medium);
        if (trial.Operator is { } by && by != trial.Subject)
            _coherency.Care(by, trial.Subject);
        Prove(ent, trial);
    }

    private void RunTrial(Entity<WGEsperLabControlComponent> ent, float seconds, TimeSpan now)
    {
        var trial = ent.Comp.Trial!;
        var subject = trial.Subject;
        if (!_power.IsPowered(ent) || TerminatingOrDeleted(subject) || !_mobs.IsAlive(subject)
            || Transform(subject).GridUid != Transform(ent).GridUid || Offset(ent, subject).Length() > ent.Comp.Range)
        {
            EndTrial(ent, Loc.GetString("wg-esper-trial-lost"));
            return;
        }

        var plates = Find<WGEsperTestPlateComponent>(ent);
        if (plates.Count == 0 || trial.Plate is { } live && plates.All(p => p.Owner != live))
        {
            EndTrial(ent, Loc.GetString("wg-esper-trial-lost"));
            return;
        }

        var index = plates.FindIndex(p => Standing(subject, p));
        switch (trial.Kind)
        {
            case WGEsperTrialKind.Stillness:
                RunStillness(ent, trial, index < 0 ? null : plates[index], seconds, now);
                break;
            case WGEsperTrialKind.BlindPlate:
                RunBlind(ent, trial, plates, index < 0 ? null : plates[index], seconds, now);
                break;
            case WGEsperTrialKind.ControlledCast when trial.Resting:
                if (now >= trial.Ends)
                    BeginRound(trial, plates);
                break;
            case WGEsperTrialKind.ControlledCast when now >= trial.Ends:
                Score(ent, trial, plates, plates.First(p => p.Owner == trial.Plate), false, now);
                break;
        }
    }

    private void RunStillness(Entity<WGEsperLabControlComponent> ent, WGEsperTrial trial, Entity<WGEsperTestPlateComponent>? on, float seconds, TimeSpan now)
    {
        var at = Transform(trial.Subject).LocalPosition;
        if (trial.On == null)
        {
            if (on is not { } plate)
                return;

            trial.On = plate;
            trial.At = at;
            SetPlate(plate, WGEsperPlateState.Recording);
            return;
        }

        var goal = StillSeconds[trial.Difficulty - 1];
        if (on?.Owner != trial.On || (at - trial.At).Length() > StillSlack)
        {
            if (TryComp<WGEsperTestPlateComponent>(trial.On, out var left))
                SetPlate((trial.On.Value, left), WGEsperPlateState.Interrupted, now + ResultTime);
            Finish(ent, trial, Loc.GetString("wg-esper-trial-stillness-moved", ("seconds", (int) trial.Held), ("goal", (int) goal)));
            return;
        }

        trial.Held += seconds;
        if (trial.Held < goal)
            return;

        trial.Hits = 1;
        Finish(ent, trial, Loc.GetString("wg-esper-trial-stillness-held", ("goal", (int) goal)));
    }

    private void RunBlind(
        Entity<WGEsperLabControlComponent> ent,
        WGEsperTrial trial,
        List<Entity<WGEsperTestPlateComponent>> plates,
        Entity<WGEsperTestPlateComponent>? on,
        float seconds,
        TimeSpan now)
    {
        if (trial.Resting)
        {
            if (on == null && now >= trial.Ends)
                BeginRound(trial, plates);
            return;
        }

        Hint(trial, now);
        if (on is not { } plate)
        {
            trial.On = null;
            trial.Held = 0f;
            return;
        }

        if (trial.On != plate.Owner)
        {
            trial.On = plate;
            trial.Held = 0f;
            return;
        }

        trial.Held += seconds;
        if (trial.Held >= ChooseSeconds)
            Score(ent, trial, plates, plate, plate.Owner == trial.Plate, now);
    }

    /// <summary>
    /// What the live plate gives away: a shimmer only the subject is sent, and only if they are an Esper no interference
    /// has silenced. Past the first level they have to be Still to catch it.
    /// </summary>
    private void Hint(WGEsperTrial trial, TimeSpan now)
    {
        if (now < trial.NextHint || trial.Plate is not { } plate)
            return;

        trial.NextHint = now + TimeSpan.FromSeconds(HintSeconds[trial.Difficulty - 1]);
        if (!Feels(trial))
            return;

        if (TryComp<ActorComponent>(trial.Subject, out var actor))
        {
            var colour = Comp<WGPsionComponent>(trial.Subject).Colour;
            RaiseNetworkEvent(new WGPsionicShimmerEvent(GetNetCoordinates(Transform(plate).Coordinates), colour, 0.6f, 0.7f), actor.PlayerSession);
        }
    }

    /// <summary>Whether the subject could feel a live plate now.</summary>
    private bool Feels(WGEsperTrial trial)
    {
        return TryComp<WGPsionComponent>(trial.Subject, out var psion)
               && (trial.Difficulty <= 1 || psion.Still)
               && _interference.At(trial.Subject, out _) != WGEsperInterferenceLevel.Silence;
    }

    /// <summary>A round is over: the plate that was chosen says how it went, and the next one or the result follows.</summary>
    private void Score(
        Entity<WGEsperLabControlComponent> ent,
        WGEsperTrial trial,
        List<Entity<WGEsperTestPlateComponent>> plates,
        Entity<WGEsperTestPlateComponent> plate,
        bool hit,
        TimeSpan now)
    {
        SetPlates(plates, WGEsperPlateState.Idle);
        SetPlate(plate, hit ? WGEsperPlateState.Recording : WGEsperPlateState.Interrupted, now + ResultTime);
        if (hit)
            trial.Hits++;

        Note(ent, Loc.GetString(hit ? "wg-esper-log-hit" : "wg-esper-log-miss", ("round", trial.Round), ("rounds", trial.Rounds)));
        if (trial.Round < trial.Rounds)
        {
            trial.Round++;
            trial.Resting = true;
            trial.Ends = now + ResultTime;
            return;
        }

        if (trial.Kind == WGEsperTrialKind.ControlledCast)
        {
            Finish(ent, trial, Loc.GetString("wg-esper-trial-score", ("hits", trial.Hits), ("rounds", trial.Rounds)));
            return;
        }

        var odds = (int) MathF.Round(1f / Math.Max(1e-6f, Luck(trial.Hits, trial.Rounds, 1f / plates.Count)));
        Finish(ent, trial, Loc.GetString("wg-esper-trial-blind-score", ("hits", trial.Hits), ("rounds", trial.Rounds), ("odds", odds)));
    }

    /// <summary>The chance of guessing at least this many right.</summary>
    public static float Luck(int hits, int rounds, float chance)
    {
        var total = 0f;
        for (var k = hits; k <= rounds; k++)
        {
            var ways = 1f;
            for (var i = 0; i < k; i++)
            {
                ways *= (rounds - i) / (float) (i + 1);
            }

            total += ways * MathF.Pow(chance, k) * MathF.Pow(1f - chance, rounds - k);
        }

        return Math.Min(1f, total);
    }

    /// <summary>A power was used in reach of the console while a controlled cast waits: right plate, nothing borrowed.</summary>
    private void Judge(Entity<WGEsperLabControlComponent> ent, WGPsionicPowerUsedEvent used, Entity<WGEsperTestPlateComponent>? plate)
    {
        if (ent.Comp.Trial is not { Kind: WGEsperTrialKind.ControlledCast, Resting: false } trial || trial.Subject != used.Psion)
            return;

        var plates = Find<WGEsperTestPlateComponent>(ent);
        var marked = plates.FindIndex(p => p.Owner == trial.Plate);
        if (marked < 0)
            return;

        var hit = plate?.Owner == trial.Plate && used.Borrowed == 0;
        Score(ent, trial, plates, plate ?? plates[marked], hit, _timing.CurTime);
    }

    private WGEsperTrialState Describe(Entity<WGEsperLabControlComponent> ent, WGEsperTrial trial)
    {
        var state = new WGEsperTrialState
        {
            Kind = trial.Kind,
            Subject = trial.Name,
            Round = trial.Round,
            Rounds = trial.Rounds,
            Hits = trial.Hits,
        };
        switch (trial.Kind)
        {
            case WGEsperTrialKind.Stillness:
                state.Total = StillSeconds[trial.Difficulty - 1];
                state.Left = Math.Max(0f, state.Total - trial.Held);
                state.Step = Loc.GetString(trial.On == null ? "wg-esper-step-plate" : "wg-esper-step-still");
                break;
            case WGEsperTrialKind.BlindPlate:
                state.Step = Loc.GetString(trial.Resting ? "wg-esper-step-off" : "wg-esper-step-choose");
                break;
            default:
                state.Total = CastSeconds[trial.Difficulty - 1];
                state.Left = trial.Resting ? state.Total : Math.Max(0f, (float) (trial.Ends - _timing.CurTime).TotalSeconds);
                var marked = Find<WGEsperTestPlateComponent>(ent).FindIndex(p => p.Owner == trial.Plate) + 1;
                state.Step = trial.Resting ? Loc.GetString("wg-esper-step-ready") : Loc.GetString("wg-esper-step-cast", ("plate", marked));
                break;
        }

        return state;
    }

    /// <summary>A subject's report, line by line. Only a plate reads an Esper, so nobody is read without stepping on one.</summary>
    private List<string> Report(Entity<WGEsperLabControlComponent> ent, EntityUid subject)
    {
        var lines = new List<string> { Loc.GetString("wg-esper-report-title", ("name", Identity.Name(subject, EntityManager))) };
        var plates = Find<WGEsperTestPlateComponent>(ent);
        var under = plates.FindIndex(p => Standing(subject, p));
        if (TryComp<WGEsperLabCatComponent>(subject, out var cat))
            lines.Add(Loc.GetString(cat.Other is { } other && Exists(other) ? "wg-esper-report-cat-both" : "wg-esper-report-cat"));
        else if (under < 0)
            lines.Add(Loc.GetString("wg-esper-report-no-reading"));
        else if (!TryComp<WGPsionComponent>(subject, out var psion))
            lines.Add(Loc.GetString("wg-esper-report-ordinary", ("plate", under + 1)));
        else
            Read(lines, psion, under + 1);

        foreach (var (who, result) in ent.Comp.Results.AsEnumerable().Reverse().Where(r => r.Subject == subject).Take(6))
        {
            lines.Add(Loc.GetString("wg-esper-report-trial", ("result", result)));
        }

        return lines;
    }

    private void Read(List<string> lines, WGPsionComponent psion, int plate)
    {
        lines.Add(Loc.GetString("wg-esper-report-esper", ("plate", plate), ("rank", psion.Rank)));
        if (psion.Chrome)
            lines.Add(Loc.GetString("wg-esper-report-chrome"));

        if (psion.Interference != WGEsperInterferenceLevel.Off)
        {
            lines.Add(Loc.GetString("wg-esper-report-interference",
                ("level", Loc.GetString($"wg-esper-interference-name-{WGEsperInterference.Key(psion.Interference)}"))));
        }

        if (psion.BurnoutRemaining > 0f)
            lines.Add(Loc.GetString("wg-esper-report-burnout", ("seconds", (int) MathF.Ceiling(psion.BurnoutRemaining))));
        else if (psion.Strain > 0)
            lines.Add(Loc.GetString("wg-esper-report-strain", ("grade", psion.Strain)));

        lines.Add(Loc.GetString("wg-esper-report-holds", ("holds", psion.Holds), ("capacity", _psionics.Capacity(psion)), ("debt", psion.Debt)));
        lines.Add(Loc.GetString(psion.DrawRate > 0f ? "wg-esper-report-drawing" : psion.Still ? "wg-esper-report-still" : "wg-esper-report-moving",
            ("seconds", psion.DrawRate > 0f ? (int) MathF.Ceiling(1f / psion.DrawRate) : 0)));

        var needed = _progression.Needed(psion);
        if (needed <= 0f)
        {
            lines.Add(Loc.GetString("wg-esper-report-last-rank"));
            return;
        }

        if (psion.TrialReady)
        {
            lines.Add(Loc.GetString("wg-esper-report-ready", ("rank", psion.Rank + 1)));
            return;
        }

        lines.Add(Loc.GetString("wg-esper-report-growth", ("percent", (int) (100f * psion.Experience / needed)), ("rank", psion.Rank + 1)));
        var round = psion.EarnedStillness + psion.EarnedUse + psion.EarnedCompany;
        if (round > 0f)
            lines.Add(Loc.GetString("wg-esper-report-pace", ("rounds", (int) MathF.Ceiling((needed - psion.Experience) / round))));
    }
}

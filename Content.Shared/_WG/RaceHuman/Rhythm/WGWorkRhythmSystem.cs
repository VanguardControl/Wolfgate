using System.Diagnostics.CodeAnalysis;
using Content.Shared._Goobstation.DoAfter;
using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared.Alert;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceHuman.Rhythm;

/// <summary>Counts jobs of one kind done in a row and shortens the next one. Runs on both sides, so the client predicts the length.</summary>
public sealed partial class WGWorkRhythmSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WGJobKindSystem _jobs = default!;

    /// <summary>A human's two hands share the bonus, so losing one loses about half of it.</summary>
    private const float Hands = 2f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWorkRhythmComponent, GetDoAfterDelayMultiplierEvent>(OnGetMultiplier);
        SubscribeLocalEvent<WGWorkRhythmComponent, WGDoAfterStartedEvent>(OnStarted);
        SubscribeLocalEvent<WGWorkRhythmComponent, WGDoAfterEndedEvent>(OnEnded);
        SubscribeLocalEvent<WGWorkRhythmComponent, DamageChangedEvent>(OnDamage);
    }

    /// <summary>What a job's length is multiplied by with both hands; a job of no kind is always at the first step.</summary>
    public float GetMultiplier(Entity<WGWorkRhythmComponent> ent, DoAfterArgs? job)
    {
        var steps = job != null && _jobs.TryGetKind(job, out var kind) && InRhythm(ent, kind) ? ent.Comp.Steps : 0;
        return 1f - ent.Comp.FirstBonus - ent.Comp.StepBonus * steps;
    }

    private bool InRhythm(Entity<WGWorkRhythmComponent> ent, WGJobKindPrototype kind)
    {
        return ent.Comp.Steps > 0 && ent.Comp.Kind is { } current && current.Id == kind.ID && _timing.CurTime < ent.Comp.Until;
    }

    private void OnGetMultiplier(Entity<WGWorkRhythmComponent> ent, ref GetDoAfterDelayMultiplierEvent args)
    {
        // The hands put their flat bonus in themselves; this swaps it for the hand's part of the rhythm.
        var perHand = MathF.Pow(GetMultiplier(ent, args.Job), 1f / Hands) / ent.Comp.HandMultiplier;
        var share = _body.WgHandShare(ent);
        foreach (var (hand, _) in _body.GetBodyChildrenOfType(ent, BodyPartType.Hand))
        {
            if (TryComp<DoAfterDelayMultiplierComponent>(hand, out var flat)
                && MathF.Abs(flat.Multiplier - ent.Comp.HandMultiplier) < 0.001f)
                args.Multiplier *= MathF.Pow(perHand, share);
        }
    }

    private void OnStarted(Entity<WGWorkRhythmComponent> ent, ref WGDoAfterStartedEvent args)
    {
        // The time a long job takes doesn't count as time without it.
        if (TryGetRhythmKind(args.Job.Args, out var kind) && InRhythm(ent, kind))
            SetRhythm(ent, kind, ent.Comp.Steps, args.Job.Args.Delay + ent.Comp.Window);
    }

    private void OnEnded(Entity<WGWorkRhythmComponent> ent, ref WGDoAfterEndedEvent args)
    {
        if (!TryGetRhythmKind(args.Job.Args, out var kind))
            return;

        var inRhythm = InRhythm(ent, kind);
        if (!args.Job.Cancelled)
            SetRhythm(ent, kind, inRhythm ? Math.Min(ent.Comp.Steps + 1, ent.Comp.MaxSteps) : 1, ent.Comp.Window);
        else if (inRhythm)
            SetRhythm(ent, kind, ent.Comp.Steps, ent.Comp.Window);
    }

    private bool TryGetRhythmKind(DoAfterArgs job, [NotNullWhen(true)] out WGJobKindPrototype? kind)
    {
        kind = null;
        return job.MultiplyDelay && job.Delay > TimeSpan.Zero && _jobs.TryGetKind(job, out kind) && kind.Rhythm;
    }

    private void OnDamage(Entity<WGWorkRhythmComponent> ent, ref DamageChangedEvent args)
    {
        if (_timing.ApplyingState || ent.Comp.Steps == 0 || !args.InterruptsDoAfters || args.DamageDelta == null
            || args.DamageDelta.GetTotal() < ent.Comp.HurtThreshold)
            return;

        ent.Comp.Steps = 0;
        ent.Comp.Kind = null;
        Dirty(ent);
        if (_net.IsServer)
            _alerts.ClearAlert(ent, ent.Comp.Alert);
    }

    private void SetRhythm(Entity<WGWorkRhythmComponent> ent, WGJobKindPrototype kind, int steps, TimeSpan time)
    {
        var now = _timing.CurTime;
        ent.Comp.Kind = kind.ID;
        ent.Comp.Steps = steps;
        ent.Comp.Until = now + time;
        Dirty(ent);

        if (_net.IsServer)
            _alerts.ShowAlert(ent, ent.Comp.Alert, (short) steps, (now, ent.Comp.Until), autoRemove: true);
    }
}

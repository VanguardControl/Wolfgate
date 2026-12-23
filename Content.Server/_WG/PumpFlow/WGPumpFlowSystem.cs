using Content.Shared.Atmos;
using Content.Shared.Examine;
using Robust.Shared.Timing;

namespace Content.Server._WG.PumpFlow;

/// <summary>Tells whoever examines a running gas pump how much it moves, and why it moves no more.</summary>
public sealed partial class WGPumpFlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How far back the average reaches, in seconds.</summary>
    private const float Smoothing = 2f;

    /// <summary>Less than this, in moles a second, counts as nothing.</summary>
    private const float Trickle = 0.05f;

    /// <summary>A pump that took this share of its intake pipe's gas has emptied it.</summary>
    private const float EmptiedShare = 0.98f;

    /// <summary>A pump that hasn't run for this long is off. Longer than the slowest atmos step.</summary>
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPumpFlowComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Notes a cycle in which a pump moved gas.</summary>
    /// <param name="moved">Moles it moved.</param>
    /// <param name="held">Moles its intake pipe held before.</param>
    /// <param name="dt">Seconds the cycle stands for.</param>
    public void Moved(EntityUid pump, float moved, float held, float dt)
    {
        Note(pump, moved, held > 0f && moved >= held * EmptiedShare, WGPumpIdle.None, dt);
    }

    /// <summary>Notes a cycle in which a running pump moved nothing.</summary>
    public void Idled(EntityUid pump, WGPumpIdle why, float dt)
    {
        Note(pump, 0f, false, why, dt);
    }

    private void Note(EntityUid pump, float moved, bool emptied, WGPumpIdle idle, float dt)
    {
        if (dt <= 0f)
            return;

        var flow = EnsureComp<WGPumpFlowComponent>(pump);
        var now = _timing.CurTime;
        // One that was just switched on starts from this cycle, not from what it did before.
        var weight = now - flow.LastRun > Stale ? 1f : 1f - MathF.Exp(-dt / Smoothing);
        flow.Rate += (moved / dt - flow.Rate) * weight;
        flow.Emptied += ((emptied ? 1f : 0f) - flow.Emptied) * weight;
        flow.Idle = idle;
        flow.LastRun = now;
    }

    /// <summary>What a pump is doing: moles a second, and whether it takes all the gas its intake pipe gets. False if it isn't running.</summary>
    public bool TryGetFlow(EntityUid pump, out float rate, out bool emptying)
    {
        rate = 0f;
        emptying = false;
        if (!TryComp<WGPumpFlowComponent>(pump, out var flow) || _timing.CurTime - flow.LastRun > Stale)
            return false;

        rate = flow.Rate;
        emptying = flow.Rate >= Trickle && flow.Emptied > 0.5f;
        return true;
    }

    private void OnExamined(Entity<WGPumpFlowComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !Transform(ent).Anchored || !TryGetFlow(ent, out var rate, out var emptying))
            return;

        // Under the line that says what it is set to.
        using (args.PushGroup(nameof(WGPumpFlowSystem), -1))
        {
            if (rate < Trickle)
            {
                if (IdleText(ent.Comp.Idle) is { } text)
                    args.PushMarkup(Loc.GetString(text));

                return;
            }

            args.PushMarkup(Loc.GetString("wg-pump-flow-moving", ("rate", rate < 10f ? MathF.Round(rate, 1) : MathF.Round(rate))));
            if (emptying)
                args.PushMarkup(Loc.GetString("wg-pump-flow-emptying"));
        }
    }

    private static string? IdleText(WGPumpIdle idle)
    {
        return idle switch
        {
            WGPumpIdle.AtPressure => "wg-pump-flow-at-pressure",
            WGPumpIdle.NoGas => "wg-pump-flow-no-gas",
            WGPumpIdle.Blocked => "wg-pump-flow-blocked",
            _ => null,
        };
    }
}

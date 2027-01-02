using Content.Server._WG.Wolfmed.Wounds;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Stasis;

/// <summary>Keep: a severed limb or a dead body stays exactly as fresh as it is, for a while. Nothing brings freshness back.</summary>
public sealed partial class WGPsionicKeepSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedRottingSystem _rotting = default!;
    [Dependency] private WolfmedNecrosisSystem _necrosis = default!;

    private static readonly TimeSpan Step = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicKeptComponent, IsRottingEvent>(OnRotting);
        SubscribeLocalEvent<WGPsionicKeptComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Keeps something as it is. False, with why, if it is alive, past saving, or in no hurry.</summary>
    public bool Keep(EntityUid target, TimeSpan time, out string? refusal)
    {
        refusal = null;
        if (Refusal(target) is { } why)
        {
            refusal = Loc.GetString(why);
            return false;
        }

        var now = _timing.CurTime;
        var kept = EnsureComp<WGPsionicKeptComponent>(target);
        kept.Until = now + time;
        kept.Next = now + Step;
        return true;
    }

    /// <summary>Why something can't be kept, if it can't.</summary>
    private string? Refusal(EntityUid target)
    {
        if (HasComp<BodyPartComponent>(target))
        {
            if (!TryComp<WolfmedNecrosisComponent>(target, out var necrosis) || _necrosis.GetSeveredState((target, necrosis)) is not { } state)
                return "wg-psionics-keep-needless";

            return state == WolfmedSeveredLimbState.Necrotic ? "wg-psionics-keep-late" : null;
        }

        if (HasComp<MobStateComponent>(target) && !_mobState.IsDead(target))
            return "wg-psionics-keep-alive";

        if (_rotting.IsRotten(target))
            return "wg-psionics-keep-late";

        return HasComp<PerishableComponent>(target) ? null : "wg-psionics-keep-needless";
    }

    private void OnRotting(Entity<WGPsionicKeptComponent> ent, ref IsRottingEvent args)
    {
        args.Handled = true;
    }

    private void OnExamined(Entity<WGPsionicKeptComponent> ent, ref ExaminedEvent args)
    {
        var minutes = (int) Math.Ceiling(Math.Max(0, (ent.Comp.Until - _timing.CurTime).TotalMinutes));
        args.PushMarkup(Loc.GetString("wg-psionics-keep-examine", ("minutes", minutes)));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicKeptComponent>();
        while (query.MoveNext(out var uid, out var kept))
        {
            if (now < kept.Next)
                continue;

            kept.Next += Step;
            if (now >= kept.Until)
            {
                RemCompDeferred<WGPsionicKeptComponent>(uid);
                continue;
            }

            // Whatever is still joined to it has a clock of its own.
            foreach (var (part, _) in _body.GetBodyPartChildren(uid))
            {
                _necrosis.Postpone(part, Step);
            }
        }
    }
}

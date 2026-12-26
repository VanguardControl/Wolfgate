using System.Linq;
using Content.Shared._WG.Proteans;
using Content.Shared._WG.RMCCore.Deafness;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared.Bed.Sleep;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Speech.Muting;
using Content.Shared.Stunnable;

namespace Content.Server._WG.Proteans;

/// <summary>
/// What a driven host's state would otherwise do to the Protean driving it: sleep's stun and a knockout's blindness are
/// lifted until the body is handed back, and the actions a critical body is given stay its own player's.
/// </summary>
public sealed partial class WGProteanWornSystem
{
    [Dependency] private BlindableSystem _blindable = default!;
    [Dependency] private Content.Shared.StatusEffect.StatusEffectsSystem _timedEffects = default!;

    /// <summary>
    /// Whether the host can't answer for their body: critical, dead, asleep or knocked out. A trip, a stun or lying down
    /// doesn't count.
    /// </summary>
    public bool IsDown(EntityUid host)
    {
        return !_mobState.IsAlive(host) || IsOut(host);
    }

    /// <summary>Asleep, by choice or forced, or knocked out.</summary>
    private bool IsOut(EntityUid host)
    {
        return HasComp<SleepingComponent>(host) || HasComp<RMCUnconsciousComponent>(host);
    }

    /// <summary>
    /// Takes the holds of sleep and of a knockout off a driven body. A hold running on a timer of its own, such as a
    /// stun baton's, stays until it runs out. True if anything came off.
    /// </summary>
    private bool LiftSleep(EntityUid host)
    {
        if (!IsOut(host))
            return false;

        var lifted = Lift<StunnedComponent>(host, "Stun");
        lifted |= Lift<KnockedDownComponent>(host, "KnockedDown");
        if (!HasComp<RMCUnconsciousComponent>(host))
            return lifted;

        lifted |= Lift<TemporaryBlindnessComponent>(host, "TemporaryBlindness");
        lifted |= Lift<MutedComponent>(host, "Muted");
        lifted |= Lift<DeafComponent>(host, "Deaf");
        return lifted;
    }

    private bool Lift<T>(EntityUid host, string effect) where T : IComponent
    {
        return HasComp<T>(host) && !_timedEffects.HasStatusEffect(host, effect) && RemComp<T>(host);
    }

    /// <summary>Puts back on a body still asleep or knocked out what <see cref="LiftSleep"/> took off it.</summary>
    private void RestoreSleep(EntityUid host)
    {
        if (TryComp(host, out SleepingComponent? sleeping))
            _actions.SetEnabled(sleeping.WakeAction, true);

        if (!IsOut(host))
            return;

        EnsureComp<StunnedComponent>(host);
        EnsureComp<KnockedDownComponent>(host);
        if (!HasComp<RMCUnconsciousComponent>(host))
            return;

        EnsureComp<TemporaryBlindnessComponent>(host);
        EnsureComp<MutedComponent>(host);
        EnsureComp<DeafComponent>(host);
    }

    /// <summary>
    /// Keeps the host's critical actions (<see cref="WGProteanWearableComponent.ControlHiddenActions"/>) from the Protean
    /// driving it, and a sleeper's Wake up unusable. Run every tick, since the body may be given them while driven.
    /// </summary>
    private void HideHostActions(Entity<WGProteanControlledComponent> ent, WGProteanWearableComponent wearable)
    {
        var hidden = _actions.GetActions(ent)
            .Where(a => Prototype(a.Id) is { } proto && wearable.ControlHiddenActions.Contains(proto.ID))
            .Select(a => a.Id)
            .ToArray();
        foreach (var action in hidden)
        {
            _actions.RemoveAction(ent, action);
            ent.Comp.HiddenActions.Add(action);
        }

        if (TryComp(ent, out SleepingComponent? sleeping))
            _actions.SetEnabled(sleeping.WakeAction, false);
    }

    /// <summary>Gives the host back the hidden actions that still stand; their own systems delete the ones that don't.</summary>
    private void ReturnHostActions(Entity<WGProteanControlledComponent> ent)
    {
        foreach (var action in ent.Comp.HiddenActions)
        {
            if (!TerminatingOrDeleted(action) && _actions.TryGetActionData(action, out var data) && data.AttachedEntity == null)
                _actions.AddActionDirect(ent, action);
        }

        ent.Comp.HiddenActions.Clear();
    }
}

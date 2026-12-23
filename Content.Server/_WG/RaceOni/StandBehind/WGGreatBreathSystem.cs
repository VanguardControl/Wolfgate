using Content.Server.Actions;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.StandBehind;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Actions.Events;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.StandBehind;

/// <summary>
/// One great breath: two seconds standing still with the guard down, loud enough for everyone near to know. Any hit, or
/// any move of their own, ends it with nothing gained, and the wait runs all the same.
/// </summary>
public sealed partial class WGGreatBreathSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGreatBreathComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGGreatBreathComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGGreatBreathComponent, WGGreatBreathActionEvent>(OnAction);
        SubscribeLocalEvent<WGGreatBreathComponent, DoAfterAttemptEvent<WGGreatBreathDoAfterEvent>>(OnBreathing);
        SubscribeLocalEvent<WGGreatBreathComponent, WGGreatBreathDoAfterEvent>(OnBreathed);
        SubscribeLocalEvent<WGGreatBreathComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeLocalEvent<WGGreatBreathComponent, WGMeleeLandedEvent>(OnBlow);
        SubscribeLocalEvent<WGGreatBreathComponent, DisarmAttemptEvent>(OnShoved);
        SubscribeLocalEvent<WGGreatBreathComponent, CMDisarmEvent>(OnTackled);
        SubscribeLocalEvent<WGGreatBreathComponent, RejuvenateEvent>(OnRejuvenate);
    }

    private void OnMapInit(Entity<WGGreatBreathComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGGreatBreathComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGGreatBreathComponent> ent, ref WGGreatBreathActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryBreathe(ent);
    }

    /// <summary>Begins a great breath, or says why not.</summary>
    public bool TryBreathe(Entity<WGGreatBreathComponent> ent)
    {
        if (Refusal(ent) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.Time, new WGGreatBreathDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
            AttemptFrequency = AttemptFrequency.EveryTick,
        };

        ent.Comp.Began = _timing.CurTime;
        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        ent.Comp.Breath = id;
        ent.Comp.Ready = _timing.CurTime + ent.Comp.Cooldown;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Cooldown);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-breath-start", ("user", Identity.Entity(ent, EntityManager))), ent, PopupType.Medium);
        return true;
    }

    private string? Refusal(Entity<WGGreatBreathComponent> ent)
    {
        if (!_strength.CanKeep(ent))
            return "wg-oni-refuse-out";

        if (_timing.CurTime < ent.Comp.Ready)
            return "wg-oni-breath-wait";

        if (TryComp<WGMeleeCombatantComponent>(ent, out var combatant) && (combatant.Guarding || combatant.WindupWeapon != null))
            return "wg-oni-breath-guard";

        return TryComp<StaminaComponent>(ent, out var stamina) && !stamina.Critical && stamina.StaminaDamage > 0f ? null : "wg-oni-breath-full";
    }

    /// <summary>Raising a guard, swinging, winding up or dodging ends the breath.</summary>
    private void OnBreathing(Entity<WGGreatBreathComponent> ent, ref DoAfterAttemptEvent<WGGreatBreathDoAfterEvent> args)
    {
        if (TryComp<WGMeleeCombatantComponent>(ent, out var combatant)
            && (combatant.Guarding || combatant.WindupWeapon != null || combatant.LastExertion > ent.Comp.Began))
            args.Cancel();
    }

    private void OnBreathed(Entity<WGGreatBreathComponent> ent, ref WGGreatBreathDoAfterEvent args)
    {
        ent.Comp.Breath = null;
        if (args.Handled)
            return;

        args.Handled = true;
        if (args.Cancelled)
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-breath-lost"), ent, ent, PopupType.SmallCaution);
            return;
        }

        if (TryComp<StaminaComponent>(ent, out var stamina) && !stamina.Critical && stamina.StaminaDamage > 0f)
            _stamina.TakeStaminaDamage(ent, -MathF.Min(ent.Comp.Stamina, stamina.StaminaDamage), stamina, visual: false);
    }

    private void OnHit(Entity<WGGreatBreathComponent> ent, ref WolfmedBodyHitEvent args)
    {
        CutShort(ent);
    }

    private void OnBlow(Entity<WGGreatBreathComponent> ent, ref WGMeleeLandedEvent args)
    {
        CutShort(ent);
    }

    /// <summary>A xeno's tackle takes the place of a shove and never gets as far as one.</summary>
    private void OnTackled(Entity<WGGreatBreathComponent> ent, ref CMDisarmEvent args)
    {
        CutShort(ent);
    }

    private void OnShoved(Entity<WGGreatBreathComponent> ent, ref DisarmAttemptEvent args)
    {
        CutShort(ent);
    }

    private void CutShort(Entity<WGGreatBreathComponent> ent)
    {
        if (ent.Comp.Breath is { } breath)
            _doAfter.Cancel(breath);
    }

    private void OnRejuvenate(Entity<WGGreatBreathComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Ready = TimeSpan.Zero;
        _actions.ClearCooldown(ent.Comp.ActionEntity);
    }
}

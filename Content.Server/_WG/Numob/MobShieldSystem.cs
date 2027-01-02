using Content.Server.NPC.Components;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.NPC;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Has mobs with a shield in hand hold it up on the way to whoever they hunt, and lower it to strike.</summary>
public sealed partial class MobShieldSystem : EntitySystem
{
    /// <summary>How many looks a raised shield stays up for without another. A guard that is meant to last is no time to strike.</summary>
    private const float Looks = 3f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedCombatModeSystem _stance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMeleeCombatSystem _combat = default!;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveNPCComponent, MobShieldComponent, MobSensesComponent, WGMeleeCombatantComponent>();
        while (query.MoveNext(out var uid, out _, out var shield, out var senses, out var combatant))
        {
            if (now < shield.NextLook)
                continue;

            var wait = TimeSpan.FromSeconds(_ai.Pace(uid, shield.Interval));
            shield.NextLook = now + wait;
            // Whatever else brought it down, such as a blow that broke it.
            shield.Up &= combatant.Guarding;
            if (Holds((uid, shield), senses) is { } target)
                Raise((uid, shield, combatant), target, now + wait * Looks);
            else
                Lower((uid, shield, combatant));
        }
    }

    /// <summary>Whoever it has to hold its shield up against now.</summary>
    private EntityUid? Holds(Entity<MobShieldComponent> ent, MobSensesComponent senses)
    {
        if (TryComp<StaminaComponent>(ent, out var stamina))
            ent.Comp.Resting = stamina.StaminaDamage >= (ent.Comp.Resting ? ent.Comp.Rested : ent.Comp.Tired);

        return !ent.Comp.Resting && senses is { HostileVisible: true, Hostile: { } target } && senses.HostileDistance > ent.Comp.LowersAt && Exists(target)
               && _combat.HeldShield(ent) != null ? target : null;
    }

    private void Raise(Entity<MobShieldComponent, WGMeleeCombatantComponent> ent, EntityUid target, TimeSpan until)
    {
        var (uid, shield, combatant) = ent;
        if (!shield.Up)
        {
            // An answer to a blow comes first, and nobody can hold anything up who isn't set to fight.
            if (combatant.Guarding)
                return;

            _stance.SetInCombatMode(uid, true);
            if (!_combat.TryRaiseGuard((uid, combatant), parry: false))
                return;

            shield.Up = true;
            _ai.Log(uid, MobDecisionKind.MeleeGuard, _transform.GetMapCoordinates(target));
        }

        combatant.NpcGuardUntil = until;
    }

    private void Lower(Entity<MobShieldComponent, WGMeleeCombatantComponent> ent)
    {
        var (uid, shield, combatant) = ent;
        if (!shield.Up)
            return;

        shield.Up = false;
        combatant.NpcGuardUntil = TimeSpan.Zero;
        _combat.LowerGuard(uid);
        if (!HasComp<NPCMeleeCombatComponent>(uid))
            _stance.SetInCombatMode(uid, false);
    }
}

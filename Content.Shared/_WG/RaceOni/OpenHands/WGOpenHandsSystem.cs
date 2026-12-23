using System.Linq;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.OpenHands;

/// <summary>
/// Two empty hands that punch and guard like a weapon. Holding anything, or wearing gloves that are a weapon, leaves the
/// usual fists. A grip on someone counts as empty.
/// </summary>
public sealed partial class WGOpenHandsSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOpenHandsComponent, WGMeleeStatEvent>(OnStat);
        SubscribeLocalEvent<WGOpenHandsComponent, GetMeleeDamageEvent>(OnDamage);
    }

    /// <summary>Whether someone's hands are empty, but for a grip on whoever they pull.</summary>
    public bool HasEmptyHands(EntityUid uid)
    {
        var pulled = CompOrNull<PullerComponent>(uid)?.Pulling;
        return _hands.EnumerateHeld(uid)
            .All(held => pulled != null && TryComp<VirtualItemComponent>(held, out var grip) && grip.BlockingEntity == pulled);
    }

    private void OnStat(Entity<WGOpenHandsComponent> ent, ref WGMeleeStatEvent args)
    {
        if (args.Stat == WGMeleeStat.UnarmedGuardMultiplier && args.Weapon == ent.Owner && HasEmptyHands(ent))
            args.Value = MathF.Min(args.Value, ent.Comp.GuardCost);
    }

    private void OnDamage(Entity<WGOpenHandsComponent> ent, ref GetMeleeDamageEvent args)
    {
        if (args.Weapon != ent.Owner || !HasEmptyHands(ent))
            return;

        var usual = args.Damage.DamageDict.GetValueOrDefault(Blunt);
        args.Damage.DamageDict[Blunt] = usual + FixedPoint2.New(ent.Comp.Punch * _damage.UniversalMeleeDamageModifier);
    }
}

using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Weapons.Ranged.Systems;

/// <summary>
/// Battery guns with several settings: keeps the shot count exact after a switch, and shows a beam setting's damage.
/// </summary>
public sealed partial class WGFireModeSystem : EntitySystem
{
    [Dependency] private DamageExamineSystem _damageExamine = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BatteryWeaponFireModesComponent, UpdateClientAmmoEvent>(OnAmmoChanged);
        SubscribeLocalEvent<BatteryWeaponFireModesComponent, DamageExamineEvent>(OnDamageExamine);
    }

    private void OnAmmoChanged(Entity<BatteryWeaponFireModesComponent> ent, ref UpdateClientAmmoEvent args)
    {
        // The shared switch scales the last count and rounds it, so it drifts by a shot.
        _gun.WgRefreshBatteryShots(ent);
    }

    private void OnDamageExamine(Entity<BatteryWeaponFireModesComponent> ent, ref DamageExamineEvent args)
    {
        // The gun's own examine handles projectiles only.
        if (!TryComp<ProjectileBatteryAmmoProviderComponent>(ent, out var provider)
            || !_prototypes.TryIndex<EntityPrototype>(provider.Prototype, out var shot)
            || !shot.TryComp<HitscanBasicDamageComponent>(out var beam, Factory))
            return;

        var damage = _damageable.ApplyUniversalAllModifiers(beam.Damage * _damageable.UniversalHitscanDamageModifier);
        _damageExamine.AddDamageExamine(args.Message, damage, Loc.GetString("damage-hitscan"));
    }
}

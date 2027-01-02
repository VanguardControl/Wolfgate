using Content.Shared._WG.Weapons.Ranged.Components;
using Content.Shared.Damage;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server.Weapons.Ranged.Systems;

/// <summary>Gives a shot's Structural damage a multiplier of its own, see <see cref="WGGunStructuralComponent"/>.</summary>
public sealed partial class GunSystem
{
    private const string StructuralDamage = "Structural";

    /// <summary>Called before the gun's multiplier is applied, which then brings Structural to the component's value.</summary>
    private void WgScaleStructural(EntityUid shot, EntityUid gunUid, GunComponent gun)
    {
        if (gun.DamageModifier <= 0f || !TryComp<WGGunStructuralComponent>(gunUid, out var structural))
            return;

        var factor = structural.Modifier / gun.DamageModifier;
        if (_hitscanDamageQuery.TryComp(shot, out var beam))
            beam.Damage = Scaled(beam.Damage, factor);
        else if (_projectileQuery.TryComp(shot, out var projectile))
            projectile.Damage = Scaled(projectile.Damage, factor);
    }

    private static DamageSpecifier Scaled(DamageSpecifier damage, float factor)
    {
        if (!damage.DamageDict.TryGetValue(StructuralDamage, out var amount))
            return damage;

        // A copy, as a fresh shot may still hold its prototype's numbers.
        var scaled = new DamageSpecifier(damage);
        scaled.DamageDict[StructuralDamage] = amount * factor;
        return scaled;
    }
}

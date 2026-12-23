using Content.Shared._WG.RaceProtogen.Halves;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;

namespace Content.Shared._Onyx.Wounds;

public sealed partial class PainSystem
{
    /// <summary>
    /// The pain a Protogen's limb settles at: what its machine wounds give, or what the same damage gives in flesh if
    /// that is more. Machine wounds alone hurt less, which would be an edge in a fight.
    /// </summary>
    private FixedPoint2 WgProtogenLimbFloor(EntityUid part, FixedPoint2 floor)
    {
        if (!TryComp(part, out WGProtogenLimbComponent? limb) || !TryComp(part, out DamageableComponent? damageable))
            return floor;

        var flesh = FixedPoint2.Zero;
        foreach (var (type, pain) in limb.FleshPain)
        {
            var damage = damageable.Damage.DamageDict.GetValueOrDefault(type.Id);
            if (damage >= limb.PainFrom)
                flesh += damage * pain;
        }

        return FixedPoint2.Max(floor, flesh);
    }
}

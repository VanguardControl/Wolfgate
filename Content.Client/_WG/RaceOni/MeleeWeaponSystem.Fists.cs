using Content.Shared.Weapons.Melee;

namespace Content.Client.Weapons.Melee;

public sealed partial class MeleeWeaponSystem
{
    /// <summary>
    /// Whether the heavy attack key shoves, as it does for most with bare hands. Fists whose attack mode has a heavy blow
    /// of its own wind that up.
    /// </summary>
    public bool WGShoves(EntityUid user, EntityUid weapon, MeleeWeaponComponent melee)
    {
        return melee.AltDisarm && weapon == user && !_wgMelee.FistsWindUp(user);
    }
}

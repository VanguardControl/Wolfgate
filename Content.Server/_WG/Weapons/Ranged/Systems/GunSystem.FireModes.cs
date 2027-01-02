using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    /// <summary>Counts a battery gun's shots again from its real charge.</summary>
    public void WgRefreshBatteryShots(EntityUid uid)
    {
        if (TryComp<ProjectileBatteryAmmoProviderComponent>(uid, out var provider))
            UpdateShots(uid, provider);
    }
}

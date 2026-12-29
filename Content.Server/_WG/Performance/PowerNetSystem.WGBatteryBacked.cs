using Content.Shared.Power.Components;

namespace Content.Server.Power.EntitySystems;

public sealed partial class PowerNetSystem
{
    /// <summary>
    /// The receivers with a battery of their own. Lights, doors and vents have none, and asking every
    /// receiver for the component was a good part of the power update.
    /// </summary>
    private readonly HashSet<EntityUid> _wgBatteryBacked = new();

    private void WGInitializeBatteryBacked()
    {
        SubscribeLocalEvent<ApcPowerReceiverBatteryComponent, ComponentStartup>(OnWGBatteryStartup);
        SubscribeLocalEvent<ApcPowerReceiverBatteryComponent, ComponentShutdown>(OnWGBatteryShutdown);
    }

    private void OnWGBatteryStartup(Entity<ApcPowerReceiverBatteryComponent> ent, ref ComponentStartup args)
    {
        _wgBatteryBacked.Add(ent);
    }

    private void OnWGBatteryShutdown(Entity<ApcPowerReceiverBatteryComponent> ent, ref ComponentShutdown args)
    {
        _wgBatteryBacked.Remove(ent);
    }
}

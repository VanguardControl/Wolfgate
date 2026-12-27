using Content.Shared._WG.Proteans;

namespace Content.Shared.Bed.Sleep;

public sealed partial class SleepingSystem
{
    /// <summary>
    /// Whether the Protean a sleeper wears drives the body, so sleep doesn't hold its eyes, hands or voice. Stun and
    /// knockdown are components of their own, which the worn system takes off while it drives.
    /// </summary>
    private bool WgProteanDrives(EntityUid sleeper)
    {
        return HasComp<WGProteanControlledComponent>(sleeper);
    }
}

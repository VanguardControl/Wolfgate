using Content.Shared._WG.Proteans;

namespace Content.Server.Medical;

public sealed partial class HealingSystem
{
    /// <summary>How much of the usual time treating someone takes this user.</summary>
    private float WgHealingDelay(EntityUid user)
    {
        var ev = new WGHealingDelayEvent(1f);
        RaiseLocalEvent(user, ref ev);
        return ev.Multiplier;
    }
}

using Content.Shared._WG.Proteans;

namespace Content.Server._WG.Proteans;

public sealed partial class WGNanomassSystem
{
    /// <summary>
    /// Being fed, or given another Protean's mass, speeds up ordinary healing for
    /// <see cref="WGNanomassComponent.FedTime"/> and lifts its wait after a hit. It costs mass as it always does.
    /// </summary>
    private void NoteFed(WGNanomassComponent nanomass)
    {
        nanomass.FedUntil = _timing.CurTime + nanomass.FedTime;
    }

    /// <summary>How fast the body heals now, as a multiple of its usual rate; 0 while it waits out its last hit.</summary>
    private static float HealSpeed(WGNanomassComponent nanomass, TimeSpan now)
    {
        if (now < nanomass.FedUntil)
            return nanomass.FedBoost;

        return now >= nanomass.LastHit + nanomass.HealDelay ? 1f : 0f;
    }
}

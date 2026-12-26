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

    /// <summary>Takes a small thing straight in, for what its materials are worth and never less than <paramref name="least"/>.</summary>
    public void Swallow(Entity<WGNanomassComponent> ent, EntityUid item, float least)
    {
        SetMass(ent.AsNullable(), GetMass(ent) + MathF.Max(YieldPerItem(ent, item, out _), least));
        QueueDel(item);
    }

    /// <summary>How fast the body heals now, as a multiple of its usual rate; 0 while it waits out its last hit.</summary>
    private static float HealSpeed(WGNanomassComponent nanomass, TimeSpan now)
    {
        if (now < nanomass.FedUntil)
            return nanomass.FedBoost;

        return now >= nanomass.LastHit + nanomass.HealDelay ? 1f : 0f;
    }
}

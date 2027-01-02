using Content.Server._WG.AdsIncursion.Components;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;

namespace Content.Server._WG.AdsIncursion.Systems;

public sealed partial class WGAdsCampaignSystem
{
    /// <summary>
    /// The campaign ends its own encounters, so none is ended for having slept. One on its way somewhere flies on with
    /// nobody near; nodes, pickets, sentinels on their rounds, and an interdictor or a dreadnought at its post may sleep.
    /// </summary>
    private void OnLeftAlone(ref WGEncounterLeftAloneEvent args)
    {
        var uid = args.Encounter;
        if (!IsCampaignEncounter(uid))
            return;

        args.Stays = true;
        args.FliesOn |= TryComp<WGEncounterComponent>(uid, out var encounter) && encounter.Resolution == null
            && (HasComp<WGAdsDeploymentComponent>(uid) || HasComp<WGAdsSweepComponent>(uid)
                || TryComp<WGAdsInterdictorComponent>(uid, out var interdictor) && !interdictor.Arrived
                || TryComp<WGAdsSentinelComponent>(uid, out var sentinel)
                    && (sentinel.Phase != WGAdsSentinelPhase.Circling || IsTravelling(encounter, sentinel.Lead))
                || TryComp<WGAdsDreadnoughtComponent>(uid, out var dreadnought)
                    && (dreadnought.Target != null || IsTravelling(encounter, dreadnought.Lead)));
    }

    /// <summary>Whether an encounter's lead is still on its way to its post: a sentinel back to its rounds, or a dreadnought to its node.</summary>
    private bool IsTravelling(WGEncounterComponent encounter, string lead)
    {
        return encounter.Ships.TryGetValue(lead, out var ship) && _objectives.IsTravelling(ship.Grid, ship.Group);
    }
}

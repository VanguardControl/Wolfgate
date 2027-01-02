using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.ReaverCampaign.Components;

namespace Content.Server._WG.ReaverCampaign.Systems;

public sealed partial class WGReaverCampaignSystem
{
    /// <summary>
    /// The campaign ends its own encounters, so none is ended for having slept. One on its way somewhere flies on with
    /// nobody near; strongholds, batteries and a reinforcement that guards its stronghold may sleep.
    /// </summary>
    private void OnLeftAlone(ref WGEncounterLeftAloneEvent args)
    {
        var uid = args.Encounter;
        if (!IsCampaignEncounter(uid))
            return;

        args.Stays = true;
        args.FliesOn |= TryComp<WGEncounterComponent>(uid, out var encounter) && encounter.Resolution == null
            && (HasComp<WGReaverConvoyComponent>(uid) || HasComp<WGReaverPatrolComponent>(uid)
                || HasComp<WGReaverRaidComponent>(uid) || HasComp<WGReaverResponseComponent>(uid)
                || TryComp<WGReaverReinforcementComponent>(uid, out var reinforcement)
                && reinforcement.Phase is not (WGReaverReinforcementPhase.Docked or WGReaverReinforcementPhase.Holding));
    }
}

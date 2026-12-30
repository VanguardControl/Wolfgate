using System.Linq;
using Content.Server._WG.Encounters.Components;
using Content.Shared._Mono.Company;

namespace Content.Server._WG.Encounters.Systems;

/// <summary>A vessel fighting a ship's enemies in another encounter counts as fighting them in its own.</summary>
public sealed partial class WGEncounterRewardSystem
{
    [Dependency] private WGEncounterZoneSystem _zones = default!;

    /// <summary>A vessel's recent hits on ships of other encounters that are at war with a ship.</summary>
    private int HitsOnFoesElsewhere(EntityUid grid, EntityUid own, EntityUid attacker, TimeSpan now)
    {
        var company = CompOrNull<CompanyComponent>(grid)?.CompanyName.Id ?? string.Empty;
        var hits = 0;
        var encounters = EntityQueryEnumerator<WGEncounterComponent>();
        while (encounters.MoveNext(out var uid, out var encounter))
        {
            if (uid == own)
                continue;

            foreach (var ((shooter, side), fire) in encounter.Fire)
            {
                if (shooter == attacker && encounter.Ships.Values.Any(foe => foe.Side == side
                        && _zones.AtWar(company, CompOrNull<CompanyComponent>(foe.Grid)?.CompanyName.Id ?? string.Empty)))
                    hits += fire.Count(hit => now - hit <= FireWindow);
            }
        }

        return hits;
    }
}

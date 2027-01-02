using System.Linq;
using Content.Shared.Clothing;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.JobCards;

/// <summary>Works out which job card a character has picked, before there is a body to look at.</summary>
public static class WGJobCardRules
{
    /// <summary>The card picked for a role, else the one its loadout falls back on, else null for a role without cards.</summary>
    public static WGJobCardPrototype? Picked(HumanoidCharacterProfile profile, string? jobId, IPrototypeManager protoManager)
    {
        if (string.IsNullOrEmpty(jobId))
            return null;

        var cards = protoManager.EnumeratePrototypes<WGJobCardPrototype>().Where(c => c.Role.Id == jobId).ToList();
        var roleId = LoadoutSystem.GetJobPrototype(jobId);
        if (cards.Count == 0 || !protoManager.TryIndex<RoleLoadoutPrototype>(roleId, out var role))
            return null;

        if (profile.Loadouts.TryGetValue(roleId, out var loadout))
        {
            foreach (var picks in loadout.SelectedLoadouts.Values)
            {
                if (cards.FirstOrDefault(c => picks.Any(p => p.Prototype == c.Loadout)) is { } picked)
                    return picked;
            }
        }

        foreach (var groupId in role.Groups)
        {
            if (protoManager.TryIndex(groupId, out var group)
                && cards.FirstOrDefault(c => group.Fallbacks.Contains(c.Loadout)) is { } fallback)
                return fallback;
        }

        return null;
    }

    /// <summary>Whether the character draws the role's salary: not with an off-duty card picked.</summary>
    public static bool IsPaid(HumanoidCharacterProfile profile, string? jobId, IPrototypeManager protoManager)
    {
        return Picked(profile, jobId, protoManager)?.Paid ?? true;
    }

    /// <summary>The picked card's title, or null where it only repeats the role's name.</summary>
    public static string? PickedTitle(HumanoidCharacterProfile profile, string? jobId, IPrototypeManager protoManager)
    {
        if (Picked(profile, jobId, protoManager) is not { } card
            || !protoManager.TryIndex(card.Role, out var role))
            return null;

        var title = Loc.GetString(card.Title);
        return title == role.LocalizedName ? null : title;
    }
}

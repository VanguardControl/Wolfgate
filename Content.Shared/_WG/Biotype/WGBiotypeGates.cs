using System.Linq;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Biotype;

/// <summary>Gates that follow a character's effective biotype instead of its species id.</summary>
public static class WGBiotypeGates
{
    /// <summary>The profile's biotype with Default turned into its species' own.</summary>
    public static WGBiotype Effective(HumanoidCharacterProfile profile, IPrototypeManager protoManager)
    {
        return protoManager.TryIndex(profile.Species, out var species)
            ? WGBiotypeRules.Resolve(profile.Biotype, species)
            : profile.Biotype;
    }

    /// <summary>The Fluent key of a biotype's display name.</summary>
    public static string NameKey(WGBiotype biotype)
    {
        return biotype switch
        {
            WGBiotype.Organic => "wg-biotype-organic",
            WGBiotype.Synthetic => "wg-biotype-synthetic",
            _ => "wg-biotype-default",
        };
    }

    /// <summary>Whether the trait lists the profile's effective biotype in its biotype blacklist.</summary>
    public static bool TraitBlocked(TraitPrototype trait, HumanoidCharacterProfile profile, IPrototypeManager protoManager)
    {
        return trait.BiotypeBlacklist.Count > 0 && trait.BiotypeBlacklist.Contains(Effective(profile, protoManager));
    }

    /// <summary>
    /// Whether the profile has the trait only because it was saved with it before its biotype was barred from it.
    /// Validation leaves it, so nobody loses traits by just joining; the character creator takes it off.
    /// </summary>
    public static bool TraitKept(TraitPrototype trait, HumanoidCharacterProfile profile, IPrototypeManager protoManager)
    {
        return trait.BiotypeLostReason != null && profile.TraitPreferences.Contains(trait.ID) &&
               TraitBlocked(trait, profile, protoManager);
    }

    /// <summary>
    /// Takes the barred traits off a profile a client sent, unless one of its saved characters already keeps the same
    /// one: a client may go on with it, or copy the character, but not add it anew.
    /// </summary>
    public static HumanoidCharacterProfile WithoutNewKeptTraits(HumanoidCharacterProfile profile,
        IEnumerable<ICharacterProfile> saved, IPrototypeManager protoManager)
    {
        var characters = saved.OfType<HumanoidCharacterProfile>().ToList();
        foreach (var id in profile.TraitPreferences)
        {
            if (protoManager.TryIndex(id, out var trait) && TraitKept(trait, profile, protoManager) &&
                !characters.Any(character => TraitKept(trait, character, protoManager)))
                profile = profile.WithoutTraitPreference(id, protoManager);
        }

        return profile;
    }

    /// <summary>How many points the profile's traits are over a category's limit, or 0.</summary>
    public static int PointsOver(HumanoidCharacterProfile profile, TraitCategoryPrototype category, IPrototypeManager protoManager)
    {
        if (category.MaxTraitPoints is not { } max)
            return 0;

        var points = 0;
        foreach (var id in profile.TraitPreferences)
        {
            if (protoManager.TryIndex(id, out var trait) && trait.Category?.Id == category.ID)
                points += trait.Cost;
        }

        return Math.Max(0, points - max);
    }
}

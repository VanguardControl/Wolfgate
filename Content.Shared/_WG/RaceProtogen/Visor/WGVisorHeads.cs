using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceProtogen.Visor;

/// <summary>Which head a visor is on, and which markings are one.</summary>
public static class WGVisorHeads
{
    /// <summary>The head of a body, or null for one that has nothing to show a visor on.</summary>
    public static ProtoId<WGVisorHeadPrototype>? Find(WGProtogenVisorComponent visor, HumanoidAppearanceComponent humanoid)
    {
        if (visor.Heads.Count == 0)
            return visor.Head;

        foreach (var worn in humanoid.MarkingSet.Markings.Values)
        {
            if (Find(visor, worn) is { } head)
                return head;
        }

        return null;
    }

    /// <summary>
    /// The head a character spawns with. One whose player never picked a chassis has none in the profile, so the set is made up
    /// as it is on the body.
    /// </summary>
    public static ProtoId<WGVisorHeadPrototype>? Find(WGProtogenVisorComponent visor, HumanoidCharacterProfile profile, IPrototypeManager prototypes)
    {
        if (visor.Heads.Count == 0)
            return visor.Head;

        if (!prototypes.TryIndex(profile.Species, out var species))
            return null;

        // Copies, as the set can color them.
        var markings = new List<Marking>();
        foreach (var marking in profile.Appearance.Markings)
        {
            markings.Add(new Marking(marking));
        }

        var set = MarkingSet.ForProfile(markings, species.MarkingPoints, profile.MismatchedParts, prototypeManager: prototypes);
        set.EnsureSpecies(profile.Species, profile.Appearance.SkinColor, profile.MismatchedParts, prototypeManager: prototypes);
        set.EnsureChassis();
        foreach (var worn in set.Markings.Values)
        {
            if (Find(visor, worn) is { } head)
                return head;
        }

        return null;
    }

    private static ProtoId<WGVisorHeadPrototype>? Find(WGProtogenVisorComponent visor, List<Marking> markings)
    {
        foreach (var marking in markings)
        {
            if (visor.Heads.TryGetValue(marking.MarkingId, out var head))
                return head;
        }

        return null;
    }

    /// <summary>Whether a visor the player made takes the place of a marking.</summary>
    public static bool Replaces(WGProtogenVisorComponent visor, string marking)
    {
        return visor.Art.ContainsKey(marking) || visor.Replaces.Contains(marking);
    }

    /// <summary>How the strings tell a visor from a screen, as their <c>$kind</c>.</summary>
    public static (string, object) Name(WGVisorKind kind)
    {
        return ("kind", kind == WGVisorKind.Screen ? "screen" : "visor");
    }
}

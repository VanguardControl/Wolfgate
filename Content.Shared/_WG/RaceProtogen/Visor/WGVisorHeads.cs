using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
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

    /// <summary>The head among a character's markings.</summary>
    public static ProtoId<WGVisorHeadPrototype>? Find(WGProtogenVisorComponent visor, List<Marking> markings)
    {
        if (visor.Heads.Count == 0)
            return visor.Head;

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

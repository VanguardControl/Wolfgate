using Content.Shared._WG.Ghost;

namespace Content.Client._WG.Ghost;

/// <summary>What narrows the ghost menu: the words in the search box and the filter buttons, which all have to agree.</summary>
public sealed class GhostOrbitFilter
{
    /// <summary>The search in lower case, one word each.</summary>
    public string[] Words = Array.Empty<string>();

    /// <summary>Leaves out the dead and the disconnected.</summary>
    public bool HideGone;

    /// <summary>Faction tags, statuses and places to keep. An empty set keeps everything.</summary>
    public readonly HashSet<string> Factions = new();
    public readonly HashSet<GhostOrbitCategory> Statuses = new();
    public readonly HashSet<string> Places = new();

    public bool Searching => Words.Length > 0;

    /// <summary>How many filter buttons are on.</summary>
    public int Count => Factions.Count + Statuses.Count + Places.Count;

    public bool Narrowed => Searching || HideGone || Count > 0;

    public void SetSearch(string text)
    {
        Words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Turns every filter button off. The search stays.</summary>
    public void ClearButtons()
    {
        HideGone = false;
        ClearPicks();
    }

    /// <summary>Lets go of the picked factions, statuses and places, some of which only an admin's list may have.</summary>
    public void ClearPicks()
    {
        Factions.Clear();
        Statuses.Clear();
        Places.Clear();
    }

    /// <summary>Whether every word of the search is somewhere in the text.</summary>
    public bool Matches(string haystack)
    {
        foreach (var word in Words)
        {
            if (!haystack.Contains(word, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    /// <summary>Whether the filter buttons let a target through. Statuses only ask about people, and leave places alone.</summary>
    public bool Allows(GhostOrbitTarget target, string factionTag, string place)
    {
        if (Factions.Count > 0 && !Factions.Contains(factionTag) || Places.Count > 0 && !Places.Contains(place))
            return false;

        if (GhostOrbitModel.IsPlace(target))
            return true;
        if (!GhostOrbitModel.IsPerson(target))
            return Statuses.Count == 0;

        if (HideGone && (target.Category == GhostOrbitCategory.Dead || target.Disconnected))
            return false;

        // By the status the row shows: a disconnected xenonid is disconnected.
        return Statuses.Count == 0 || Statuses.Contains(target.Disconnected ? GhostOrbitCategory.Disconnected : target.Category);
    }
}

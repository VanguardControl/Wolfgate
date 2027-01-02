using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral;

[Serializable, NetSerializable]
public enum WGWallOfNamesUiKey : byte
{
    Key,
}

/// <summary>How a name came to the Wall: they died, they died and rose Remade, or they answered the Choir's song.</summary>
public enum WGFate : byte
{
    Fell,
    Remade,
    Choir,
}

/// <summary>One name on the Wall: a character, the round they were lost in, how, and how many times they died.</summary>
[Serializable, NetSerializable]
public sealed record WGFallenEntry(string Name, int Round, string Cause, int Deaths, string When, WGFate Fate = WGFate.Fell);

/// <summary>The Wall's window for everybody who reads it: this round's dead.</summary>
[Serializable, NetSerializable]
public sealed class WGWallOfNamesState : BoundUserInterfaceState
{
    public List<WGFallenEntry> ThisRound = new();
}

/// <summary>One page of everyone who has fallen, sent only to whoever asked for it.</summary>
[Serializable, NetSerializable]
public sealed class WGWallOfNamesPage(List<WGFallenEntry> names, int total, int page, int pages) : BoundUserInterfaceMessage
{
    public readonly List<WGFallenEntry> Names = names;
    public readonly int Total = total, Page = page, Pages = pages;
}

/// <summary>Asks for a page of the Wall, optionally narrowed to names containing the query.</summary>
[Serializable, NetSerializable]
public sealed class WGWallOfNamesPageMessage : BoundUserInterfaceMessage
{
    public int Page;
    public string Query = string.Empty;

    public WGWallOfNamesPageMessage(int page, string query)
    {
        Page = page;
        Query = query;
    }
}

using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Blueprints;

/// <summary>The R&D console's window: the Codex tree, relic patterns and the hunt.</summary>
[Serializable, NetSerializable]
public enum WGBlueprintLocatorUiKey : byte
{
    Key,
}

/// <summary>One pattern the console can hunt; Ready means its technology's prerequisites are known.</summary>
[Serializable, NetSerializable]
public sealed record WGBlueprintPatternState(string Id, bool Owned, bool Ready);

/// <summary>Why a price is below its list price.</summary>
[Serializable, NetSerializable, Flags]
public enum WGPriceCut : byte
{
    None = 0,

    /// <summary>The round has run for a while.</summary>
    Round = 1 << 0,

    /// <summary>Other ships and stations have bought it.</summary>
    Buyers = 1 << 1,

    /// <summary>The server's faction has few members online.</summary>
    Crew = 1 << 2,
}

/// <summary>A technology points buy that the server doesn't know: what it costs there now, and how many others have bought it.</summary>
[Serializable, NetSerializable]
public sealed record WGTechnologyPriceState(string Id, int Price, int ListPrice, int Buyers, WGPriceCut Cuts);

/// <summary>The research server's running hunt.</summary>
[Serializable, NetSerializable]
public sealed class WGBlueprintHuntState
{
    /// <summary>
    /// Whether this console may show where the hunt is and whose. If not, only the tier, the patterns and the times are set.
    /// </summary>
    public bool ShowsPlace;

    /// <summary>The site, and its world or that it is in space.</summary>
    public string Site = string.Empty;
    public string World = string.Empty;
    public bool InSpace;

    /// <summary>The middle of the site, on its own map.</summary>
    public Vector2i Position;

    public int Tier;
    public List<string> Patterns = new();
    public int Remaining;

    /// <summary>Who paid for it.</summary>
    public string Payer = string.Empty;

    /// <summary>When the crew has to be at the site; once somebody was, or every shard has left it, when the hunt ends.</summary>
    public TimeSpan Until;
    public bool Arrived;

    /// <summary>Whether every shard has left the site, so nothing there runs out of time.</summary>
    public bool Found;

    /// <summary>The box the shards were hidden in, and the squares of it decoding arrays have ruled out; null until it is known.</summary>
    public Box2i? Area;
    public List<int> RuledOut = new();

    /// <summary>When the sector is told of the find; null when it won't be, or was.</summary>
    public TimeSpan? SignalAt;

    /// <summary>When the sector was told.</summary>
    public TimeSpan? SignalledAt;
}

[Serializable, NetSerializable]
public sealed class WGBlueprintLocatorState : BoundUserInterfaceState
{
    public bool Linked;
    public string? ServerName;
    public List<WGBlueprintPatternState> Patterns = new();
    public int MaxPatterns;

    /// <summary>The fee of each tier at this server, before any cut for a small faction, and the most of it research points may pay.</summary>
    public int[] Fees = Array.Empty<int>();
    public int[] FullFees = Array.Empty<int>();
    public int[] PointsLimits = Array.Empty<int>();

    public WGBlueprintHuntState? Hunt;
    public TimeSpan NextHunt;

    /// <summary>How the last hunt ended, until the next begins.</summary>
    public string? Outcome;

    /// <summary>The linked server's research points, and whether this console may spend them.</summary>
    public int Points;
    public bool PointsUsable;

    /// <summary>What the technologies for sale cost at the linked server.</summary>
    public List<WGTechnologyPriceState> Prices = new();

    /// <summary>The most members the server's faction had online lately; null for a server of no faction.</summary>
    public int? Crew;

    /// <summary>Technologies the linked server knows.</summary>
    public HashSet<string> Known = new();

    /// <summary>Disciplines the linked server covers; the tree shows their technologies.</summary>
    public List<string> Disciplines = new();

    /// <summary>Powered decoding arrays linked to the server.</summary>
    public int Arrays;
}

/// <summary>Starts a hunt for the chosen patterns, all of one tier, on a derelict in space or on a world.</summary>
[Serializable, NetSerializable]
public sealed class WGBlueprintLocateMessage(List<string> patterns, bool inSpace) : BoundUserInterfaceMessage
{
    public readonly List<string> Patterns = patterns;
    public readonly bool InSpace = inSpace;
}

/// <summary>Buys a technology with the server's points. The price is what the window showed; if it has gone up since, nothing is bought.</summary>
[Serializable, NetSerializable]
public sealed class WGBlueprintBuyMessage(string technology, int price) : BoundUserInterfaceMessage
{
    public readonly string Technology = technology;
    public readonly int Price = price;
}

/// <summary>Gives up the running hunt.</summary>
[Serializable, NetSerializable]
public sealed class WGBlueprintAbandonMessage : BoundUserInterfaceMessage;

/// <summary>Why the console refused what somebody asked of it, for their window.</summary>
[Serializable, NetSerializable]
public sealed class WGBlueprintRefusedMessage(string reason) : BoundUserInterfaceMessage
{
    public readonly string Reason = reason;
}

/// <summary>A shard finishes decoding into a Construct.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBlueprintDecodeDoAfterEvent : SimpleDoAfterEvent;

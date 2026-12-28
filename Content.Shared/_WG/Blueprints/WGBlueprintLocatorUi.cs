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

    /// <summary>The fee of each tier, and the most of it research points may pay.</summary>
    public int[] Fees = Array.Empty<int>();
    public int[] PointsLimits = Array.Empty<int>();

    public WGBlueprintHuntState? Hunt;
    public TimeSpan NextHunt;

    /// <summary>How the last hunt ended, until the next begins.</summary>
    public string? Outcome;

    /// <summary>The linked server's research points, and whether this console may spend them.</summary>
    public int Points;
    public bool PointsUsable;

    /// <summary>Technologies the linked server knows.</summary>
    public HashSet<string> Known = new();

    /// <summary>Disciplines the linked server covers; the tree shows their technologies.</summary>
    public List<string> Disciplines = new();

    /// <summary>Powered decoding arrays linked to the server.</summary>
    public int Arrays;
}

/// <summary>Starts a hunt for the chosen patterns, all of one tier.</summary>
[Serializable, NetSerializable]
public sealed class WGBlueprintLocateMessage(List<string> patterns) : BoundUserInterfaceMessage
{
    public readonly List<string> Patterns = patterns;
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

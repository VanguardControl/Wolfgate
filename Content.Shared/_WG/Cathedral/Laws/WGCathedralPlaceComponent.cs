using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>The kinds of place on the Shard, as far as who sings there goes.</summary>
public enum WGCathedralPlace : byte
{
    Fields,
    Road,
    Village,
    Yard,
    Chapel,
    Church,
    Steeple,
    Crypts,

    /// <summary>Where the song doesn't carry.</summary>
    Marsh,
}

/// <summary>On a player who is on the Shard: where they stand, and which part of the song is theirs to sing. Sent only to them.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCathedralPlaceComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [AutoNetworkedField]
    public WGCathedralPlace Place;

    /// <summary>Which chapel, by its road, or which floor of the steeple, from 1.</summary>
    [AutoNetworkedField]
    public int Index;

    /// <summary>The part nobody else sings for them; null for one of the Choir, who lacks nothing.</summary>
    [AutoNetworkedField]
    public WGSongPart? Part;

    /// <summary>The name of the place that is kept for them. Empty once the Font has it, and for whoever belongs here.</summary>
    [AutoNetworkedField]
    public string Kept = string.Empty;
}

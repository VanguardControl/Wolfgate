using Robust.Shared.Network;

namespace Content.Server._WG.Shards;

/// <summary>Says whose body this is, in the file of a zone and after it is loaded. Put on when a zone is saved.</summary>
[RegisterComponent, Access(typeof(WGShardSystem))]
public sealed partial class WGShardSleeperComponent : Component
{
    [DataField]
    public Guid User;
}

/// <summary>Raised on a body that has come back from disk, before time runs again, for what no file carries.</summary>
[ByRefEvent]
public readonly record struct WGShardBodyLoadedEvent;

/// <summary>Raised when a player is back in the body that was on disk with a zone.</summary>
[ByRefEvent]
public readonly record struct WGShardSleeperWokeEvent(NetUserId User, EntityUid Body);
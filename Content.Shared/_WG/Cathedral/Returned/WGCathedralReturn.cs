using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Returned;

/// <summary>What somebody who has died can come back to the Shard as.</summary>
[Serializable, NetSerializable]
public enum WGReturnAs : byte
{
    Pilgrim,
    Choir,
}

/// <summary>Tells a ghost whether the Shard has room for them, and from when.</summary>
[Serializable, NetSerializable]
public sealed class WGCathedralReturnStateEvent(TimeSpan? from, int pilgrims, int choir) : EntityEventArgs
{
    /// <summary>When they may, or null if they may not at all.</summary>
    public readonly TimeSpan? From = from;

    /// <summary>Places that are left as each.</summary>
    public readonly int Pilgrims = pilgrims, Choir = choir;
}

/// <summary>A ghost's wish to come back.</summary>
[Serializable, NetSerializable]
public sealed class WGCathedralReturnRequestEvent(WGReturnAs returnAs) : EntityEventArgs
{
    public readonly WGReturnAs As = returnAs;
}

/// <summary>On a player who came back: while they keep time they stand still on the stroke, as everyone round them does.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGKeepsTimeComponent : Component
{
    /// <summary>Only players have it: nobody else's side may know of it.</summary>
    public override bool SendOnlyToOwner => true;

    [DataField, AutoNetworkedField]
    public bool On = true;

    /// <summary>It is the stroke now.</summary>
    [DataField, AutoNetworkedField]
    public bool Held;

    [DataField, AutoNetworkedField]
    public EntityUid? Action;
}

/// <summary>Keep time, or stop.</summary>
public sealed partial class WGKeepTimeActionEvent : InstantActionEvent;

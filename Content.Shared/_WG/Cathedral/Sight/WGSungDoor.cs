using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Sight;

/// <summary>A wall that is a door to whoever sees the Shard as it is sung.</summary>
[RegisterComponent]
public sealed partial class WGSungDoorComponent : Component
{
    /// <summary>How long it takes to go through.</summary>
    [DataField]
    public TimeSpan Takes = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public sealed partial class WGSungDoorDoAfterEvent : SimpleDoAfterEvent;

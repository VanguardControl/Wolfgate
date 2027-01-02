using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceThaven.Cairn;

/// <summary>Knows how to build a cairn and to sit with one. The recipe is open to whoever has this.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGCairnKeeperComponent : Component
{
    /// <summary>How long a sitting takes.</summary>
    [DataField]
    public TimeSpan SitTime = TimeSpan.FromSeconds(60);

    /// <summary>How long a player waits after one sitting before the next, at whatever cairn.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(30);
}

/// <summary>How high a cairn has grown.</summary>
[Serializable, NetSerializable]
public enum WGCairnHeight : byte
{
    Low,
    Middle,
    High,
}

[Serializable, NetSerializable]
public enum WGCairnVisuals : byte
{
    Height,
}

/// <summary>Raised on a Thaven who has sat with a cairn for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCairnSitDoAfterEvent : DoAfterEvent
{
    /// <summary>The Mood to let go, or 0 to change nothing.</summary>
    [DataField]
    public int MoodId;

    public override DoAfterEvent Clone() => this;
}

using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Rooms;

/// <summary>On somebody who has washed at the Shard's font: for a while nobody knows who they are, their own crew included.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGNamelessComponent : Component
{
    /// <summary>Until when. The server keeps count.</summary>
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Somebody has held their hands in the font for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGFontDoAfterEvent : SimpleDoAfterEvent;

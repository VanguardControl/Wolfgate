using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Strange;

/// <summary>What both sides know a well by.</summary>
public static class WGWell
{
    /// <summary>The container of whoever and whatever is down it.</summary>
    public const string Shaft = "wg-well";
}

/// <summary>Somebody has got over the edge of a well.</summary>
[Serializable, NetSerializable]
public sealed partial class WGWellClimbDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody has put a lid on a well, or taken it off.</summary>
[Serializable, NetSerializable]
public sealed partial class WGWellLidDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody has hauled up whatever was down a well.</summary>
[Serializable, NetSerializable]
public sealed partial class WGWellHaulDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public enum WGWellVisuals : byte
{
    Lid,
}

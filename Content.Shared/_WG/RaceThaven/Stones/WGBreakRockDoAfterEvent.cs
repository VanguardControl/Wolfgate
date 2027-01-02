using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceThaven.Stones;

/// <summary>Raised on a Thaven who has worked a rock loose.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBreakRockDoAfterEvent : SimpleDoAfterEvent;

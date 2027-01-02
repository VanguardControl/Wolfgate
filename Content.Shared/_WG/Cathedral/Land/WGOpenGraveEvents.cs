using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Land;

/// <summary>Somebody has got down into an open grave.</summary>
[Serializable, NetSerializable]
public sealed partial class WGGraveClimbDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody has pulled whoever lies in a grave out of it.</summary>
[Serializable, NetSerializable]
public sealed partial class WGGraveHaulDoAfterEvent : SimpleDoAfterEvent;

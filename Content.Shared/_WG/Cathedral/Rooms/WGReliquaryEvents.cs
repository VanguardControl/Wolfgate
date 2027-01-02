using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Rooms;

/// <summary>A key has been turned in one of the Reliquary's cases.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCaseUnlockDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody has worked the key off the Precentor's belt.</summary>
[Serializable, NetSerializable]
public sealed partial class WGTakeKeyDoAfterEvent : SimpleDoAfterEvent;

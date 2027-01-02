using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Nave;

/// <summary>A body has been lifted out of a pew.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPewLiftDoAfterEvent : SimpleDoAfterEvent;

using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Nave;

/// <summary>A prisoner who sits in a pew has been shaken for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPewShakeDoAfterEvent : SimpleDoAfterEvent;

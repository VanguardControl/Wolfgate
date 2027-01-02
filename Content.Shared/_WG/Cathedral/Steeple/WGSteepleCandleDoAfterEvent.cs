using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Steeple;

/// <summary>One of the steeple's candles is put out or lit by hand.</summary>
[Serializable, NetSerializable]
public sealed partial class WGSteepleCandleDoAfterEvent : SimpleDoAfterEvent;

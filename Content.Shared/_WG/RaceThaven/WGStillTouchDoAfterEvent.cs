using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceThaven;

/// <summary>Raised on a Thaven who has held a patient still for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGStillTouchDoAfterEvent : SimpleDoAfterEvent;

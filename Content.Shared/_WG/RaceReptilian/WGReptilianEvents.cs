using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceReptilian;

/// <summary>A lizard lies in the warmth to soak it up.</summary>
public sealed partial class WGBaskActionEvent : InstantActionEvent;

/// <summary>Raised on a lizard once it is warmed through, or stops basking early.</summary>
[Serializable, NetSerializable]
public sealed partial class WGBaskDoAfterEvent : SimpleDoAfterEvent;

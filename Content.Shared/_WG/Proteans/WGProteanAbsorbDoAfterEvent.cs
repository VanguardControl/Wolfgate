using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>Completes a Protean absorbing an item, or someone feeding it one; raised on the Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanAbsorbDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Completes a Protean giving some of its own mass to another Protean or to a collapsed one's seed; raised on the giver.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanShareDoAfterEvent : SimpleDoAfterEvent;

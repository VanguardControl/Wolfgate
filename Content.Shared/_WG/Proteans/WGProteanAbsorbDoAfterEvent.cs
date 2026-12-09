using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>Completes a Protean absorbing an item, or someone feeding it one; raised on the Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanAbsorbDoAfterEvent : SimpleDoAfterEvent;

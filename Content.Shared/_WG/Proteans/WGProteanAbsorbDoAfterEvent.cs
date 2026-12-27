using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// Completes a Protean absorbing an item, or someone feeding it one; raised on the Protean. Absorbing by itself repeats
/// it, one bite at a time.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanAbsorbDoAfterEvent : DoAfterEvent
{
    /// <summary>Bites taken so far.</summary>
    [DataField]
    public int Bites;

    /// <summary>Mass the last bite fell short by, which the next may take on top.</summary>
    [DataField]
    public float Carry;

    public override DoAfterEvent Clone()
    {
        return new WGProteanAbsorbDoAfterEvent { Bites = Bites, Carry = Carry };
    }
}

/// <summary>Completes someone mopping up nanite slurry; raised on the slurry.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanMopDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Completes a Protean giving some of its own mass to another Protean or to a collapsed one's seed; raised on the giver.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanShareDoAfterEvent : SimpleDoAfterEvent;

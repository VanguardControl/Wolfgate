using System.Numerics;
using Content.Shared.Item;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Afloat;

/// <summary>An item an Esper keeps in the air beside them. It hangs off their body, and anyone who can reach them can take it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicFloatingComponent : Component
{
    /// <summary>Whose thought holds it up.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Psion;

    /// <summary>Which of <see cref="WGPsionicAfloatRules.Spots"/> it hangs at.</summary>
    [DataField, AutoNetworkedField]
    public int Slot;

    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;
}

/// <summary>An Esper who likes what they hold to hang just off their hands. A look and nothing more.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicFloatingHandsComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Colour = WGPsionics.FieldBlue;

    /// <summary>Off while the Esper couldn't keep anything afloat, so the hands close like anyone's.</summary>
    [DataField, AutoNetworkedField]
    public bool On = true;
}

/// <summary>A client asks for the floating hands, or for ordinary ones.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicFloatingHandsEvent(bool on) : EntityEventArgs
{
    public readonly bool On = on;
}

/// <summary>How much an Esper can keep afloat, and where it hangs.</summary>
public static class WGPsionicAfloatRules
{
    public const int MostSlots = 4;

    /// <summary>The power level that brings everyone a second item and a larger one.</summary>
    public const int SecondRank = 4;

    /// <summary>Kinesis second lifts one more from this depth.</summary>
    public const int SecondaryDepth = 2;

    /// <summary>Kinesis at its last depth.</summary>
    public const int Deepest = 4;

    /// <summary>The largest item, from what everyone starts with to what Kinesis ends with.</summary>
    public static readonly ProtoId<ItemSizePrototype>[] Sizes = { "Normal", "Large", "Huge", "Ginormous" };

    /// <summary>Pixels from the middle of the Esper, y down. The spots never turn with them.</summary>
    public static readonly Vector2[] Spots = { new(-23f, -3f), new(22f, -3f), new(-16f, -26f), new(17f, -26f) };

    /// <summary>How many items they keep up. The depths are Kinesis's, as their first discipline and as their second.</summary>
    public static int Slots(int rank, int primary, int secondary)
    {
        var slots = rank >= SecondRank ? 2 : 1;
        if (secondary >= SecondaryDepth)
            slots++;

        return Math.Clamp(Math.Max(slots, primary), 1, MostSlots);
    }

    /// <summary>
    /// The largest item they can keep up. Kinesis is always a size ahead, and at its deepest keeps up whatever a hand can hold.
    /// </summary>
    public static ProtoId<ItemSizePrototype> Largest(int rank, int primary, int secondary)
    {
        return Sizes[(rank >= SecondRank ? 1 : 0) + (primary > 0 || secondary > 0 ? 1 : 0) + (primary >= Deepest ? 1 : 0)];
    }
}

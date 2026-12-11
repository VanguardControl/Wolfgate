using Content.Shared._WG.Modsuits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// What a kept suit costs in the creator: the harness with its Standard plate, and each plate sold for it. Paid once
/// from the character's bank when the profile is saved, like augments, and sold back for the augments' refund share.
/// </summary>
[Prototype("wgKeptSuitShop")]
public sealed partial class WGKeptSuitShopPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The harness a loadout brings in.</summary>
    [DataField]
    public EntProtoId Harness = "WGKeptHarness";

    /// <summary>The plate every kept suit comes with.</summary>
    [DataField]
    public ProtoId<ModPatternPrototype> Standard = "WGPatternStandard";

    /// <summary>The harness with its Standard plate.</summary>
    [DataField(required: true)]
    public int Price;

    /// <summary>Starvation collapses, over every round, that lapse the purchase.</summary>
    [DataField]
    public int NeglectLapse = 3;

    /// <summary>The plates sold for it, in the order the creator lists them.</summary>
    [DataField]
    public List<WGKeptPlateOffer> Plates = new();

    /// <summary>The offer for a plate, if it is sold.</summary>
    public WGKeptPlateOffer? Offer(ProtoId<ModPatternPrototype> pattern)
    {
        foreach (var offer in Plates)
        {
            if (offer.Pattern == pattern)
                return offer;
        }

        return null;
    }
}

/// <summary>A plate sold for the kept suit.</summary>
[DataDefinition]
public sealed partial class WGKeptPlateOffer
{
    [DataField(required: true)]
    public ProtoId<ModPatternPrototype> Pattern;

    [DataField(required: true)]
    public int Price;

    /// <summary>
    /// For a faction plate, who may bring it in, as the creator says it; only that faction's roles list a loadout for
    /// it. Null for a civilian plate, which can be the one it starts in anywhere.
    /// </summary>
    [DataField]
    public LocId? Faction;
}

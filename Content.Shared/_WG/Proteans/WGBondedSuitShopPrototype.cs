using Content.Shared._WG.Modsuits;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// What a bonded suit costs in the creator: the harness with its Standard plate, and each plate sold for it. Paid once
/// from the character's bank when the profile is saved, like augments, and sold back for the augments' refund share.
/// </summary>
[Prototype("wgBondedSuitShop")]
public sealed partial class WGBondedSuitShopPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The harness a loadout brings in.</summary>
    [DataField]
    public EntProtoId Harness = "WGBondedHarness";

    /// <summary>The plate every bonded suit comes with.</summary>
    [DataField]
    public ProtoId<ModPatternPrototype> Standard = "WGPatternStandard";

    /// <summary>The harness with its Standard plate.</summary>
    [DataField(required: true)]
    public int Price;

    /// <summary>Starvations from neglect, over every round, that lapse the purchase.</summary>
    [DataField]
    public int NeglectLapse = 3;

    /// <summary>How long someone other than the buyer must have worn it in a round to keep it at the end.</summary>
    [DataField]
    public TimeSpan ClaimTime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Jobs that can't keep a harness they end the round with: judges, whose roles list no bonded loadout either. It stays
    /// its buyer's.
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> ClaimBarred = new();

    /// <summary>The plates sold for it, in the order the creator lists them.</summary>
    [DataField]
    public List<WGBondedPlateOffer> Plates = new();

    /// <summary>The offer for a plate, if it is sold.</summary>
    public WGBondedPlateOffer? Offer(ProtoId<ModPatternPrototype> pattern)
    {
        foreach (var offer in Plates)
        {
            if (offer.Pattern == pattern)
                return offer;
        }

        return null;
    }
}

/// <summary>A plate sold for the bonded suit.</summary>
[DataDefinition]
public sealed partial class WGBondedPlateOffer
{
    [DataField(required: true)]
    public ProtoId<ModPatternPrototype> Pattern;

    [DataField(required: true)]
    public int Price;

    /// <summary>
    /// For a faction plate, who may bring it in, as the creator says it; only that faction's roles list a loadout for
    /// it. Null for a civilian plate, which can be the one it starts in on a contractor role.
    /// </summary>
    [DataField]
    public LocId? Faction;
}

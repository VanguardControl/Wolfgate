using Content.Server._NF.GameRule;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.SocialServer;

/// <summary>The social server's sector: which places are put round the hub, and what its shipyards and cargo consoles sell.</summary>
[RegisterComponent, Access(typeof(WGSocialRuleSystem))]
public sealed partial class WGSocialRuleComponent : Component
{
    /// <summary>The places to fly to. The one built on the same map as the hub is left out.</summary>
    [DataField]
    public List<ProtoId<PointOfInterestPrototype>> Places = new();

    /// <summary>The only ships sold while the rule runs, whatever console, voucher or trader offers them.</summary>
    [DataField]
    public HashSet<ProtoId<VesselPrototype>> Ships = new();

    /// <summary>Categories of goods no cargo console sells while the rule runs.</summary>
    [DataField]
    public HashSet<string> UnsoldCategories = new();

    /// <summary>Single goods no cargo console sells while the rule runs.</summary>
    [DataField]
    public HashSet<ProtoId<CargoProductPrototype>> UnsoldGoods = new();
}

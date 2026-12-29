using Content.Server._NF.GameRule;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.SocialServer;

/// <summary>The social server's sector: which places are put round the hub, and which ships its shipyards sell.</summary>
[RegisterComponent, Access(typeof(WGSocialRuleSystem))]
public sealed partial class WGSocialRuleComponent : Component
{
    /// <summary>The places to fly to. The one built on the same map as the hub is left out.</summary>
    [DataField]
    public List<ProtoId<PointOfInterestPrototype>> Places = new();

    /// <summary>The only ships sold while the rule runs, whatever console, voucher or trader offers them.</summary>
    [DataField]
    public HashSet<ProtoId<VesselPrototype>> Ships = new();
}

using Content.Shared.Cargo.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.SocialServer;

/// <summary>On a cargo console of the social server. Networked, so the client leaves the same goods off its list.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSocialCargoComponent : Component
{
    /// <summary>What the console doesn't sell.</summary>
    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<CargoProductPrototype>> Unsold = new();
}

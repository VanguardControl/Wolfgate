using Robust.Shared.Utility;

namespace Content.Server._WG.SocialServer;

/// <summary>On the grid of the social server's hub.</summary>
[RegisterComponent, Access(typeof(WGSocialRuleSystem))]
public sealed partial class WGSocialHubComponent : Component
{
    /// <summary>The map file the hub was loaded from.</summary>
    [ViewVariables]
    public ResPath MapPath;
}

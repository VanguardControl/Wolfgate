using Content.Server._WG.SocialServer;

namespace Content.Server._NF.Shipyard.Systems;

public sealed partial class ShipyardSystem
{
    [Dependency] private WGSocialRuleSystem _wgSocial = default!;

    /// <summary>Takes ships the social server doesn't sell off a console's list, so they are neither shown nor sold.</summary>
    private void WgTrimSocialListing(List<string> available, List<string> unavailable)
    {
        available.RemoveAll(vessel => !_wgSocial.Sells(vessel));
        unavailable.RemoveAll(vessel => !_wgSocial.Sells(vessel));
    }
}

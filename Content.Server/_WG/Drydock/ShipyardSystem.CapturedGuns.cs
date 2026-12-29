using Content.Server._WG.Drydock;

namespace Content.Server._NF.Shipyard.Systems;

public sealed partial class ShipyardSystem
{
    [Dependency] private WGCapturedGunSystem _wgCapturedGuns = default!;

    /// <summary>What a shipyard appraises a ship at to buy it: captured guns aboard only up to what the caps on their ships leave.</summary>
    private int WGAppraise(EntityUid ship)
    {
        return WGLessCapturedGuns(ship, (int) _pricing.AppraiseGrid(ship, LacksPreserveOnSaleComp));
    }

    private int WGLessCapturedGuns(EntityUid ship, int appraisal)
    {
        return Math.Max(0, appraisal - _wgCapturedGuns.MountedOverCap(ship));
    }
}

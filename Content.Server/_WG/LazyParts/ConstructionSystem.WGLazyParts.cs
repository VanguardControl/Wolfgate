using Content.Server._WG.LazyParts;
using Content.Server.Construction.Components;

namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    [Dependency] private WGLazyPartsSystem _wgLazyParts = default!;

    /// <summary>Makes a machine's board and stock parts without refreshing its upgrades, which already count them.</summary>
    public void WGMakeParts(EntityUid uid, MachineComponent component)
    {
        CreateBoardAndStockParts(uid, component, wgRefresh: false);
    }
}

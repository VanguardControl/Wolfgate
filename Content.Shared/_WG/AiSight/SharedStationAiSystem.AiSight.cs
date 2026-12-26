using Content.Shared._WG.AiSight;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    [Dependency] private SharedWGAiSightSystem _wgSight = default!;

    /// <summary>
    /// Whether an AI reaches a machine without a camera, because the machine reports to it. Not for a body plugged into a
    /// helm, nor for a machine that asks for a camera. The caller has checked that both are on one grid.
    /// </summary>
    private bool WGReportsIn(EntityUid ai, EntityUid target)
    {
        return HasComp<StationAiHeldComponent>(ai)
            && TryComp(target, out StationAiWhitelistComponent? machine)
            && machine is { Enabled: true, WGNeedsCamera: false }
            && _wgSight.Reports(target);
    }
}

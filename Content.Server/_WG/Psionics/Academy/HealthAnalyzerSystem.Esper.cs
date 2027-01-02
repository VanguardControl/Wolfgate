using Content.Server._WG.Psionics.Academy;
using Content.Shared._WG.Psionics;

namespace Content.Server.Medical;

/// <summary>Gives a scan what the Espers' register says about somebody. An Esper sounding them out by touch reads no records.</summary>
public sealed partial class HealthAnalyzerSystem
{
    [Dependency] private WGEsperRegisterSystem _wgEspers = default!;

    private string? WGScanEsper(EntityUid analyzer, EntityUid target)
    {
        return HasComp<WGPsionComponent>(analyzer) ? null : _wgEspers.Standing(target);
    }
}

using Content.Shared._WG.Liquids;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    /// <summary>
    /// Rubs blood that is still fresh, or water, off whatever a body shows outermost. Dried blood, acid, fuel and any
    /// other coating stays, and so do prints, DNA and bloody soles: this is a look, not a wash.
    /// </summary>
    public bool RubOffFresh(EntityUid target)
    {
        var surface = Surface(target);
        if (XenoAcid(target) || CompOrNull<WGCoatingComponent>(surface)?.IgnitionHeat > 0f)
            return false;

        var mark = SurfaceMark(surface);
        if (mark.Coverage <= 0f || mark.Finish is not (WGFinish.Blood or WGFinish.Water) || mark.WetUntil <= _time.CurTime)
            return false;

        WashStain(target, surface, mark.Coverage);
        return true;
    }
}
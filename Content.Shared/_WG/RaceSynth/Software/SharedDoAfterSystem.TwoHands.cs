using Content.Shared._WG.RaceSynth.Software;

namespace Content.Shared.DoAfter;

public abstract partial class SharedDoAfterSystem
{
    /// <summary>Whether a job goes on though its user has another hand active now.</summary>
    private bool WgKeepsWorking(DoAfter doAfter)
    {
        var ev = new WGDoAfterHandSwapEvent(doAfter);
        RaiseLocalEvent(doAfter.Args.User, ref ev);
        return ev.Keep;
    }
}

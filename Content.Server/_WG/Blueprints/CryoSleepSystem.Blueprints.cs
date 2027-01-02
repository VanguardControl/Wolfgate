using System.Linq;

namespace Content.Server._NF.CryoSleep;

public sealed partial class CryoSleepSystem
{
    /// <summary>Whether somebody sleeps in storage who went in at this pod, and so wakes in it again.</summary>
    public bool WGHoldsSleeper(EntityUid pod)
    {
        return _storedBodies.Values.Any(stored => stored is { } sleeper && sleeper.Cryopod == pod && !TerminatingOrDeleted(sleeper.Body));
    }
}

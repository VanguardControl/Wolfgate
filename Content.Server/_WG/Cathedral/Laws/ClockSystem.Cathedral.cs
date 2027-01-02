using Content.Shared.Clock;

namespace Content.Server.Clock;

public sealed partial class ClockSystem
{
    /// <summary>Stops a clock at a time of the round, or sets it going again.</summary>
    public void WGStop(Entity<ClockComponent> clock, TimeSpan? at)
    {
        if (clock.Comp.StuckTime == at)
            return;

        clock.Comp.StuckTime = at;
        Dirty(clock);
    }
}

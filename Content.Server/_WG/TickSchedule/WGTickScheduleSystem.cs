using Robust.Server.GameObjects;

namespace Content.Server._WG.TickSchedule;

/// <summary>Gives the engine the intervals of <see cref="WGTickSchedule"/>, which count while <c>sys.system_schedule</c> is on.</summary>
public sealed partial class WGTickScheduleSystem : EntitySystem
{
    [Dependency] private TickScheduleSystem _schedule = default!;

    public override void Initialize()
    {
        base.Initialize();
        foreach (var (system, ticks) in WGTickSchedule.Systems)
        {
            _schedule.SetInterval(system, ticks);
        }
    }
}

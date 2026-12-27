using Content.Shared._WG.Proteans;

namespace Content.Server.Temperature.Systems;

public sealed partial class TemperatureSystem
{
    /// <summary>
    /// Whose clothes and body decide how much heat gets through: a worn Protean's host, or the body itself. The
    /// Protean's own clothes count for nothing while it rides.
    /// </summary>
    private EntityUid WgProteanHeatBody(EntityUid uid)
    {
        return TryComp(uid, out WGProteanWornComponent? worn) && !TerminatingOrDeleted(worn.Host) ? worn.Host : uid;
    }
}

using Content.Shared._WG.Cathedral.Laws;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>
/// The timetable's own time. Everyone can be late, stand still, or walk on where a bell should have been, and all of them
/// by as much.
/// </summary>
/// <param name="Late">Seconds of walking that everyone is behind the table, up to a whole turn.</param>
/// <param name="Stopped">How far into the turn everyone has stopped; null while they go on.</param>
/// <param name="NoBell">The last breath that ended without a bell. They walked on through it.</param>
[Serializable, NetSerializable]
public readonly record struct WGTimetableClock(double Late, double? Stopped, long NoBell)
{
    /// <summary>How much slower they walk after a stroke that nobody rang for, until their lines have caught up.</summary>
    private const double Slower = 0.1;

    /// <summary>How far into the turn everyone is at a time, strokes left out.</summary>
    public double Walked(TimeSpan when)
    {
        if (Stopped is { } stopped)
            return stopped;

        const double stroke = WGCathedralBreath.Length - WGCathedralBreath.Stroke;
        var t = WGCathedralBreath.At(when);
        var ahead = (WGCathedralBreath.Count(when) - NoBell) switch
        {
            0 => Math.Max(0, t - WGCathedralBreath.Stroke),
            1 => Math.Max(0, stroke - t * Slower),
            _ => 0,
        };
        return (WGTimetableLine.Walked(when) + ahead + WGTimetableLine.Moving - Late) % WGTimetableLine.Moving;
    }
}

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <inheritdoc cref="ServerDbBase.WGSetRoom"/>
    Task SetRoom(int players, int cap, string? address);

    /// <inheritdoc cref="ServerDbBase.WGLookOver"/>
    Task<WGOtherSide> LookOver();

    /// <inheritdoc cref="ServerDbBase.WGLeaveFor"/>
    Task<bool> LeaveFor(WolfgateCrossing crossing);

    /// <inheritdoc cref="ServerDbBase.WGFindArrival"/>
    Task<WolfgateCrossing?> FindArrival(NetUserId user, CancellationToken cancel = default);

    /// <inheritdoc cref="ServerDbBase.WGArrive"/>
    Task<bool> Arrive(Guid crossing, bool settled);

    /// <inheritdoc cref="ServerDbBase.WGSettle"/>
    Task SettleArrivals(IReadOnlyDictionary<Guid, bool> bodies);

    /// <inheritdoc cref="ServerDbBase.WGInNoFile"/>
    Task<HashSet<Guid>> InNoFile();
}

public sealed partial class ServerDbManager
{
    public Task SetRoom(int players, int cap, string? address)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.WGSetRoom(players, cap, address));
    }

    public Task<WGOtherSide> LookOver()
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.WGLookOver());
    }

    public Task<bool> LeaveFor(WolfgateCrossing crossing) => WGWrite(() => _db.WGLeaveFor(crossing));

    public Task<WolfgateCrossing?> FindArrival(NetUserId user, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.WGFindArrival(user, cancel));
    }

    public Task<bool> Arrive(Guid crossing, bool settled) => WGWrite(() => _db.WGArrive(crossing, settled));

    public Task SettleArrivals(IReadOnlyDictionary<Guid, bool> bodies)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.WGSettle(bodies));
    }

    public Task<HashSet<Guid>> InNoFile()
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.WGInNoFile());
    }
}

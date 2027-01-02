using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>A character's saved psionics, or null when they were never a psion.</summary>
    Task<WolfgatePsion?> GetPsionAsync(int profileId, CancellationToken cancel = default);

    /// <summary>Writes a character's psionics over what was saved. False when the character no longer exists.</summary>
    Task<bool> SavePsionAsync(WolfgatePsion psion, CancellationToken cancel = default);

    /// <summary>Forgets a character's psionics.</summary>
    Task DeletePsionAsync(int profileId, CancellationToken cancel = default);

    /// <summary>Every bond a character has with another.</summary>
    Task<List<WolfgatePsionBond>> GetPsionBondsAsync(int profileId, CancellationToken cancel = default);

    /// <summary>Writes a bond over what was saved. False when either character no longer exists.</summary>
    Task<bool> SavePsionBondAsync(WolfgatePsionBond bond, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<WolfgatePsion?> GetPsionAsync(int profileId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPsionAsync(profileId, cancel));
    }

    public Task<bool> SavePsionAsync(WolfgatePsion psion, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SavePsionAsync(psion, cancel));
    }

    public Task DeletePsionAsync(int profileId, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeletePsionAsync(profileId, cancel));
    }

    public Task<List<WolfgatePsionBond>> GetPsionBondsAsync(int profileId, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetPsionBondsAsync(profileId, cancel));
    }

    public Task<bool> SavePsionBondAsync(WolfgatePsionBond bond, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SavePsionBondAsync(bond, cancel));
    }
}

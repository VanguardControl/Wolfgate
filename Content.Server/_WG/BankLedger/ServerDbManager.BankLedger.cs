using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.BankLedger;

namespace Content.Server.Database;

public partial interface IServerDbManager
{
    /// <summary>Writes bank ledger rows and trims each character written to down to its newest <paramref name="keep"/>.</summary>
    Task AddBankLedgerAsync(IReadOnlyList<WGBankLedgerWrite> rows, int keep, CancellationToken cancel = default);

    /// <summary>The newest bank ledger rows of the character in a player's slot, newest first.</summary>
    Task<List<WolfgateBankLedger>> GetBankLedgerAsync(Guid userId, int slot, int count, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task AddBankLedgerAsync(IReadOnlyList<WGBankLedgerWrite> rows, int keep, CancellationToken cancel = default)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddBankLedgerAsync(rows, keep, cancel));
    }

    public Task<List<WolfgateBankLedger>> GetBankLedgerAsync(Guid userId, int slot, int count, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBankLedgerAsync(userId, slot, count, cancel));
    }
}

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.BankLedger;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    /// <summary>
    /// Writes bank ledger rows in one go, each to the character in its player's slot, then keeps only the newest
    /// <paramref name="keep"/> rows of each character written to. Rows for a slot with no character are dropped.
    /// </summary>
    public async Task AddBankLedgerAsync(IReadOnlyList<WGBankLedgerWrite> rows, int keep, CancellationToken cancel = default)
    {
        if (rows.Count == 0)
            return;

        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var users = rows.Select(r => r.UserId).Distinct().ToList();
        var profiles = await ctx.Profile.AsNoTracking()
            .Where(p => users.Contains(p.Preference.UserId))
            .Select(p => new { p.Preference.UserId, p.Slot, p.Id })
            .ToListAsync(cancel);
        var ids = profiles.ToDictionary(p => (p.UserId, p.Slot), p => p.Id);

        var written = new HashSet<int>();
        foreach (var row in rows)
        {
            if (!ids.TryGetValue((row.UserId, row.Slot), out var profile))
                continue;

            written.Add(profile);
            ctx.WolfgateBankLedger.Add(new WolfgateBankLedger
            {
                ProfileId = profile,
                Time = row.Time,
                Kind = (int) row.Kind,
                Amount = row.Amount,
                BalanceAfter = row.BalanceAfter,
                Note = row.Note.Length > 128 ? row.Note[..128] : row.Note,
            });
        }

        await ctx.SaveChangesAsync(cancel);

        foreach (var profile in written)
        {
            var cutoff = await ctx.WolfgateBankLedger.AsNoTracking()
                .Where(l => l.ProfileId == profile)
                .OrderByDescending(l => l.Time).ThenByDescending(l => l.Id)
                .Skip(keep)
                .Select(l => (int?) l.Id)
                .FirstOrDefaultAsync(cancel);
            if (cutoff is { } oldest)
                await ctx.WolfgateBankLedger.Where(l => l.ProfileId == profile && l.Id <= oldest).ExecuteDeleteAsync(cancel);
        }
    }

    /// <summary>The newest bank ledger rows of the character in a player's slot, newest first.</summary>
    public async Task<List<WolfgateBankLedger>> GetBankLedgerAsync(Guid userId, int slot, int count, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateBankLedger.AsNoTracking()
            .Where(l => l.Profile.Preference.UserId == userId && l.Profile.Slot == slot)
            .OrderByDescending(l => l.Time).ThenByDescending(l => l.Id)
            .Take(count)
            .ToListAsync(cancel);
    }
}

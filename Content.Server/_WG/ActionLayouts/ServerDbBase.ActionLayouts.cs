using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.ActionLayouts;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Saved action bar orders.
public abstract partial class ServerDbBase
{
    public async Task<List<WGStoredActionLayout>> GetActionLayoutsAsync(Guid userId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateActionLayout
            .Where(l => l.PlayerUserId == userId)
            .Select(l => new WGStoredActionLayout(l.LayoutKey, l.Data))
            .ToListAsync(cancel);
    }

    public async Task SaveActionLayoutAsync(Guid userId, string key, string data, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;
        var now = DateTime.UtcNow;

        Task<int> Update()
        {
            return ctx.WolfgateActionLayout
                .Where(l => l.PlayerUserId == userId && l.LayoutKey == key)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(l => l.Data, data)
                    .SetProperty(l => l.Saved, now), cancel);
        }

        if (await Update() > 0)
            return;

        var row = new WolfgateActionLayout { PlayerUserId = userId, LayoutKey = key, Data = data, Saved = now };
        ctx.WolfgateActionLayout.Add(row);
        try
        {
            await ctx.SaveChangesAsync(cancel);
        }
        catch (DbUpdateException)
        {
            // Another server made the row first. If the insert failed for any other reason, there is no row to update.
            ctx.Entry(row).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            if (await Update() == 0)
                throw;
        }
    }

    public async Task DeleteActionLayoutsAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken cancel = default)
    {
        var list = keys.ToList();
        await using var db = await GetDb(cancel);
        await db.DbContext.WolfgateActionLayout
            .Where(l => l.PlayerUserId == userId && list.Contains(l.LayoutKey))
            .ExecuteDeleteAsync(cancel);
    }
}

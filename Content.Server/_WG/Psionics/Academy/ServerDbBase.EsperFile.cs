using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbBase
{
    public async Task<List<WolfgateEsperFile>> GetEsperFilesAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.WolfgateEsperFile.AsNoTracking().ToListAsync(cancel);
    }

    /// <summary>Writes a file over what was saved. False when the character no longer exists.</summary>
    public async Task<bool> SaveEsperFileAsync(WolfgateEsperFile file, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        var ctx = db.DbContext;

        var row = await ctx.WolfgateEsperFile.SingleOrDefaultAsync(f => f.ProfileId == file.ProfileId, cancel);
        if (row == null)
        {
            if (!await ctx.Profile.AnyAsync(p => p.Id == file.ProfileId, cancel))
                return false;

            row = new WolfgateEsperFile { ProfileId = file.ProfileId };
            ctx.WolfgateEsperFile.Add(row);
        }

        ctx.Entry(row).CurrentValues.SetValues(file);
        await ctx.SaveChangesAsync(cancel);
        return true;
    }

    public async Task DeleteEsperFileAsync(int profileId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);
        await db.DbContext.WolfgateEsperFile.Where(f => f.ProfileId == profileId).ExecuteDeleteAsync(cancel);
    }
}

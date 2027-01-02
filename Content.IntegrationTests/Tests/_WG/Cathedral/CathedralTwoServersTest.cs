#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.SideServer;
using Content.Server.Database;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Shard keeps between rounds when two servers have one database.</summary>
[TestFixture]
[TestOf(typeof(ServerDbBase))]
public sealed class CathedralTwoServersTest
{
    /// <summary>Both put their dead on the Wall. What is remembered is the main server's last round, whatever the other one did since.</summary>
    [Test]
    public async Task OnlyTheMainServersRoundsAreRemembered()
    {
        await using var pair = await PoolManager.GetServerClient();
        await using var db = await SideDatabase.Create(pair.Server);
        var (first, second) = (new List<(string Kind, string Value)> { ("broken", "Belfry") }, new List<(string Kind, string Value)> { ("broken", "Cells") });
        await db.Main.SaveCathedralMarksAsync(1, first);
        await db.Side.SaveCathedralMarksAsync(2, second);
        await db.Side.ClearCathedralMarksAsync();
        foreach (var server in new[] { db.Main, db.Side })
        {
            Assert.That(await server.GetCathedralMarksAsync(3, DateTime.UtcNow - TimeSpan.FromDays(1)), Is.EqualTo(first), "The other server's round is taken for the last one.");
        }

        await db.Main.RecordCathedralDeathAsync("Ada Voss", 1, "test");
        await db.Side.RecordCathedralDeathAsync("Ben Ostrander", 2, "test");
        foreach (var server in new[] { db.Main, db.Side })
        {
            Assert.That(await server.GetCathedralLostAsync(3, 10), Is.EqualTo(new[] { "Ada Voss", "Ben Ostrander" }), "The Wall isn't the same on both.");
        }

        // It is written and cleared as ever by the one whose memory it is.
        await db.Main.SaveCathedralMarksAsync(3, second);
        Assert.That(await db.Side.GetCathedralMarksAsync(4, DateTime.UtcNow - TimeSpan.FromDays(1)), Is.EqualTo(second));
        await db.Main.ClearCathedralMarksAsync();
        Assert.That(await db.Main.GetCathedralMarksAsync(4, DateTime.UtcNow - TimeSpan.FromDays(1)), Is.Empty);
        await pair.CleanReturnAsync();
    }
}

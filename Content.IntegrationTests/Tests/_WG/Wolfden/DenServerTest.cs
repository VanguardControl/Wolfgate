#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Homes;
using Content.Server._WG.Wolfden.Server;
using Content.Server.GameTicking;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>A round started with Wolfden's config file and preset.</summary>
[TestFixture]
public sealed class DenServerTest
{
    private const string File = "/ConfigPresets/_WG/Wolfden/wolfden.toml";

    /// <summary>Every setting in the file is one the game has. A wrong name would be ignored without a word.</summary>
    [Test]
    public async Task TheFileNamesRealSettings()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var known = server.CfgMan.GetRegisteredCVars().ToHashSet();
            using var file = server.ResolveDependency<IResourceManager>().ContentFileRead(File);
            var named = server.CfgMan.LoadDefaultsFromTomlStream(file);
            Assert.That(named, Has.Count.GreaterThan(20));
            Assert.That(named.Where(name => !known.Contains(name)), Is.Empty);
            Assert.That(server.CfgMan.GetCVar(WGDenCVars.Enabled), Is.True);
            Assert.That(server.CfgMan.GetCVar(WGShardCVars.Enabled), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Whoever readies up before there is a hub waits for it, and wakes up by its stone. With a home they wake up somewhere in
    /// town.
    /// </summary>
    [Test]
    public async Task PlayersWakeUpInTheHub()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var ents = server.EntMan;
        var ticker = server.System<GameTicker>();
        var den = server.System<WGDenSystem>();
        var shards = server.System<WGShardSystem>();
        await server.WaitPost(() =>
        {
            using var file = server.ResolveDependency<IResourceManager>().ContentFileRead(File);
            server.CfgMan.LoadDefaultsFromTomlStream(file);
            ShardLoadTest.NoLimits(server.CfgMan);
            server.CfgMan.SetCVar(WGShardCVars.PracticeTrips, 0);
            server.CfgMan.SetCVar(WGShardCVars.SliceMs, 50f);
            server.CfgMan.SetCVar(WGDenCVars.HubNumber, 4711);
            server.CfgMan.SetCVar(WGDenCVars.HubForm, "WGHubTentCamp");
            // The test pool sets these itself, which a default can't change. A real server has them as the file says.
            server.CfgMan.SetCVar(CCVars.GameMap, string.Empty);
            server.CfgMan.SetCVar(CCVars.GameLobbyDefaultPreset, "WGWolfden");
        });
        ticker.ToggleReadyAll(true);
        await pair.WaitCommand("forcepreset WGWolfden");
        await pair.RunTicksSync(10);
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo("WGWolfden"));

        EntityUid? Body() => pair.Player!.AttachedEntity is { } at && ents.HasComponent<HumanoidAppearanceComponent>(at) ? at : null;
        for (var i = 0; i < 6000 && Body() == null; i++)
        {
            await pair.RunTicksSync(3);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(den.HubMap, Is.Not.Null);
            Assert.That(Body(), Is.Not.Null, "they have woken up");
            var xform = ents.GetComponent<TransformComponent>(Body()!.Value);
            Assert.That(xform.MapUid, Is.EqualTo(den.HubMap));
            Assert.That(xform.LocalPosition.Length(), Is.LessThan(9), "by the stone");

            // Somebody who has a home is no stranger any more.
            var rule = server.System<WGDenRuleSystem>();
            var user = pair.Player!.UserId;
            Assert.That(server.System<WGDenHomeSystem>().Settle(user), Is.Not.Null);
            var spots = Enumerable.Range(0, 20).Select(_ => rule.WakeSpot(user)!.Value.Position).ToList();
            Assert.That(spots.Count(spot => spot.Length() > 9), Is.GreaterThan(10), "they wake up all over town");
        });

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
            foreach (var shard in shards.Shards.ToList())
            {
                shards.Delete(shard);
            }
        });
        for (var i = 0; i < 6000 && shards.Shards.Count > 0; i++)
        {
            await pair.RunTicksSync(3);
        }

        Assert.That(shards.Shards, Is.Empty);
        await pair.CleanReturnAsync();
    }
}

#nullable enable
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.IntegrationTests.Tests._WG.MentorObserve;
using Content.Server._WG.Srom;
using Content.Server.Ghost;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Srom;
using Content.Shared.Bed.Sleep;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.SSDIndicator;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Srom;

/// <summary>Every way out of the Srom ends in the player's own body, or in a ghost beside it. The Coda has no way in.</summary>
[TestFixture, TestOf(typeof(WGSromSystem))]
public sealed class WGSromLeavingTest
{
    [Test]
    public async Task AskingToGhostOnlyWakes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var (_, player, body) = await Dream(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<SSDIndicatorComponent>(body).IsSSD, Is.False, "the body looks like a player who left");
            Assert.That(server.System<SharedMindSystem>().TryGetMind(body, out var mind, out _), Is.True);
            server.System<GhostSystem>().OnGhostAttempt(mind, true, viaCommand: true);
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(body));
            Assert.That(server.EntMan.HasComponent<SleepingComponent>(body), Is.False);
        });
        await Finish(pair);
    }

    [Test]
    public async Task ADeletedBodyLeavesNobodyInTheDream()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var (_, player, body) = await Dream(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedMindSystem>().TryGetMind(body, out _, out var mind), Is.True);
            server.EntMan.DeleteEntity(body);
            Assert.That(server.EntMan.HasComponent<WGSromAvatarComponent>(mind!.OwnedEntity), Is.False, "the avatar became their body");
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            // The pool's server has no round running, so nobody gets a ghost here.
            Assert.That(server.EntMan.Count<WGSromAvatarComponent>(), Is.Zero);
            Assert.That(player.AttachedEntity, Is.Null);
        });
        await Finish(pair);
    }

    [Test]
    public async Task AnAdminGhostLeavesTheDreamFirst()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var (map, player, body) = await Dream(pair);
        await server.WaitPost(() => server.ResolveDependency<IConsoleHost>().ExecuteCommand($"aghost {player.Name}"));
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.Count<WGSromAvatarComponent>(), Is.Zero);
            Assert.That(server.EntMan.HasComponent<GhostComponent>(player.AttachedEntity), Is.True);
            Assert.That(server.EntMan.GetComponent<TransformComponent>(player.AttachedEntity!.Value).MapID, Is.EqualTo(map));
            Assert.That(server.System<SharedMindSystem>().TryGetMind(body, out _, out _), Is.True, "there is no way back to the body");
        });
        await Finish(pair);
    }

    [Test]
    public async Task ACarriedBodyWakes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var (map, player, body) = await Dream(pair);
        await server.WaitPost(() =>
        {
            var carrier = server.EntMan.Spawn("MobHuman", new MapCoordinates(1, 0, map));
            server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(carrier, default));
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() => Assert.That(player.AttachedEntity, Is.EqualTo(body)));
        await Finish(pair);
    }

    [Test]
    public async Task TheCodaHasNoDreams()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var (_, player, body) = await Dream(pair);
        await server.WaitPost(() => server.EntMan.EnsureComponent<WGDriftComponent>(body).Band = 4);
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(body), "the dream goes on in the Coda");
            server.EntMan.EnsureComponent<WGDriftComponent>(body).Band = 4;
            Assert.That(server.System<WGSromSystem>().Begin(body), Is.False);
            server.EntMan.RemoveComponent<WGDriftComponent>(body);
            Assert.That(server.System<WGSromSystem>().Begin(body), Is.True);
        });
        await Finish(pair);
    }

    /// <summary>One Skrell, alone in the Srom.</summary>
    private static async Task<(MapId Map, ICommonSession Player, EntityUid Body)> Dream(TestPair pair)
    {
        var server = pair.Server;
        var map = await MentorObserveTest.BreathableMap(pair);
        var (player, body) = await MentorObserveTest.Embodied(pair, "Dreamer", map, "RMCMobSkrell");
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGSromCVars.Enabled, true);
            Assert.That(server.System<WGSromSystem>().Begin(body), Is.True);
        });
        await pair.RunTicksSync(5 * server.Timing.TickRate);
        await server.WaitAssertion(() =>
            Assert.That(server.EntMan.HasComponent<WGSromAvatarComponent>(player.AttachedEntity), Is.True, "the dream never began"));
        return (map, player, body);
    }

    private static async Task Finish(TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(WGSromCVars.Enabled, false));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}

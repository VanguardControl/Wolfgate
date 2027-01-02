#nullable enable
using System.Text.Json;
using Content.Client._WG.JoinQueue;
using Content.Shared._WG.JoinQueue;
using Content.Server.GameTicking;
using Content.Server.Symphony;
using Content.Shared.CCVar;
using Robust.Client.State;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using ClientQueue = Content.Client._WG.JoinQueue.JoinQueueManager;
using ServerQueue = Content.Server._WG.JoinQueue.JoinQueueManager;

namespace Content.IntegrationTests.Tests._WG.JoinQueue;

/// <summary>
/// A player who connects to a full server waits in the queue, connected but out of the game, and is let in when a
/// slot opens.
/// </summary>
[TestFixture]
[TestOf(typeof(ServerQueue))]
public sealed class JoinQueueTest
{
    [Test]
    public async Task FullServerQueuesThenAdmits()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var serverQueue = server.ResolveDependency<ServerQueue>();
        var clientQueue = client.ResolveDependency<ClientQueue>();
        var states = client.ResolveDependency<IStateManager>();
        var players = server.ResolveDependency<ISharedPlayerManager>();

        var cap = cfg.GetCVar(CCVars.SoftMaxPlayers);
        var adminsCount = cfg.GetCVar(CCVars.AdminsCountForMaxPlayers);
        var bypass = cfg.GetCVar(CCVars.AdminBypassMaxPlayers);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, 0);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, false);
        });

        var screen = states.CurrentState.GetType();
        client.SetConnectTarget(server);
        await client.WaitPost(() => client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(players.Sessions, Has.Length.EqualTo(1));
            Assert.That(players.Sessions[0].Status, Is.EqualTo(SessionStatus.Connected), "the full server let the player into the game");
            Assert.That(serverQueue.WaitingCount, Is.EqualTo(1));

            // The hub count includes the queue unless the setting is off.
            Assert.That(serverQueue.HiddenFromStatus, Is.Zero);
            cfg.SetCVar(JoinQueueCVars.CountInStatus, false);
            Assert.That(serverQueue.HiddenFromStatus, Is.EqualTo(1));
            cfg.SetCVar(JoinQueueCVars.CountInStatus, true);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(states.CurrentState, Is.TypeOf<JoinQueueState>());
            Assert.That(clientQueue.Last, Is.Not.Null);
            Assert.That(clientQueue.Last!.Position, Is.EqualTo(1));
            Assert.That(clientQueue.Last.Total, Is.EqualTo(1));
            Assert.That(clientQueue.Last.Players, Is.Zero, "a waiting player was counted as playing");
            Assert.That(clientQueue.Last.Cap, Is.Zero);
            // The guess at the wait is JoinQueueLineTest's: a reused server remembers the openings of earlier tests.
        });

        // A slot opens.
        await server.WaitPost(() => cfg.SetCVar(CCVars.SoftMaxPlayers, 30));
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(players.Sessions[0].Status, Is.EqualTo(SessionStatus.InGame), "the open slot did not let the player in");
            Assert.That(serverQueue.WaitingCount, Is.Zero);
        });
        await client.WaitAssertion(() =>
        {
            // The lobby or the game takes the screen from here; the test server has neither.
            Assert.That(clientQueue.Entering, Is.True, "the client was not told its slot opened");
            Assert.That(clientQueue.Last, Is.Null);
        });

        // Nothing on the test server takes the client off the queue screen.
        await client.WaitPost(() => states.RequestStateChange(screen));
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, cap);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, adminsCount);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, bypass);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The panel sees who is waiting and lets them in though the server is still full.</summary>
    [Test]
    public async Task PanelSeesAndLetsIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var states = client.ResolveDependency<IStateManager>();
        var players = server.ResolveDependency<ISharedPlayerManager>();
        var panel = server.System<SymphonyQueueSystem>();

        var cap = cfg.GetCVar(CCVars.SoftMaxPlayers);
        var adminsCount = cfg.GetCVar(CCVars.AdminsCountForMaxPlayers);
        var bypass = cfg.GetCVar(CCVars.AdminBypassMaxPlayers);
        var hold = cfg.GetCVar(JoinQueueCVars.HoldSeconds);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, 0);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, false);

            // Places that earlier tests on this server left behind are dropped when the queue is next asked for room.
            cfg.SetCVar(JoinQueueCVars.HoldSeconds, 0f);
            server.ResolveDependency<ServerQueue>().CanWait(new NetUserId(Guid.NewGuid()));
            cfg.SetCVar(JoinQueueCVars.HoldSeconds, hold);
        });

        var screen = states.CurrentState.GetType();
        client.SetConnectTarget(server);
        await client.WaitPost(() => client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, null!));
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var session = players.Sessions[0];
            // Read the way the panel does, by the names on the wire.
            var json = JsonSerializer.SerializeToNode(panel.Snapshot())!;
            Assert.That(json["enabled"]!.GetValue<bool>(), Is.True);
            Assert.That(json["players"]!.GetValue<int>(), Is.Zero);
            Assert.That(json["cap"]!.GetValue<int>(), Is.Zero);
            Assert.That(json["places"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(json["max_size"]!.GetValue<int>(), Is.EqualTo(cfg.GetCVar(JoinQueueCVars.MaxSize)));
            Assert.That(json["waiting"]!.AsArray(), Has.Count.EqualTo(1));
            var waiting = json["waiting"]![0]!;
            Assert.That(waiting["user_id"]!.GetValue<string>(), Is.EqualTo(session.UserId.UserId.ToString()));
            Assert.That(waiting["name"]!.GetValue<string>(), Is.EqualTo(session.Name));
            Assert.That(waiting["position"]!.GetValue<int>(), Is.EqualTo(1));

            Assert.That(panel.Admit(new NetUserId(Guid.NewGuid()), "tester"), Is.False, "someone who is not waiting was let in");
            Assert.That(panel.Admit(session.UserId, "tester"), Is.True);
            Assert.That(panel.Admit(session.UserId, "tester"), Is.False, "a second click let the player in again");
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(players.Sessions[0].Status, Is.EqualTo(SessionStatus.InGame), "the player was not let in");
            Assert.That(panel.Snapshot().Waiting, Is.Empty);
            Assert.That(panel.Snapshot().Places, Is.Zero);
        });

        await client.WaitPost(() => states.RequestStateChange(screen));
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, cap);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, adminsCount);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, bypass);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A player on the panel's skip list joins a full server, and one already waiting gets in when the list arrives.</summary>
    [Test]
    public async Task SkippersDoNotWait([Values] bool beforeConnecting)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var queue = server.ResolveDependency<ServerQueue>();
        var states = client.ResolveDependency<IStateManager>();
        var players = server.ResolveDependency<ISharedPlayerManager>();

        var cap = cfg.GetCVar(CCVars.SoftMaxPlayers);
        var adminsCount = cfg.GetCVar(CCVars.AdminsCountForMaxPlayers);
        var bypass = cfg.GetCVar(CCVars.AdminBypassMaxPlayers);
        var size = cfg.GetCVar(JoinQueueCVars.MaxSize);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, 0);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, false);
        });

        // The first connection only tells which user the client connects as.
        var screen = states.CurrentState.GetType();
        await Connect();
        NetUserId user = default;
        await server.WaitAssertion(() =>
        {
            user = players.Sessions[0].UserId;
            Assert.That(queue.IsWaiting(user), Is.True);
        });

        if (beforeConnecting)
        {
            await client.WaitPost(() => states.RequestStateChange(screen));
            await pair.Disconnect();
            // No room to wait either, and the place they held must not put them back in line.
            await server.WaitPost(() =>
            {
                cfg.SetCVar(JoinQueueCVars.MaxSize, 0);
                queue.SetSkippers(new[] { user });
            });
            await Connect();
        }
        else
        {
            await server.WaitPost(() => queue.SetSkippers(new[] { user }));
            await pair.RunTicksSync(30);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(players.Sessions, Has.Length.EqualTo(1));
            Assert.That(players.Sessions[0].Status, Is.EqualTo(SessionStatus.InGame), "a player who skips the queue was made to wait");

            // With no room, only a player who still holds a place may wait. Earlier tests on this server may have left places.
            cfg.SetCVar(JoinQueueCVars.MaxSize, 0);
            queue.SetSkippers(Array.Empty<NetUserId>());
            Assert.That(queue.CanWait(user), Is.False, "a player who skipped the queue still holds a place");
        });

        await client.WaitPost(() => states.RequestStateChange(screen));
        await server.WaitPost(() =>
        {
            queue.SetSkippers(Array.Empty<NetUserId>());
            cfg.SetCVar(JoinQueueCVars.MaxSize, size);
            cfg.SetCVar(CCVars.SoftMaxPlayers, cap);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, adminsCount);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, bypass);
        });
        await pair.CleanReturnAsync();

        async Task Connect()
        {
            // By name, since an unnamed client is a new user each time it connects.
            client.SetConnectTarget(server);
            await client.WaitPost(() => client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, "queue_skipper"));
            await pair.RunTicksSync(30);
        }
    }

    /// <summary>A round restart sends everyone to the lobby but the players still waiting in the queue.</summary>
    [Test]
    public async Task RoundRestartLeavesTheQueueAlone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true, DummyTicker = false });
        var server = pair.Server;
        var client = pair.Client;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var serverQueue = server.ResolveDependency<ServerQueue>();
        var players = server.ResolveDependency<ISharedPlayerManager>();
        var ticker = server.System<GameTicker>();

        var cap = cfg.GetCVar(CCVars.SoftMaxPlayers);
        var adminsCount = cfg.GetCVar(CCVars.AdminsCountForMaxPlayers);
        var bypass = cfg.GetCVar(CCVars.AdminBypassMaxPlayers);
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, 0);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, false);
        });

        var screen = client.ResolveDependency<IStateManager>().CurrentState.GetType();
        // Starting the round left the server behind the client.
        await pair.SyncTicks();
        await pair.Connect();
        await pair.RunTicksSync(30);

        await server.WaitPost(() => ticker.RestartRound());
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            var session = players.Sessions[0];
            Assert.That(serverQueue.IsWaiting(session.UserId), Is.True, "the restart took the player out of the queue");
            Assert.That(session.Status, Is.EqualTo(SessionStatus.Connected));
            Assert.That(ticker.PlayerGameStatuses.ContainsKey(session.UserId), Is.False,
                "the restart put a queued player in the lobby, where they could ready up past the cap");
        });

        await client.WaitPost(() => client.ResolveDependency<IStateManager>().RequestStateChange(screen));
        // A queued client gets no game states, so its clock never syncs to the server's and replicated cvars would
        // arrive "late".
        await pair.Disconnect();
        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.SoftMaxPlayers, cap);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, adminsCount);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, bypass);
        });
        await pair.CleanReturnAsync();
    }
}

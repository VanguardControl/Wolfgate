#nullable enable
using System.Text.Json;
using Content.Client._WG.JoinQueue;
using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.SideServer;
using Content.Server._WG.Crossing;
using Content.Server._WG.JoinQueue;
using Content.Server._WG.SideServer;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.Symphony;
using Content.Shared._WG.Crossing;
using Content.Shared._WG.JoinQueue;
using Content.Shared.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;
using ServerQueue = Content.Server._WG.JoinQueue.JoinQueueManager;

namespace Content.IntegrationTests.Tests._WG.JoinQueue;

/// <summary>With every seat in the round taken, a newcomer uses the lobby or watches, and plays once a seat comes free.</summary>
[TestFixture]
[TestOf(typeof(WGSeatSystem))]
public sealed class SeatTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSeatTestRole
  components:
  - type: MindContainer
  - type: GhostRole
  - type: GhostTakeoverAvailable

- type: entity
  id: WGSeatTestRaffleRole
  components:
  - type: MindContainer
  - type: GhostRole
    raffle:
      settings: short
  - type: GhostTakeoverAvailable
";

    /// <summary>No way into the round works without a seat, and every one does once the player has taken theirs.</summary>
    [Test]
    public async Task APlayerWithoutASeatWaitsOrWatches()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var roles = server.System<GhostRoleSystem>();
        var seats = server.System<WGSeatSystem>();
        var queue = server.ResolveDependency<ServerQueue>();
        var mine = client.System<WGSeatClientSystem>();
        var states = client.ResolveDependency<IStateManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var player = pair.Player!;

        await StartWithOneSeat(pair);
        await pair.RunTicksSync(60);
        await client.WaitAssertion(() =>
        {
            Assert.That(mine.State.Status, Is.EqualTo(WGSeatStatus.None), "The player was told of seats while one was free.");
            Assert.That(((LobbyState) states.CurrentState).Lobby!.SeatPanel.Visible, Is.False);
        });

        var other = await server.AddDummySession();
        await Spawn(pair, other);
        await WaitFor(pair, () => seats.IsWaiting(player.UserId), "the player in the lobby to be in line");
        await pair.RunTicksSync(10);
        var command = string.Empty;
        await server.WaitAssertion(() =>
        {
            Assert.That(queue.Seats, Is.EqualTo(1));
            Assert.That(queue.Cap, Is.EqualTo(1 + JoinQueueCVars.WaitingRoom.DefaultValue), "The lobby has no room for those who wait.");
            Assert.That(queue.WaitingForSeats, Is.EqualTo(1));

            command = LateJoinCommand(pair);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(mine.State.Status, Is.EqualTo(WGSeatStatus.Waiting));
            Assert.That(mine.State.Position, Is.EqualTo(1));
            Assert.That(mine.State.Waiting, Is.EqualTo(1));
            Assert.That(mine.State.Seats, Is.EqualTo(1));

            var panel = ((LobbyState) states.CurrentState).Lobby!.SeatPanel;
            Assert.That(panel.Visible, Is.True);
            Assert.That(panel.Accept.Visible, Is.False, "There is a button for a seat that isn't free.");

            client.ConsoleHost.ExecuteCommand(command);
        });
        await pair.RunTicksSync(20);
        await server.WaitAssertion(() => Assert.That(ticker.UserHasJoinedGame(player), Is.False, "The player joined a full round."));

        await client.WaitPost(() => client.ConsoleHost.ExecuteCommand("observe"));
        await WaitFor(pair, () => entMan.HasComponent<GhostComponent>(player.AttachedEntity), "the player to observe");
        var role = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            Assert.That(seats.IsWaiting(player.UserId), Is.True, "Watching the round cost the player their place in line.");
            Assert.That(seats.InPlay, Is.EqualTo(1), "Someone without a body counts as playing.");

            role = entMan.SpawnAtPosition("WGSeatTestRole", entMan.GetComponent<TransformComponent>(player.AttachedEntity!.Value).Coordinates);
            roles.Request(player, entMan.GetComponent<GhostRoleComponent>(role).Identifier);

            // Shared code asks with this before it gives a body, as the larva queue does.
            var wanted = new WGSeatWantedEvent(player);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref wanted);
            Assert.That(wanted.Refused, Is.True);
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => Assert.That(player.AttachedEntity, Is.Not.EqualTo(role), "The player took a ghost role in a full round."));

        await server.RemoveDummySession(other);
        await WaitFor(pair, () => seats.ViewOf(player).Status == WGSeatStatus.Offered, "the free seat to be offered");
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(mine.State.Status, Is.EqualTo(WGSeatStatus.Offered));
            Assert.That(mine.SecondsLeft, Is.InRange(1, (int) JoinQueueCVars.OfferSeconds.DefaultValue));
            var panel = ui.GetActiveUIWidgetOrNull<GhostGui>()!.SeatPanel;
            Assert.That(panel.Visible && panel.Accept.Visible, Is.True, "A ghost has no button for the seat on offer.");
            mine.Ask(WGSeatRequest.Take);
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(seats.ViewOf(player).Status, Is.EqualTo(WGSeatStatus.Seated));
            roles.Request(player, entMan.GetComponent<GhostRoleComponent>(role).Identifier);
        });
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(role));
            Assert.That(seats.Used, Is.EqualTo(1));
            Assert.That(seats.InPlay, Is.EqualTo(1));
        });
        await client.WaitAssertion(() => Assert.That(mine.Matters, Is.False, "A player with a body is told of seats."));

        await Return(pair);
    }

    /// <summary>The panel sees who is in line for a seat, and offers one though all are taken.</summary>
    [Test]
    public async Task ThePanelSeesTheLineAndOffersASeat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var mine = pair.Client.System<WGSeatClientSystem>();
        var seats = server.System<WGSeatSystem>();
        var panel = server.System<SymphonyQueueSystem>();
        var player = pair.Player!;

        await OneSeat(pair);
        await server.WaitAssertion(() => Assert.That(panel.Snapshot().Seats, Is.Null, "There are seats before the round."));
        await server.WaitPost(() => server.System<GameTicker>().StartRound(force: true));
        var other = await server.AddDummySession();
        await Spawn(pair, other);
        await WaitFor(pair, () => seats.IsWaiting(player.UserId), "the player in the lobby to be in line");
        await server.WaitAssertion(() =>
        {
            // Read the way the panel does, by the names on the wire.
            var json = JsonSerializer.SerializeToNode(panel.Snapshot())!;
            Assert.That(json["waiting"]!.AsArray(), Is.Empty, "A player in the lobby is on the queue screen.");
            Assert.That(json["seats"]!["open"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(json["seats"]!["taken"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(json["seats"]!["offered"]!.GetValue<int>(), Is.Zero);
            var waiting = json["seats"]!["waiting"]!.AsArray();
            Assert.That(waiting, Has.Count.EqualTo(1));
            Assert.That(waiting[0]!["user_id"]!.GetValue<string>(), Is.EqualTo(player.UserId.UserId.ToString()));
            Assert.That(waiting[0]!["name"]!.GetValue<string>(), Is.EqualTo(player.Name));
            Assert.That(waiting[0]!["state"]!.GetValue<string>(), Is.EqualTo("waiting"));
            Assert.That(waiting[0]!["position"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(waiting[0]!["offer_seconds"], Is.Null);
            Assert.That(waiting[0]!["watching"]!.GetValue<bool>(), Is.False);

            Assert.That(panel.Admit(other.UserId, "tester"), Is.False, "Someone with a seat was offered one.");
            Assert.That(panel.Admit(player.UserId, "tester"), Is.True);
            Assert.That(panel.Admit(player.UserId, "tester"), Is.False, "A second click offered another seat.");
            var now = panel.Snapshot().Seats!;
            Assert.That(now.Taken, Is.EqualTo(2));
            Assert.That(now.Offered, Is.EqualTo(1));
            Assert.That(now.Waiting[0].State, Is.EqualTo("offered"));
            Assert.That(now.Waiting[0].OfferSeconds, Is.InRange(1, (int) JoinQueueCVars.OfferSeconds.DefaultValue));
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(mine.State.Status, Is.EqualTo(WGSeatStatus.Offered)));

        await Return(pair);
    }

    /// <summary>A ghost's seat goes to someone who waits; back in their body they play on, whether a seat is free or not.</summary>
    [Test]
    public async Task AGhostsSeatGoesToSomeoneWhoWaits()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var seats = server.System<WGSeatSystem>();
        var mine = client.System<WGSeatClientSystem>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var player = pair.Player!;

        await StartWithOneSeat(pair);
        // Three seconds.
        await server.WaitPost(() => server.CfgMan.SetCVar(JoinQueueCVars.SeatEmptyMinutes, 0.05f));
        await Spawn(pair, player);
        var other = await server.AddDummySession();
        await WaitFor(pair, () => seats.IsWaiting(other.UserId), "the second player to be in line");

        var body = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            body = player.AttachedEntity!.Value;
            Assert.That(minds.TryGetMind(player, out var mind, out _), Is.True);
            minds.Visit(mind, entMan.SpawnAtPosition("MobObserver", entMan.GetComponent<TransformComponent>(body).Coordinates));
            Assert.That(seats.ViewOf(player).Status, Is.EqualTo(WGSeatStatus.Seated));
        });
        await WaitFor(pair, () => seats.ViewOf(other).Status == WGSeatStatus.Offered, "the ghost's seat to go to the one who waits");
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            var view = seats.ViewOf(player);
            Assert.That(view.Status, Is.EqualTo(WGSeatStatus.Paused));
            Assert.That(view.Why, Is.EqualTo(WGSeatNews.Ended));
            Assert.That(view.Position, Is.EqualTo(1), "Whoever gives up a seat goes to the front of the line.");
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(mine.State.Status, Is.EqualTo(WGSeatStatus.Paused));
            var panel = ui.GetActiveUIWidgetOrNull<GhostGui>()!.SeatPanel;
            Assert.That(panel.Visible && panel.Accept.Visible, Is.True, "A ghost who lost their seat can't get back in line.");
        });

        await server.WaitPost(() => minds.UnVisit(player));
        await WaitFor(pair, () => seats.ViewOf(player).Status == WGSeatStatus.Seated, "the player to have a seat in their body");
        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(body));
            Assert.That(seats.ViewOf(other).Status, Is.EqualTo(WGSeatStatus.Offered), "An offer was taken back.");
        });

        await Return(pair);
    }

    /// <summary>A player on the panel's skip list joins a full round at once, and has no place in line when their seat ends.</summary>
    [Test]
    public async Task APlayerWhoSkipsTheQueueNeedsNoFreeSeat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var minds = server.System<SharedMindSystem>();
        var seats = server.System<WGSeatSystem>();
        var queue = server.ResolveDependency<ServerQueue>();
        var mine = client.System<WGSeatClientSystem>();
        var player = pair.Player!;

        await StartWithOneSeat(pair);
        // Three seconds.
        await server.WaitPost(() => server.CfgMan.SetCVar(JoinQueueCVars.SeatEmptyMinutes, 0.05f));
        await Spawn(pair, await server.AddDummySession());
        await WaitFor(pair, () => seats.IsWaiting(player.UserId), "the player in the lobby to be in line");

        await server.WaitPost(() => queue.SetSkippers(new[] { player.UserId }));
        await WaitFor(pair, () => !seats.IsWaiting(player.UserId), "a player who never waits to leave the line");
        await pair.RunTicksSync(10);
        var command = string.Empty;
        await server.WaitAssertion(() => command = LateJoinCommand(pair));
        await client.WaitAssertion(() =>
        {
            Assert.That(mine.Matters, Is.False, "A player who never waits is told that the round is full.");
            client.ConsoleHost.ExecuteCommand(command);
        });
        await WaitFor(pair, () => player.AttachedEntity != null, "the player to join a full round");

        var other = await server.AddDummySession();
        await WaitFor(pair, () => seats.IsWaiting(other.UserId), "the third player to be in line");
        await server.WaitAssertion(() =>
        {
            Assert.That(seats.Seats, Is.EqualTo(1));
            Assert.That(seats.Used, Is.EqualTo(2));
            Assert.That(seats.InPlay, Is.EqualTo(2));

            Assert.That(minds.TryGetMind(player, out var mind, out _), Is.True);
            var body = entMan.GetComponent<TransformComponent>(player.AttachedEntity!.Value);
            minds.Visit(mind, entMan.SpawnAtPosition("MobObserver", body.Coordinates));
        });
        await WaitFor(pair, () => seats.ViewOf(player).Status == WGSeatStatus.Out, "the ghost's seat to end");
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => Assert.That(seats.Line, Is.EqualTo(new[] { other.UserId }), "The ghost is in line."));
        await client.WaitAssertion(() => Assert.That(mine.Matters, Is.False, "The ghost is told to get in line."));

        await server.WaitPost(() => queue.SetSkippers(Array.Empty<NetUserId>()));
        await Return(pair);
    }

    /// <summary>A ghost who entered a raffle and then let others go first doesn't win a body the round has no seat for.</summary>
    [Test]
    public async Task AGhostWithoutASeatWinsNoRaffle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var roles = server.System<GhostRoleSystem>();
        var seats = server.System<WGSeatSystem>();
        var queue = server.ResolveDependency<ServerQueue>();
        var mine = client.System<WGSeatClientSystem>();
        var player = pair.Player!;

        await StartWithOneSeat(pair);
        await client.WaitPost(() => client.ConsoleHost.ExecuteCommand("observe"));
        await WaitFor(pair, () => entMan.HasComponent<GhostComponent>(player.AttachedEntity), "the player to observe");
        var role = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            role = entMan.SpawnAtPosition("WGSeatTestRaffleRole", entMan.GetComponent<TransformComponent>(player.AttachedEntity!.Value).Coordinates);
            roles.Request(player, entMan.GetComponent<GhostRoleComponent>(role).Identifier);
            Assert.That(entMan.GetComponent<GhostRoleRaffleComponent>(role).CurrentMembers, Does.Contain(player));
            Assert.That(seats.ViewOf(player).Status, Is.EqualTo(WGSeatStatus.Seated), "Entering a raffle took no seat.");
        });

        var other = await server.AddDummySession();
        await WaitFor(pair, () => seats.IsWaiting(other.UserId), "the second player to be in line");
        await client.WaitPost(() => mine.Ask(WGSeatRequest.Pause));
        await WaitFor(pair, () => seats.ViewOf(other).Status == WGSeatStatus.Offered, "the seat to go to the second player");
        await server.WaitAssertion(() =>
        {
            Assert.That(queue.WaitingForSeats, Is.EqualTo(2), "Someone with an offer, or who lets others go first, left the line.");
#pragma warning disable RA0002
            entMan.GetComponent<GhostRoleRaffleComponent>(role).Countdown = TimeSpan.Zero;
#pragma warning restore RA0002
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<GhostRoleRaffleComponent>(role), Is.False, "Precondition: the raffle is over.");
            Assert.That(player.AttachedEntity, Is.Not.EqualTo(role), "A ghost without a seat won a body.");
            Assert.That(seats.ViewOf(player).Status, Is.EqualTo(WGSeatStatus.Paused), "The raffle made the ghost ready again.");
            Assert.That(seats.Used, Is.EqualTo(1));
        });

        await Return(pair);
    }

    /// <summary>Someone in line who leaves before the next round begins doesn't keep a seat in it from the others.</summary>
    [Test]
    public async Task SomeoneWhoLeftBetweenRoundsKeepsNoSeat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var seats = server.System<WGSeatSystem>();
        var player = pair.Player!;

        await StartWithOneSeat(pair);
        await server.WaitAssertion(() => Assert.That(seats.TryTake(player), Is.True, "Precondition: the seat is free."));
        var other = await server.AddDummySession();
        await WaitFor(pair, () => seats.IsWaiting(other.UserId), "the second player to be in line");

        await server.WaitPost(() => ticker.RestartRound());
        await server.RemoveDummySession(other);
        await server.WaitAssertion(() =>
        {
            ticker.StartRound(force: true);
            Assert.That(seats.TryTake(player), Is.True, "The seat was offered to someone who had left.");
        });

        await Return(pair);
    }

    /// <summary>A round starts with as many of the ready players as there are seats, and the rest are in line for one.</summary>
    [Test]
    public async Task ARoundStartsWithAsManyAsThereAreSeats()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var seats = server.System<WGSeatSystem>();
        var data = server.ResolveDependency<UserDbDataManager>();
        var player = pair.Player!;

        await OneSeat(pair);
        var other = await server.AddDummySession();
        await WaitFor(pair, () => ticker.PlayerGameStatuses.ContainsKey(other.UserId) && data.IsLoadComplete(other), "the second player to reach the lobby");
        await server.WaitPost(() =>
        {
            ticker.ToggleReady(player, true);
            ticker.ToggleReady(other, true);
            ticker.StartRound();
        });
        await WaitFor(pair, () => ticker.UserHasJoinedGame(player), "the first player to spawn");
        await WaitFor(pair, () => seats.IsWaiting(other.UserId), "the second player to be in line");
        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.UserHasJoinedGame(other), Is.False, "The round started with more players than seats.");
            Assert.That(seats.Used, Is.EqualTo(1));
        });

        await Return(pair);
    }

    /// <summary>A server with time to spare opens more seats, and one without closes those nobody has.</summary>
    [Test]
    public async Task SeatsFollowTheLoad()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var cfg = server.CfgMan;
        var seats = server.System<WGSeatSystem>();
        var load = server.System<WGSeatLoadSystem>();
        var queue = server.ResolveDependency<ServerQueue>();
        var player = pair.Player!;

        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGSeatLoadCVars.Most, 3);
            cfg.SetCVar(WGSeatLoadCVars.LimitMs, 100f);
            cfg.SetCVar(WGSeatLoadCVars.GrowthMs, 0f);
            cfg.SetCVar(WGSeatLoadCVars.AMinute, 1000f);
            cfg.SetCVar(WGSeatLoadCVars.AverageSeconds, 1f);
        });
        await StartWithOneSeat(pair);
        await Spawn(pair, player);
        var other = await server.AddDummySession();
        await WaitFor(pair, () => seats.IsWaiting(other.UserId), "the second player to be in line");

        // It only says so until it is turned on.
        await WaitFor(pair, () => load.Plan is { Seats: 3 }, "the server to find room for two more");
        Assert.That(queue.Seats, Is.EqualTo(1));
        Assert.That(seats.IsWaiting(other.UserId), Is.True);
        Assert.That(seats.ReadyInLine, Is.EqualTo(1));

        // Turned on, it doesn't open what it came to at once.
        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGSeatLoadCVars.AMinute, 1f);
            cfg.SetCVar(WGSeatLoadCVars.Enabled, true);
        });
        await WaitFor(pair, () => load.Plan is { Seats: 1 }, "the plan to start from the seats there are");
        Assert.That(queue.Seats, Is.EqualTo(1));

        await server.WaitPost(() => cfg.SetCVar(WGSeatLoadCVars.AMinute, 1000f));
        await WaitFor(pair, () => queue.Seats == 3, "the seats to open");
        await WaitFor(pair, () => seats.ViewOf(other).Status == WGSeatStatus.Offered, "the one who waits to be offered a seat");
        Assert.That(seats.ReadyInLine, Is.Zero, "Someone with an offer still counts as waiting for one.");

        // The soft cap is above everything.
        await server.WaitPost(() => cfg.SetCVar(CCVars.SoftMaxPlayers, 2));
        await WaitFor(pair, () => queue.Seats == 2 && load.Plan is { Seats: 2 }, "the soft player cap to count");

        await server.WaitPost(() => cfg.SetCVar(CCVars.SoftMaxPlayers, CCVars.SoftMaxPlayers.DefaultValue));
        await WaitFor(pair, () => queue.Seats == 3, "the seats to open again");
        await server.WaitPost(() => cfg.SetCVar(WGSeatLoadCVars.LimitMs, 0.0001f));
        await WaitFor(pair, () => queue.Seats == 2, "the seat nobody has to close");
        await server.WaitAssertion(() =>
        {
            Assert.That(seats.ViewOf(other).Status, Is.EqualTo(WGSeatStatus.Offered), "A busy server took an offer back.");
            Assert.That(seats.ViewOf(player).Status, Is.EqualTo(WGSeatStatus.Seated), "A busy server took a seat away.");
            cfg.SetCVar(WGSeatLoadCVars.Enabled, false);
        });
        await WaitFor(pair, () => queue.Seats == 1, "the seats to go by the setting again");

        await Return(pair);
    }

    /// <summary>People on a side server wake in the bodies they left, so its cap is on who is connected.</summary>
    [Test]
    public async Task ASideServerHasNoSeats()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var queue = server.ResolveDependency<ServerQueue>();
        await server.WaitAssertion(() => Assert.That(queue.SeatsOn, Is.True, "Precondition: a server with a lobby has seats."));
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Side))
        {
            var cap = server.CfgMan.GetCVar(CCVars.SoftMaxPlayers);
            await server.WaitAssertion(() =>
            {
                Assert.That(queue.SeatsOn, Is.False);
                Assert.That(queue.Cap, Is.EqualTo(cap), "More people can connect than the cap says.");
            });
            await AssertTold(pair, role, 1, cap, "The main server is told of seats.");
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever comes over from the other server needs a seat, so it is told of those and not of who is connected.</summary>
    [Test]
    public async Task TheOtherServerIsToldOfTheSeats()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        await using (var role = await SideGameTest.InRole.Begin(pair, WGSideRole.Main))
        {
            await StartWithOneSeat(pair);
            await AssertTold(pair, role, 0, 1, "Someone in the lobby counts as taking a seat.");
            await server.WaitAssertion(() => Assert.That(server.System<WGSeatSystem>().TryTake(pair.Player!), Is.True, "Precondition: the seat is free."));
            await AssertTold(pair, role, 1, 1, "The seat that was taken counts as free.");
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Waits until the other server on the database reads these numbers of this one.</summary>
    private static async Task AssertTold(TestPair pair, SideGameTest.InRole role, int players, int cap, string message)
    {
        var crossing = pair.Server.System<WGCrossingSystem>();
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(WGCrossingCVars.Enabled, true));
        var there = default(WGOtherSide);
        for (var i = 0; i < 100 && (there.Players, there.Cap) != (players, cap); i++)
        {
            await pair.Server.WaitPost(crossing.AskNow);
            await pair.RunTicksSync(5);
            await Task.Delay(20);
            await role.AsOther(async () => there = await role.Db.WGLookOver());
        }

        Assert.That((there.Players, there.Cap), Is.EqualTo((players, cap)), message);
    }

    private static async Task OneSeat(TestPair pair)
    {
        // The local test client is an admin, whom the cap counts and holds like anyone else with these.
        var cfg = pair.Server.CfgMan;
        await pair.Server.WaitPost(() =>
        {
            // No place is held for whoever an earlier test left in line.
            cfg.SetCVar(JoinQueueCVars.HoldSeconds, 0f);
            cfg.SetCVar(JoinQueueCVars.Seats, 1);
            cfg.SetCVar(CCVars.AdminsCountForMaxPlayers, true);
            cfg.SetCVar(CCVars.AdminBypassMaxPlayers, false);
        });
    }

    private static async Task StartWithOneSeat(TestPair pair)
    {
        await OneSeat(pair);
        await pair.Server.WaitPost(() => pair.Server.System<GameTicker>().StartRound(force: true));
    }

    /// <summary>What the late join menu sends, for a job on the test map.</summary>
    private static string LateJoinCommand(TestPair pair)
    {
        var entMan = pair.Server.EntMan;
        var jobs = pair.Server.System<StationJobsSystem>();
        var stations = entMan.EntityQueryEnumerator<StationJobsComponent>();
        while (stations.MoveNext(out var station, out _))
        {
            foreach (var job in jobs.GetAvailableJobs(station))
            {
                return $"joingame {job.Id} {entMan.GetNetEntity(station)}";
            }
        }

        Assert.Fail("Precondition: the test map has a job.");
        return string.Empty;
    }

    /// <summary>Spawns a player from the lobby the way staff do, which asks for no seat.</summary>
    private static async Task Spawn(TestPair pair, ICommonSession player)
    {
        var ticker = pair.Server.System<GameTicker>();
        var data = pair.Server.ResolveDependency<UserDbDataManager>();
        await WaitFor(pair, () => ticker.PlayerGameStatuses.ContainsKey(player.UserId) && data.IsLoadComplete(player), "a player to reach the lobby");
        await pair.Server.WaitPost(() => ticker.MakeJoinGame(player, EntityUid.Invalid));
        await WaitFor(pair, () => player.AttachedEntity != null, "a player to spawn");
    }

    private static async Task Return(TestPair pair)
    {
        // Observing takes an admin's rights away.
        var admins = pair.Server.ResolveDependency<IAdminManager>();
        await pair.Server.WaitPost(() =>
        {
            if (!admins.IsAdmin(pair.Player!))
                admins.ReAdmin(pair.Player!);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A player's data is read on another thread, so this waits for real time as well as ticks.</summary>
    private static async Task WaitFor(TestPair pair, Func<bool> done, string what)
    {
        var met = false;
        for (var i = 0; i < 1000 && !met; i++)
        {
            await pair.RunTicksSync(1);
            await Task.Delay(20);
            await pair.Server.WaitPost(() => met = done());
        }

        Assert.That(met, Is.True, $"Timed out waiting for {what}.");
    }
}

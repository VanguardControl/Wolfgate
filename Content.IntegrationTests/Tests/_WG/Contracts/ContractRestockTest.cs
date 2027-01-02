using System.Collections;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundSetup;
using Content.Shared._WG.Contracts;
using Content.Shared.Mind;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Delivery orders of one kind pay in full however often, and open again slowly once a few are filled.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractRestockTest
{
    /// <summary>A tier 1 courier run from Central to Sevastopol for 1,000 thalers, from ContractStandingTest.</summary>
    internal const string Run = "WGTestStandingRun";
    private const int CrewId = 992003;

    /// <summary>Four orders of a kind can be filled in a row, each at full pay. The fifth has to wait, unless restocking is off.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task FifthOrderHasToWait(bool restock)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var (board, mob, sevastopol) = await SetUp(pair);
        var holder = default(WGContractHolder);
        await server.WaitAssertion(() =>
        {
            Assert.That(WGContractCVars.RestockOrders.DefaultValue, Is.EqualTo(4));
            server.CfgMan.SetCVar(WGContractCVars.RestockOrders, restock ? 4 : 0);
            holder = contracts.HolderOf(mob)!.Value;
        });

        for (var i = 0; i < 4; i++)
        {
            WGContract run = default!;
            var owed = 0;
            await server.WaitAssertion(() =>
            {
                run = contracts.PostOffer(Run)!;
                run.Reward = 1000;
                owed = contracts.Owed(holder);
                Assert.That(contracts.Locked(holder, run, mob), Is.Null, $"Order {i + 1} was closed.");
                Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);
                Deliver(pair, run, sevastopol);
            });
            await pair.RunTicksSync(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed));
                Assert.That(contracts.Owed(holder) - owed, Is.GreaterThanOrEqualTo(1000), $"Order {i + 1} didn't pay in full.");
            });
        }

        await server.WaitAssertion(() =>
        {
            var next = contracts.PostOffer(Run)!;
            var locked = contracts.Locked(holder, next, mob);
            Assert.That(locked, restock ? Does.Contain("30 min") : Is.Null);

            // Held with a favour, it is open to whoever spent it, for as long as it is held.
            next.HeldFor = holder;
            next.HeldUntil = server.Timing.CurTime + TimeSpan.FromMinutes(5);
            Assert.That(contracts.Locked(holder, next, mob), Is.Null, "The favour that holds the offer was wasted.");
            next.HeldFor = null;

            // An offer that staff post is open to everyone.
            next.AdminPosted = true;
            Assert.That(contracts.Locked(holder, next, mob), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A crew can fill one more for each member in the round, and what any of them filled before counts for all.</summary>
    [Test]
    public async Task CrewsFillMoreAndShareTheCount()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var contracts = server.System<WGContractSystem>();
        var (_, mob, _) = await SetUp(pair);
        await server.WaitAssertion(() =>
        {
            var lobbies = (IDictionary) typeof(WGRoundSetupSystem)
                .GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.System<WGRoundSetupSystem>())!;
            var filled = (Dictionary<(NetUserId User, string Kind), (double Orders, TimeSpan At)>) typeof(WGContractSystem)
                .GetField("_filled", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(contracts)!;
            var holder = contracts.HolderOf(mob)!.Value;
            var mate = new NetUserId(Guid.NewGuid());
            var body = server.EntMan.SpawnAttachedTo("MobHuman", server.EntMan.GetComponent<TransformComponent>(mob).Coordinates);
            var now = server.Timing.CurTime;
            var offer = contracts.PostOffer(Run)!;
            try
            {
                filled[(mate, Run)] = (4, now);
                Assert.That(contracts.Locked(holder, offer, mob), Is.Null, "Somebody else's orders closed it.");

                lobbies[CrewId] = Crew((holder.User, mob), (mate, null));
                Assert.That(contracts.Locked(holder, offer, mob), Is.Not.Null, "A crewmate's orders didn't count.");

                lobbies[CrewId] = Crew((holder.User, mob), (mate, body));
                Assert.That(contracts.Locked(holder, offer, mob), Is.Null, "A second member in the round added no order.");

                filled[(holder.User, Run)] = (5, now);
                Assert.That(contracts.Locked(holder, offer, mob), Is.Not.Null);
                filled[(holder.User, Run)] = (5, now - TimeSpan.FromMinutes(31));
                Assert.That(contracts.Locked(holder, offer, mob), Is.Null, "No order opened again after half an hour.");
            }
            finally
            {
                lobbies.Remove(CrewId);
                filled.Clear();
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A started crew led by the first member, whose members are in the round in the given bodies; null for one who isn't.</summary>
    private static object Crew(params (NetUserId User, EntityUid? Body)[] members)
    {
        var lobbyType = typeof(WGRoundSetupSystem).GetNestedType("Lobby", BindingFlags.NonPublic)!;
        var memberType = typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!;
        var lobby = Activator.CreateInstance(lobbyType, nonPublic: true)!;
        lobbyType.GetField("Id")!.SetValue(lobby, CrewId);
        lobbyType.GetField("Host")!.SetValue(lobby, members[0].User);
        lobbyType.GetField("Started")!.SetValue(lobby, true);
        var roster = (IDictionary) lobbyType.GetField("Members")!.GetValue(lobby)!;
        foreach (var (user, body) in members)
        {
            var member = Activator.CreateInstance(memberType, nonPublic: true)!;
            memberType.GetField("Spawned")!.SetValue(member, body != null);
            memberType.GetField("Body")!.SetValue(member, body);
            roster[user] = member;
        }

        return lobby;
    }

    /// <summary>A board at Central, Sevastopol to deliver to, and a player with no bank account, whose pay is owed.</summary>
    internal static async Task<(EntityUid Board, EntityUid Mob, EntityUid Sevastopol)> SetUp(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid board = default, mob = default, sevastopol = default;
        await server.WaitPost(() =>
        {
            var central = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier"));
            sevastopol = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol"));
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(central, 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(central, 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Repeater").Owner, mob);
            var contracts = entMan.System<WGContractSystem>();
            _ = contracts.LoadStanding(contracts.HolderOf(mob)!.Value);
        });
        await pair.RunTicksSync(10);
        return (board, mob, sevastopol);
    }

    internal static void Deliver(TestPair pair, WGContract run, EntityUid grid)
    {
        var entMan = pair.Server.EntMan;
        foreach (var parcel in run.Items)
        {
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
            entMan.System<SharedTransformSystem>().SetCoordinates(parcel, new EntityCoordinates(grid, 1.5f, 1.5f));
        }
    }
}

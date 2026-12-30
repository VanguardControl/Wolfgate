using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Drydock;
using Content.Server._WG.RoundAllowance;
using Content.Server._WG.RoundSetup;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.RoundAllowance;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.RoundAllowance;

/// <summary>The round allowance goes by account, and nothing a player does with a crew or a body resets it.</summary>
[TestFixture]
[TestOf(typeof(WGAllowanceSystem))]
public sealed class WGAllowanceTest
{
    private const int CrewId = 992001;
    private const int Limit = 5_000_000;

    private static readonly CVarDef<bool>[] Switches =
    {
        WGAllowanceCVars.CapturedHulls, WGAllowanceCVars.Scions, WGAllowanceCVars.Contracts, WGAllowanceCVars.Bounties,
        WGAllowanceCVars.Fragments,
    };

    /// <summary>By default income is only counted: everything is paid, the PDA shows nothing, and the round's books hold the counts.</summary>
    [Test]
    public async Task CountsWithoutHoldingBack()
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            Assert.That(WGAllowanceCVars.Enforced.DefaultValue, Is.False);
            Assert.That(WGAllowanceCVars.PlayerLimit.DefaultValue, Is.EqualTo(Limit));
            var user = mates[0].User;
            Assert.That(allowance.Charge(WGAllowanceSource.Contract, user, 4_000_000).Paid, Is.EqualTo(4_000_000));
            Assert.That(allowance.Charge(WGAllowanceSource.Scion, user, 4_000_000, lump: true).Paid, Is.EqualTo(4_000_000));
            allowance.AddShipCosts(user, 300_000);
            Assert.That(allowance.Counted(user), Is.EqualTo(8_000_000));
            Assert.That(allowance.View(user), Is.Null, "A limit that holds nothing back was shown.");

            var income = pair.Server.System<WGEconomyDumpSystem>().Report().RoundIncome;
            var account = income.Accounts.Single(entry => entry.UserId == user.UserId);
            Assert.Multiple(() =>
            {
                Assert.That(income.Enforced, Is.False);
                Assert.That(income.OverLimit, Is.EqualTo(1));
                Assert.That(account.Counted, Is.EqualTo(8_000_000));
                Assert.That(account.ShipCosts, Is.EqualTo(300_000));
                Assert.That(account.BySource[nameof(WGAllowanceSource.Contract)], Is.EqualTo(4_000_000));
                Assert.That(account.BySource[nameof(WGAllowanceSource.Scion)], Is.EqualTo(4_000_000));
            });
        }, enforced: false);
    }

    /// <summary>Enforced, an account is paid in full up to its limit and nothing after it.</summary>
    [Test]
    public async Task StopsAtTheLimit()
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            var user = mates[0].User;
            Assert.That(allowance.Charge(WGAllowanceSource.Contract, user, 4_500_000).Paid, Is.EqualTo(4_500_000));
            Assert.That(allowance.View(user), Is.EqualTo(new WGAllowanceView(Limit, 500_000)));
            Assert.That(allowance.Quote(WGAllowanceSource.Bounty, user, 800_000), Is.EqualTo(500_000));
            Assert.That(allowance.Charge(WGAllowanceSource.Bounty, user, 800_000).Paid, Is.EqualTo(500_000));
            Assert.That(allowance.Charge(WGAllowanceSource.Fragment, user, 250_000).Paid, Is.Zero);
            Assert.That(allowance.View(user)!.Left, Is.Zero);
            Assert.That(allowance.Counted(user), Is.EqualTo(5_550_000), "What wasn't paid is still counted.");

            pair.Server.CfgMan.SetCVar(WGAllowanceCVars.PlayerLimit, 0);
            Assert.That(allowance.Quote(WGAllowanceSource.Bounty, user, 800_000), Is.EqualTo(800_000), "0 should set no limit.");
            Assert.That(allowance.View(user), Is.Null);
        });
    }

    /// <summary>Refits and repairs raise the limit up to a maximum, and a refund takes that back.</summary>
    [Test]
    public async Task ShipCostsRaiseTheLimit()
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            var user = mates[0].User;
            allowance.AddShipCosts(user, 1_200_000);
            Assert.That(allowance.Limit(user), Is.EqualTo(Limit + 1_200_000));
            allowance.AddShipCosts(user, -200_000);
            Assert.That(allowance.Quote(WGAllowanceSource.Contract, user, 9_000_000), Is.EqualTo(Limit + 1_000_000));
            allowance.AddShipCosts(user, 7_000_000);
            Assert.That(allowance.Limit(user), Is.EqualTo(Limit + WGAllowanceCVars.ShipCostsMax.DefaultValue));
            Assert.That(allowance.Limit(mates[1].User), Is.EqualTo(Limit), "One player's costs raised another's limit.");

            allowance.AddShipCosts(mates[1].User, -500_000);
            Assert.That(allowance.Limit(mates[1].User), Is.EqualTo(Limit), "A refund lowered the limit.");
        });
    }

    /// <summary>
    /// A lump counts in even parts for each member of the crew, to the last thaler, and pays each part by that member's own
    /// limit. A crew has none: four people have as much room together as apart.
    /// </summary>
    [Test]
    public async Task LumpIsSplitOverTheMembers()
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            var (a, b, c) = (mates[0].User, mates[1].User, mates[2].User);
            lobbies[CrewId] = Crew(CrewId, mates);
            var charge = allowance.Charge(WGAllowanceSource.CapturedHull, a, 500_000, lump: true);
            Assert.Multiple(() =>
            {
                Assert.That(charge.Paid, Is.EqualTo(500_000));
                Assert.That(charge.Shares.Values.Sum(), Is.EqualTo(500_000));
                Assert.That(allowance.Counted(b), Is.EqualTo(166_666));
                Assert.That(allowance.Counted(c), Is.EqualTo(166_666));
                Assert.That(allowance.Counted(a), Is.EqualTo(166_668));
            });

            // Pay for one member counts for them alone.
            allowance.Charge(WGAllowanceSource.Contract, b, 4_833_334);
            Assert.That(allowance.Counted(b), Is.EqualTo(Limit));
            Assert.That(allowance.Counted(c), Is.EqualTo(166_666));

            // The one at their limit has no more part in the pay; the others do.
            Assert.That(allowance.Quote(WGAllowanceSource.Scion, a, 3_000_000, lump: true), Is.EqualTo(2_000_000));
            allowance.Reset();
            Assert.That(allowance.Quote(WGAllowanceSource.Scion, a, 3 * Limit, lump: true), Is.EqualTo(3 * Limit), "The crew was held to less than its members are.");

            // Gone from the crew, by choice or not, everybody keeps their own count.
            allowance.Charge(WGAllowanceSource.Scion, a, 3 * Limit, lump: true);
            lobbies.Remove(CrewId);
            Assert.That(allowance.Quote(WGAllowanceSource.Contract, c, 100_000), Is.Zero, "Leaving the crew reset the count.");
        });
    }

    /// <summary>Every source is on by default, and switched off it pays in full and counts nothing.</summary>
    [TestCase(WGAllowanceSource.CapturedHull, 0)]
    [TestCase(WGAllowanceSource.Scion, 1)]
    [TestCase(WGAllowanceSource.Contract, 2)]
    [TestCase(WGAllowanceSource.Bounty, 3)]
    [TestCase(WGAllowanceSource.Fragment, 4)]
    public async Task SwitchedOffPaysInFull(WGAllowanceSource source, int index)
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            var user = mates[0].User;
            Assert.That(Switches[index].DefaultValue, Is.True);
            Assert.That(allowance.Quote(source, user, 10_000_000), Is.EqualTo(Limit), "On, the source isn't limited.");

            pair.Server.CfgMan.SetCVar(Switches[index], false);
            Assert.That(allowance.Counts(source), Is.False);
            Assert.That(allowance.Charge(source, user, 10_000_000, lump: true).Paid, Is.EqualTo(10_000_000));
            Assert.That(allowance.Counted(user), Is.Zero, "Off, the source was still counted.");

            foreach (var other in Switches)
            {
                pair.Server.CfgMan.SetCVar(other, false);
            }

            Assert.That(allowance.View(user), Is.Null, "With nothing limited there is nothing to show.");
        });
    }

    /// <summary>The dead and the disconnected have no part in a lump and use up nothing; somebody in crit does.</summary>
    [Test]
    public async Task OnlyLivingConnectedMembersShareALump()
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            var gone = new Mate(new NetUserId(Guid.NewGuid()), body);
            lobbies[CrewId] = Crew(CrewId, mates[0], mates[1], mates[2], gone);
            var mobs = pair.Server.System<MobStateSystem>();
            mobs.ChangeMobState(mates[1].Body, MobState.Critical);
            mobs.ChangeMobState(mates[2].Body, MobState.Dead);

            allowance.Charge(WGAllowanceSource.CapturedHull, mates[0].User, 400_000, lump: true);
            Assert.Multiple(() =>
            {
                Assert.That(allowance.Counted(mates[0].User), Is.EqualTo(200_000));
                Assert.That(allowance.Counted(mates[1].User), Is.EqualTo(200_000), "A member in crit had no part.");
                Assert.That(allowance.Counted(mates[2].User), Is.Zero, "A dead member's allowance was used up.");
                Assert.That(allowance.Counted(gone.User), Is.Zero, "A disconnected member's allowance was used up.");
            });
        });
    }

    /// <summary>A member whose first body is gone still counts, by the body their character has now.</summary>
    [Test]
    public async Task AClonedMemberStillCounts()
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var minds = server.System<SharedMindSystem>();
            var clone = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(body).Coordinates);
            var mind = minds.CreateMind(mates[1].User, "Test Clone").Owner;
            minds.TransferTo(mind, clone);
            em.DeleteEntity(mates[1].Body);
            lobbies[CrewId] = Crew(CrewId, mates[0], mates[1] with { Mind = mind });

            allowance.Charge(WGAllowanceSource.CapturedHull, mates[0].User, 400_000, lump: true);
            Assert.That(allowance.Counted(mates[1].User), Is.EqualTo(200_000), "The clone had no part in the lump.");
        });
    }

    /// <summary>An amount quoted on top of another in the same sale is what the two pay less what the first does.</summary>
    [Test]
    public async Task QuotesOnTopOfAnother()
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            Assert.That(allowance.Quote(WGAllowanceSource.CapturedHull, mates[0].User, 500_000, lump: true, already: 4_750_000),
                Is.EqualTo(250_000));
        });
    }

    /// <summary>A Scion or a shard pays the seller what is left of their allowance, and the console shows just that beforehand.</summary>
    [TestCase("WGMonolithScion", 1_000_000)]
    [TestCase("WGMonolithShard", 100_000)]
    public async Task ScionPaysWhatTheConsoleShows(string sold, int limit)
    {
        await Run((pair, allowance, lobbies, mates, body) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            server.CfgMan.SetCVar(WGAllowanceCVars.PlayerLimit, limit);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            var grid = em.GetComponent<TransformComponent>(body).GridUid!.Value;
            var scion = em.SpawnAttachedTo(sold, em.GetComponent<TransformComponent>(body).Coordinates);
            var price = (int) em.System<PricingSystem>().GetPriceWithVendingDiscount(scion, grid);
            Assert.That(price, Is.GreaterThan(limit));

            var shown = new WGPalletAppraisalEvent(new HashSet<EntityUid> { scion }, grid, body, body, 1);
            em.EventBus.RaiseEvent(EventSource.Local, ref shown);
            Assert.That(price - shown.Cut, Is.EqualTo(limit).Within(1));

            var sale = new WGPalletSaleEvent(new HashSet<EntityUid> { scion }, grid, body, body);
            em.EventBus.RaiseEvent(EventSource.Local, ref sale);
            Assert.That(sale.Cut, Is.EqualTo(shown.Cut));
            Assert.That(allowance.Counted(pair.Player!.UserId), Is.EqualTo(price));
            em.DeleteEntity(scion);
        });
    }

    /// <summary>What a drydock takes for a repair is noted for whoever paid, and a refund comes off it.</summary>
    [Test]
    public async Task RepairsAreShipCosts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var drydock = server.System<WGDrydockSystem>();
        var allowance = server.System<WGAllowanceSystem>();
        var user = pair.Player!.UserId;

        await server.WaitAssertion(() =>
        {
            allowance.Reset();
            var (_, console, _) = DrydockTest.LoadDrydock(pair, map.MapId);
            var ship = DrydockTest.CreateDamagedShip(pair, map.MapId);
            var payer = DrydockTest.CreatePayer(pair, map.MapId);
            var comp = em.GetComponent<WGDrydockConsoleComponent>(console);
            drydock.StartJob(console, comp, ship, payer, drydock.BuildRepairItems(ship, comp), 40_000);
            Assert.That(allowance.Accounts[user].ShipCosts, Is.EqualTo(40_000));

            Assert.That(drydock.RefundPayer(em.GetComponent<WGDrydockJobComponent>(console), 15_000), Is.EqualTo(WGDrydockRefund.Paid));
            Assert.That(allowance.Accounts[user].ShipCosts, Is.EqualTo(25_000));
            allowance.Reset();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Runs a test on the game thread with empty counts, no crews, three players in bodies of their own and one body for
    /// anybody else.
    /// </summary>
    private static async Task Run(Action<TestPair, WGAllowanceSystem, IDictionary, Mate[], EntityUid> test, bool enforced = true)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var players = await server.AddDummySessions(3);
        await PoolManager.WaitUntil(server, () => players.All(player => player.Status == SessionStatus.InGame));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var allowance = server.System<WGAllowanceSystem>();
            var lobbies = (IDictionary) typeof(WGRoundSetupSystem)
                .GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.System<WGRoundSetupSystem>())!;
            var mates = players.Select(player => new Mate(player.UserId, server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords))).ToArray();
            var body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            allowance.Reset();
            server.CfgMan.SetCVar(WGAllowanceCVars.Enforced, enforced);
            try
            {
                test(pair, allowance, lobbies, mates, body);
            }
            finally
            {
                lobbies.Remove(CrewId);
                allowance.Reset();
            }
        });
        await pair.CleanReturnAsync();
    }

    private sealed record Mate(NetUserId User, EntityUid Body, EntityUid? Mind = null);

    /// <summary>A started crew whose members are all in the round.</summary>
    private static object Crew(int id, params Mate[] mates)
    {
        var lobbyType = typeof(WGRoundSetupSystem).GetNestedType("Lobby", BindingFlags.NonPublic)!;
        var memberType = typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!;
        var lobby = Activator.CreateInstance(lobbyType, nonPublic: true)!;
        lobbyType.GetField("Id")!.SetValue(lobby, id);
        lobbyType.GetField("Started")!.SetValue(lobby, true);
        var roster = (IDictionary) lobbyType.GetField("Members")!.GetValue(lobby)!;
        foreach (var mate in mates)
        {
            var member = Activator.CreateInstance(memberType, nonPublic: true)!;
            memberType.GetField("Spawned")!.SetValue(member, true);
            memberType.GetField("Body")!.SetValue(member, (EntityUid?) mate.Body);
            memberType.GetField("Mind")!.SetValue(member, mate.Mind);
            roster[mate.User] = member;
        }

        return lobby;
    }
}

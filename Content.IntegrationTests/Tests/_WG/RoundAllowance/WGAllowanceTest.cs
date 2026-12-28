using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.CargoSales;
using Content.Server._WG.RoundAllowance;
using Content.Server._WG.RoundSetup;
using Content.Server.Cargo.Systems;
using Content.Shared._WG.RoundAllowance;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.RoundAllowance;

/// <summary>The round allowance goes by account and crew, and nothing a player does with either resets a count.</summary>
[TestFixture]
[TestOf(typeof(WGAllowanceSystem))]
public sealed class WGAllowanceTest
{
    private const int CrewId = 992001;
    private const int NewCrewId = 992002;

    private static readonly CVarDef<bool>[] Switches =
    {
        WGAllowanceCVars.CapturedHulls, WGAllowanceCVars.Scions, WGAllowanceCVars.Contracts, WGAllowanceCVars.Bounties,
        WGAllowanceCVars.Fragments,
    };

    /// <summary>A lump counts once for the crew and in even parts for each member, to the last thaler.</summary>
    [Test]
    public async Task LumpIsSplitOverTheMembers()
    {
        await Run((pair, allowance, lobbies, bodies) =>
        {
            var (a, b, c) = (User(), User(), User());
            lobbies[CrewId] = Crew(CrewId, bodies, a, b, c);
            var charge = allowance.Charge(WGAllowanceSource.CapturedHull, a, 500_000, lump: true);
            Assert.Multiple(() =>
            {
                Assert.That(charge.Paid, Is.EqualTo(500_000));
                Assert.That(charge.Shares.Values.Sum(), Is.EqualTo(500_000));
                Assert.That(allowance.View(b)!.Player.Counted, Is.EqualTo(166_666));
                Assert.That(allowance.View(c)!.Player.Counted, Is.EqualTo(166_666));
                Assert.That(allowance.View(a)!.Player.Counted, Is.EqualTo(166_668));
                Assert.That(allowance.View(a)!.Crew!.Counted, Is.EqualTo(500_000));
            });

            // Pay for one member counts for them and the crew, not for the others.
            allowance.Charge(WGAllowanceSource.Contract, b, 100_000);
            Assert.That(allowance.View(b)!.Player.Counted, Is.EqualTo(266_666));
            Assert.That(allowance.View(c)!.Player.Counted, Is.EqualTo(166_666));
            Assert.That(allowance.View(c)!.Crew!.Counted, Is.EqualTo(600_000));
        });
    }

    /// <summary>
    /// Leaving, coming back and founding a new crew neither reset a count nor double it, and whoever joins a crew brings
    /// theirs.
    /// </summary>
    [Test]
    public async Task RemakingACrewResetsNothing()
    {
        await Run((pair, allowance, lobbies, bodies) =>
        {
            var (a, b, fresh) = (User(), User(), User());
            lobbies[CrewId] = Crew(CrewId, bodies, a, b);

            // Two million each: full for both accounts, and a million past the crew's three.
            Assert.That(allowance.Charge(WGAllowanceSource.Scion, a, 4_000_000, lump: true).Paid, Is.EqualTo(3_500_000));

            // On their own, a member is at half pay.
            lobbies.Remove(CrewId);
            Assert.That(allowance.View(a)!.Crew, Is.Null);
            Assert.That(allowance.Quote(WGAllowanceSource.Scion, a, 1_000_000, lump: true), Is.EqualTo(500_000), "Leaving the crew reset the account.");

            // The same people in a new crew stand where the old one did.
            lobbies[NewCrewId] = Crew(NewCrewId, bodies, a, b);
            Assert.That(allowance.View(a)!.Crew!.Counted, Is.EqualTo(4_000_000), "A new crew started over.");
            Assert.That(allowance.Quote(WGAllowanceSource.Scion, b, 1_000_000, lump: true), Is.EqualTo(500_000));

            // Back in the old crew, nobody is counted a second time; what they made since is added.
            lobbies.Remove(NewCrewId);
            allowance.Charge(WGAllowanceSource.Contract, a, 300_000);
            lobbies[CrewId] = Crew(CrewId, bodies, a, b);
            Assert.That(allowance.View(a)!.Crew!.Counted, Is.EqualTo(4_300_000));

            // A crew keeps the count of a member who left, and a newcomer without one adds nothing.
            lobbies[CrewId] = Crew(CrewId, bodies, b, fresh);
            Assert.That(allowance.View(fresh)!.Crew!.Counted, Is.EqualTo(4_300_000), "The crew's count fell when a member left.");
            Assert.That(allowance.View(fresh)!.Player.Counted, Is.Zero);
            Assert.That(allowance.Quote(WGAllowanceSource.Contract, fresh, 1_000_000), Is.EqualTo(500_000), "The crew's limit didn't apply to a new member.");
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
        await Run((pair, allowance, lobbies, bodies) =>
        {
            var user = User();
            Assert.That(Switches[index].DefaultValue, Is.True);
            Assert.That(allowance.Quote(source, user, 10_000_000), Is.EqualTo(3_600_000), "On, the source isn't limited.");

            pair.Server.CfgMan.SetCVar(Switches[index], false);
            Assert.That(allowance.Counts(source), Is.False);
            Assert.That(allowance.Charge(source, user, 10_000_000, lump: true).Paid, Is.EqualTo(10_000_000));
            Assert.That(allowance.View(user)!.Player.Counted, Is.Zero, "Off, the source was still counted.");

            foreach (var other in Switches)
            {
                pair.Server.CfgMan.SetCVar(other, false);
            }

            Assert.That(allowance.View(user), Is.Null, "With nothing limited there is nothing to show.");
        });
    }

    /// <summary>A price that wasn't paid out comes off the counts it was put on, in the crew as well.</summary>
    [Test]
    public async Task RefundTakesTheUnpaidPartBack()
    {
        await Run((pair, allowance, lobbies, bodies) =>
        {
            var (a, b) = (User(), User());
            lobbies[CrewId] = Crew(CrewId, bodies, a, b);
            var charge = allowance.Charge(WGAllowanceSource.CapturedHull, a, 400_000, lump: true);
            allowance.Refund(charge, 0.75);
            Assert.That(allowance.View(a)!.Player.Counted, Is.EqualTo(50_000));
            Assert.That(allowance.View(b)!.Crew!.Counted, Is.EqualTo(100_000));
        });
    }

    /// <summary>A crew's step grows with members who played in it, not with one who is away.</summary>
    [Test]
    public async Task OnlyActiveMembersWidenTheCrewsStep()
    {
        await Run((pair, allowance, lobbies, bodies) =>
        {
            var server = pair.Server;
            var player = pair.Player!;
            server.CfgMan.SetCVar(WGAllowanceCVars.ActiveMinutes, 1);
            server.CfgMan.SetCVar(WGAllowanceCVars.CrewStepPerMember, 5_000_000);
            server.PlayerMan.SetAttachedEntity(player, bodies);
            lobbies[CrewId] = Crew(CrewId, bodies, player.UserId);
            Assert.That(allowance.View(player.UserId)!.Crew!.Left, Is.EqualTo(3_000_000), "The crew's step starts at the least.");

            var timeout = server.CfgMan.GetCVar(CCVars.AfkTime);
            var adminTimeout = server.CfgMan.GetCVar(CCVars.AdminAfkTime);
            server.CfgMan.SetCVar(CCVars.AfkTime, -1f);
            server.CfgMan.SetCVar(CCVars.AdminAfkTime, -1f);
            allowance.Sample();
            Assert.That(allowance.View(player.UserId)!.Crew!.Left, Is.EqualTo(3_000_000), "A member who is away widened the step.");

            server.CfgMan.SetCVar(CCVars.AfkTime, 100_000f);
            server.CfgMan.SetCVar(CCVars.AdminAfkTime, 100_000f);
            allowance.Sample();
            Assert.That(allowance.View(player.UserId)!.Crew!.Left, Is.EqualTo(5_000_000));
            server.CfgMan.SetCVar(CCVars.AfkTime, timeout);
            server.CfgMan.SetCVar(CCVars.AdminAfkTime, adminTimeout);
        });
    }

    /// <summary>A Scion pays the seller what is left of their allowance, and the console shows just that beforehand.</summary>
    [Test]
    public async Task ScionPaysWhatTheConsoleShows()
    {
        await Run((pair, allowance, lobbies, bodies) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            server.CfgMan.SetCVar(WGAllowanceCVars.PlayerStep, 1_000_000);
            server.PlayerMan.SetAttachedEntity(pair.Player!, bodies);
            var grid = em.GetComponent<TransformComponent>(bodies).GridUid!.Value;
            var scion = em.SpawnAttachedTo("WGMonolithScion", em.GetComponent<TransformComponent>(bodies).Coordinates);
            var price = (int) em.System<PricingSystem>().GetPriceWithVendingDiscount(scion, grid);
            var curve = new WGAllowanceCurve(1_000_000, 0.5f, 0.1f);
            Assert.That(price, Is.GreaterThan(2_000_000));

            var shown = new WGPalletAppraisalEvent(new HashSet<EntityUid> { scion }, grid, bodies, bodies, 1);
            em.EventBus.RaiseEvent(EventSource.Local, ref shown);
            Assert.That(price - shown.Cut, Is.EqualTo(curve.Total(price)).Within(1));

            var sold = new WGPalletSaleEvent(new HashSet<EntityUid> { scion }, grid, bodies, bodies);
            em.EventBus.RaiseEvent(EventSource.Local, ref sold);
            Assert.That(sold.Cut, Is.EqualTo(shown.Cut));
            Assert.That(allowance.View(pair.Player!.UserId)!.Player.Counted, Is.EqualTo(price));
            em.DeleteEntity(scion);
        });
    }

    /// <summary>Runs a test on the game thread with empty counts, no crews and one body for the crews' members.</summary>
    private static async Task Run(Action<TestPair, WGAllowanceSystem, IDictionary, EntityUid> test)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var allowance = server.System<WGAllowanceSystem>();
            var lobbies = (IDictionary) typeof(WGRoundSetupSystem)
                .GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(server.System<WGRoundSetupSystem>())!;
            var body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            allowance.Reset();
            try
            {
                test(pair, allowance, lobbies, body);
            }
            finally
            {
                lobbies.Remove(CrewId);
                lobbies.Remove(NewCrewId);
                allowance.Reset();
            }
        });
        await pair.CleanReturnAsync();
    }

    private static NetUserId User() => new(Guid.NewGuid());

    /// <summary>A started crew whose members are all in the round.</summary>
    private static object Crew(int id, EntityUid body, params NetUserId[] users)
    {
        var lobbyType = typeof(WGRoundSetupSystem).GetNestedType("Lobby", BindingFlags.NonPublic)!;
        var memberType = typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!;
        var lobby = Activator.CreateInstance(lobbyType, nonPublic: true)!;
        lobbyType.GetField("Id")!.SetValue(lobby, id);
        lobbyType.GetField("Started")!.SetValue(lobby, true);
        var roster = (IDictionary) lobbyType.GetField("Members")!.GetValue(lobby)!;
        foreach (var user in users)
        {
            var member = Activator.CreateInstance(memberType, nonPublic: true)!;
            memberType.GetField("Spawned")!.SetValue(member, true);
            memberType.GetField("Body")!.SetValue(member, (EntityUid?) body);
            roster[user] = member;
        }

        return lobby;
    }
}

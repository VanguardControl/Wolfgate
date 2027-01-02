#nullable enable
using System;
using System.Linq;
using Content.Server._WG.AsfWatch;
using Content.Server.Power.Components;
using Content.Server.Station.Systems;
using Content.Shared._WG.AsfWatch;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using static Content.Shared._WG.AsfWatch.WGWatchOrder;

namespace Content.IntegrationTests.Tests._WG.AsfWatch;

/// <summary>Station ownership, two-ship returns, duplicate messages and handover on the real server.</summary>
[TestFixture, TestOf(typeof(WGWatchSystem))]
public sealed class AsfWatchRegisterTest
{
    private static readonly ProtoId<DepartmentPrototype> Asf = "WGAsf";

    /// <summary>Every ASF role is signed on to the watch, and nobody else is.</summary>
    [Test]
    public async Task EveryAsfRoleCanStandTheWatch()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            foreach (var role in pair.Server.ProtoMan.Index(Asf).Roles)
            {
                Assert.That(WGWatchSystem.Eligible(role), Is.True, $"{role} can't use the watch desk.");
            }

            Assert.That(WGWatchSystem.Eligible("Contractor"), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SplitReturnSurvivesRelief()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var stations = server.System<StationSystem>();
            var config = server.ProtoMan.Index<GameMapPrototype>("WGAsfLantern");
            var first = stations.InitializeNewStation(config.Stations.Values.First(), new[] { map.Grid.Owner }, config.MapName);
            var desk = server.EntMan.SpawnAttachedTo("WGAsfWatchConsole", map.GridCoords);
            Assert.That(stations.GetOwningStation(desk), Is.EqualTo(first));
            var ledger = server.EntMan.GetComponent<WGWatchStationComponent>(first).Book;
            var vale = new WGWatchOfficer(1, "Vale", false);
            var envoy = new WGWatchOfficer(2, "Lark", true);
            var next = new WGWatchOfficer(3, "Dawn", false);
            var now = TimeSpan.FromMinutes(15);
            var actor = vale;
            var present = false;
            WGWatchRequest Request(WGWatchOrder order, int id = 0, int to = 0, string text = "", string names = "") =>
                new() { Revision = ledger.Revision, Order = order, Id = id, To = to, Text = text, Names = names };
            void Do(WGWatchOrder order, int id = 0, int to = 0, string text = "", string names = "") =>
                Assert.That(ledger.Apply(actor, Request(order, id, to, text, names), now, present), Is.Null, order.ToString());
            int Find(string name) => ledger.Active.Values.Single(p => p.Name == name).Id;
            void Count(int n) => Assert.That(ledger.View(actor, present).Outstanding, Is.EqualTo(n));
            Do(TakeWatch);
            Assert.That(ledger.Apply(next, Request(TakeWatch), now, false), Is.Not.Null);
            Do(File, text: "Lamplighter", names: "Kwen, Fen, Nia, Iri");
            Do(File, text: "Porter");
            var lamp = ledger.Trips.Values.Single(s => s.Ship == "Lamplighter").Id;
            var porter = ledger.Trips.Values.Single(s => s.Ship == "Porter").Id;
            var iri = Find("Iri");
            Do(Arrange, iri, porter);
            Assert.That(ledger.Active[iri].Aboard, Is.EqualTo(lamp));
            Count(4);
            var boarding = Request(Board, iri, porter);
            Do(Board, iri, porter);
            var revision = ledger.Revision;
            Assert.That(ledger.Apply(actor, boarding, now, false), Is.Not.Null);
            Assert.That(ledger.Revision, Is.EqualTo(revision));
            Assert.That(ledger.Active[iri].Aboard, Is.EqualTo(porter));
            Assert.That(ledger.View(actor, false, lamp).Current!.Count, Is.EqualTo(3));
            Count(4);
            Do(Missing, Find("Fen"));
            Do(Home, Find("Kwen"));
            Do(Home, Find("Nia"));
            Count(2);
            Assert.That(ledger.Apply(actor, Request(Arrange, Find("Fen"), porter), now, false), Is.Not.Null);
            Do(Sighted, Find("Fen"));
            Do(Home, Find("Fen"));
            Do(Dock, lamp);
            Do(Missing, iri);
            Do(Report, porter, text: "Aft deck");
            Do(Dock, porter);
            Count(1);
            Assert.That(ledger.Apply(actor, Request(Close, porter), now, false), Is.Not.Null);
            server.EntMan.GetComponent<ApcPowerReceiverComponent>(desk).PowerDisabled = true;
            server.EntMan.DeleteEntity(desk);
            var replacement = server.EntMan.SpawnAttachedTo("WGAsfWatchConsole", map.GridCoords);
            Assert.That(stations.GetOwningStation(replacement), Is.EqualTo(first));
            var otherMap = server.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            var other = stations.InitializeNewStation(config.Stations.Values.First(), new[] { otherMap.Owner }, config.MapName);
            var separate = server.EntMan.GetComponent<WGWatchStationComponent>(other).Book;
            Assert.That(separate.Active, Is.Empty);
            Assert.That(separate.Holder, Is.Null);
            Assert.That(server.EntMan.GetComponent<WGWatchStationComponent>(first).Book.Active.Single().Key, Is.EqualTo(iri));
            Do(Close, lamp);
            var stale = Request(Home, iri);
            present = true;
            Assert.That(ledger.Apply(envoy, Request(Offer, next.Id), now, true, next), Is.Null);
            Assert.That(ledger.Holder, Is.EqualTo(vale));
            actor = next;
            Do(Accept);
            Assert.That(ledger.Apply(vale, stale, now, true), Is.Not.Null);
            Assert.That(ledger.Apply(vale, Request(Home, iri), now, true), Is.Not.Null);
            Assert.That(ledger.View(vale, true).Ships, Is.Empty);
            Count(1);
            var relief = ledger.View(next, true);
            Assert.That(relief.People.Single().Missing);
            Assert.That(relief.People.Single().From, Is.EqualTo("Lamplighter"));
            Assert.That(relief.Current!.Report, Does.Contain("Aft deck"));
            Do(Sign, text: "Keep the lamp lit.");
            Assert.That(ledger.Apply(vale, Request(Sign, text: "Late edit"), now, true), Is.Not.Null);
            Assert.That(ledger.Apply(actor, Request(Sign, text: " "), now, true), Is.Not.Null);
            Assert.That(ledger.Apply(actor, Request(Fix, text: "[markup]"), now, true), Is.Not.Null);
            var page = ledger.View(actor, true).Journal;
            Assert.That(page.Last().Author, Is.EqualTo(next.Name));
            Assert.That(page.Last().Detail, Does.Contain("Keep the lamp lit."));
            Assert.That(page.Length, Is.GreaterThan(8));
            Assert.That(ledger.View(vale, true).Journal, Is.Empty);
            Count(1);
            Do(Home, iri);
            Count(0);
            Assert.That(ledger.View(actor, present).AllHome);
            Do(Close, porter);
            Do(File, text: "Porter", names: "Iri");
            Count(1);
            Assert.That(ledger.View(actor, present).AllHome, Is.False);
            Assert.That(Find("Iri"), Is.Not.EqualTo(iri));
            Assert.That(ledger.Apply(actor, Request(Home, iri), now, true), Is.Not.Null);
            Assert.That(ledger.Apply(actor, Request(Add, porter, names: "Iri"), now, true), Is.Not.Null);
            Count(1);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SearchAndOffersAreScoped()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var ledger = new WGWatchBook();
            var envoy = new WGWatchOfficer(8, "Lark", true);
            var crew = new WGWatchOfficer(9, "Vale", false);
            var now = TimeSpan.FromMinutes(1);
            Assert.That(ledger.Apply(crew, new WGWatchRequest { Order = TakeWatch }, now, true), Is.Not.Null);
            Assert.That(ledger.Apply(envoy, new WGWatchRequest { Order = Offer, Id = 9 }, now, true, crew), Is.Null);
            ledger.Maintain(now + TimeSpan.FromSeconds(46), false, false);
            Assert.That(ledger.Offered, Is.Null);
            Assert.That(ledger.Apply(crew, new WGWatchRequest { Order = Accept, Revision = ledger.Revision }, now, true), Is.Not.Null);
            for (var i = 0; i < 15; i++)
            {
                var names = string.Join(",", Enumerable.Range(10 * i, 10).Select(j => $"Crew {j}"));
                Assert.That(ledger.Apply(envoy, new WGWatchRequest
                {
                    Order = File, Text = $"Boat {i}", Names = names, Revision = ledger.Revision,
                }, now, true), Is.Null);
            }
            Assert.That(ledger.View(envoy, true).Outstanding, Is.EqualTo(150));
            Assert.That(ledger.View(envoy, true, page: 2).Ships.Length, Is.EqualTo(1));
            Assert.That(ledger.View(envoy, true, query: "Crew 149").People.Single().Name, Is.EqualTo("Crew 149"));
            Assert.That(ledger.View(crew, true, query: "Crew 149").Outstanding, Is.Zero);
            Assert.That(ledger.View(crew, true).Journal, Is.Empty);
            Assert.That(ledger.Apply(envoy, new WGWatchRequest
            {
                Order = File, Text = "Boat 16", Names = "Fresh, crew 149", Revision = ledger.Revision,
            }, now, true), Is.Not.Null);
            Assert.That(ledger.Active.Count, Is.EqualTo(150));
        });
        await pair.CleanReturnAsync();
    }
}

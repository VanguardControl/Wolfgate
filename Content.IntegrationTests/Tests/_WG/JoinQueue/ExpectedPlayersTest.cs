#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.TradeGoods;
using Content.Server._WG.JoinQueue;
using Content.Server._WG.TradeGoods.Components;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Maps;
using Content.Shared._WG.JoinQueue;
using Content.Shared._WG.TradeGoods;
using Content.Shared.CCVar;
using Robust.Shared.GameObjects;
using ServerQueue = Content.Server._WG.JoinQueue.JoinQueueManager;

namespace Content.IntegrationTests.Tests._WG.JoinQueue;

/// <summary>What is decided before people have spawned counts everyone connected, up to the number of seats.</summary>
[TestFixture]
[TestOf(typeof(ServerQueue))]
public sealed class ExpectedPlayersTest
{
    private const string MapForOne = "ExpectedPlayersTestMapForOne";
    private const string MapForTwo = "ExpectedPlayersTestMapForTwo";

    [TestPrototypes]
    private const string Maps = $@"
- type: gameMap
  id: {MapForOne}
  mapName: {MapForOne}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  maxPlayers: 1
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""

- type: gameMap
  id: {MapForTwo}
  mapName: {MapForTwo}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 2
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""
";

    /// <summary>A map's player limits and the role timers leave out players the round has no seat for.</summary>
    [Test]
    public async Task TheMapAndTheRoleTimersGoByTheSeats()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var cfg = server.CfgMan;
        var queue = server.ResolveDependency<ServerQueue>();
        var maps = server.ResolveDependency<IGameMapManager>();
        await server.AddDummySession();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGSeatSystem>().InPlay, Is.Zero, "Precondition: nobody has spawned.");
            cfg.SetCVar(CCVars.DynamicRolesPlayerThreshold, 1);
            Check(seats: 5, expected: 2);
            Check(seats: 1, expected: 1);
            cfg.SetCVar(CCVars.DynamicRolesEnabled, false);
            maps.ClearSelectedMap();
        });

        await pair.CleanReturnAsync();
        return;

        void Check(int seats, int expected)
        {
            cfg.SetCVar(JoinQueueCVars.Seats, seats);
            Assert.That(queue.ExpectedPlayers, Is.EqualTo(expected), $"Two players are connected and there are {seats} seats.");
            Assert.That(maps.TrySelectMapIfEligible(MapForTwo), Is.EqualTo(expected == 2), $"The map for two players, with {seats} seats.");
            Assert.That(maps.TrySelectMapIfEligible(MapForOne), Is.EqualTo(expected == 1), $"The map for one player, with {seats} seats.");

            // Switching the setting on looks at the number of players again.
            cfg.SetCVar(CCVars.DynamicRolesEnabled, false);
            cfg.SetCVar(CCVars.DynamicRolesEnabled, true);
            Assert.That(cfg.GetCVar(CCVars.GameRoleTimers), Is.EqualTo(expected == 2), $"The role timers, with {seats} seats.");
            Assert.That(cfg.GetCVar(CCVars.GameRoleWhitelist), Is.EqualTo(expected == 2), $"The role whitelists, with {seats} seats.");
        }
    }

    /// <summary>The sector's opening hours run at the pace of everyone who gets to play, though nobody has spawned by then.</summary>
    [Test]
    public async Task TheSectorOpensForThoseWithASeat()
    {
        const string supplies = "TradeGoodSupplies";
        const string fertilizer = "TradeGoodFertilizer";

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var market = server.System<WGTradeMarketSystem>();
        var economy = server.System<WGTradeEconomySystem>();
        var map = await pair.CreateTestMap();
        await server.AddDummySession();

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGSeatSystem>().InPlay, Is.Zero, "Precondition: nobody has spawned.");
            var depot = TradeTestWorld.Grid(entMan, map, new Vector2(0f, 200f), "CargoDepotAlt");
            entMan.EnsureComponent<WGTradeStationComponent>(depot).Id = "CargoDepotAlt";
            var rate = server.ProtoMan.Index<WGTradeIndustryPrototype>("WGTradeIndustryFood").Rate;
            var profile = server.ProtoMan.Index(WGTradeMarketSystem.DefaultProfile);
            var population = (profile.PopulationBase, profile.PopulationStep, profile.PopulationMax);
            try
            {
                // Each player adds the base rate once.
                (profile.PopulationBase, profile.PopulationStep, profile.PopulationMax) = (0, 1f, 10f);
                Assert.That(MadeWith(5, () => economy.Open(0.01f)), Is.EqualTo(rate * 3f).Within(0.1f), "Two players are connected and both get a seat.");
                Assert.That(MadeWith(1, () => economy.Open(0.01f)), Is.EqualTo(rate * 2f).Within(0.1f), "Only one of the two gets a seat.");
                Assert.That(MadeWith(5, () => economy.Tick(0.1f)), Is.EqualTo(rate).Within(0.1f), "Once the sector is open, it goes by who has spawned.");
            }
            finally
            {
                (profile.PopulationBase, profile.PopulationStep, profile.PopulationMax) = population;
                entMan.DeleteEntity(depot);
            }

            // Crates an hour from an industry with all the input it can use.
            float MadeWith(int seats, Action run)
            {
                server.CfgMan.SetCVar(JoinQueueCVars.Seats, seats);
                market.SetVendorStock(depot, supplies, 0);
                market.SetVendorStock(depot, fertilizer, 120);
                run();
                return market.Row(depot, supplies).Made;
            }
        });

        await pair.CleanReturnAsync();
    }
}

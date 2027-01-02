using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Lab;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Whom the lab's sensor floor feels, the cells that burn out in it, and who crosses it after hours.</summary>
[TestFixture]
[TestOf(typeof(WGLivingFloorSystem))]
public sealed class WGLivingFloorTest
{
    /// <summary>The lab's floors that aren't sensors.</summary>
    private static readonly string[] OtherTiles = { "WGEsperLabCeramic", "WGEsperLabService", "WGEsperLabThreshold", "WGEsperLabOldDeck" };

    [Test]
    public async Task ItFeelsEspersAndNobodyElse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        EntityUid strong = default, weak = default, latent = default, plain = default, away = default, desk = default;
        await server.WaitAssertion(() =>
        {
            Lay(server, map);
            strong = Put(server, map, "MobHuman", -3, 0);
            weak = Put(server, map, "MobHuman", 3, 0);
            latent = Put(server, map, "MobHuman", 0, 2);
            plain = Put(server, map, "MobHuman", 0, -2);
            away = Put(server, map, "MobHuman", 9, 0);
            desk = Put(server, map, "WGEsperLabControl", 5, 3);
            psionics.MakePsion(strong, 6, "WGPsionicKinesis", "WGPsionicEcho").Value.Comp.Colour = Color.Red;
            psionics.MakePsion(weak, 1, "WGPsionicKinesis");
            psionics.MakePsion(latent, 0, "WGPsionicKinesis");
            psionics.MakePsion(away, 6, "WGPsionicKinesis", "WGPsionicEcho");
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(plain), Is.False, "It lit under an ordinary person.");
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(latent), Is.False, "It gave a latent away.");
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(away), Is.False, "It reached past its own tiles.");
            Assert.That(server.EntMan.TryGetComponent<WGFloorPresenceComponent>(strong, out var one));
            Assert.That(server.EntMan.TryGetComponent<WGFloorPresenceComponent>(weak, out var two));
            Assert.That(one!.Strength, Is.EqualTo(two!.Strength), "The pool gave a rank away.");
            Assert.That(one.Colour.R, Is.GreaterThan(one.Colour.G), "It isn't their own colour.");

            server.System<WGEsperLabControlSystem>().SetFloor((desk, server.EntMan.GetComponent<WGEsperLabControlComponent>(desk)), false);
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(strong), Is.False, "The console couldn't turn it off.");
            server.System<WGEsperLabControlSystem>().SetFloor((desk, server.EntMan.GetComponent<WGEsperLabControlComponent>(desk)), true);
            server.System<SharedTransformSystem>().SetCoordinates(strong, Tile(map, 9, 1));
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(strong), Is.False, "They carried it off the floor.");
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(weak), "It didn't come back on.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EverybodyWhoHasAwakenedLightsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var faint = new List<(string Why, EntityUid Person)>();
        EntityUid unchosen = default, latent = default, augmented = default;
        await server.WaitAssertion(() =>
        {
            Lay(server, map);
            unchosen = Put(server, map, "MobHuman", -3, 0);
            psionics.MakePsion(unchosen, 2);
            psionics.SetDisciplines((unchosen, server.EntMan.GetComponent<WGPsionComponent>(unchosen)), null, null);
            latent = Put(server, map, "MobHuman", -3, 3);
            psionics.MakePsion(latent, 0, "WGPsionicKinesis");
            faint.Add(("burnt out", Esper(0, 0)));
            faint.Add(("Stilled", Esper(3, 0)));
            augmented = Esper(3, 3);
            var leg = new WGApplyAugmentsEvent(HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice> { [WGAugmentSlot.LeftLeg] = new("WGAugmentSpeedLeftLeg", null) }));
            server.EntMan.EventBus.RaiseLocalEvent(augmented, ref leg);
            psionics.SetBurn((faint[0].Person, server.EntMan.GetComponent<WGPsionComponent>(faint[0].Person)), int.MaxValue);
            server.EntMan.GetComponent<WGPsionComponent>(faint[1].Person).StilledUntil = server.Timing.CurTime + TimeSpan.FromMinutes(1);
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(latent), Is.False, "It gave a latent away.");
            Assert.That(server.EntMan.GetComponent<WGFloorPresenceComponent>(unchosen).Strength, Is.EqualTo(1f), "It missed one with no path.");
            Assert.That(server.EntMan.GetComponent<WGPsionComponent>(augmented).Chrome, "The leg isn't on.");
            Assert.That(server.EntMan.GetComponent<WGFloorPresenceComponent>(augmented).Strength, Is.EqualTo(1f), "It went faint under dormant augments.");
            foreach (var (why, person) in faint)
            {
                Assert.That(server.EntMan.TryGetComponent<WGFloorPresenceComponent>(person, out var presence), $"It went dark under one who is {why}.");
                Assert.That(presence!.Strength, Is.EqualTo(WGLivingFloor.Faint), why);
            }
        });
        await pair.CleanReturnAsync();
        return;

        EntityUid Esper(int x, int y)
        {
            var uid = Put(server, map, "MobHuman", x, y);
            psionics.MakePsion(uid, 1, "WGPsionicKinesis");
            return uid;
        }
    }

    [Test]
    public async Task OnlyTheHexagonTilesFeelAnybody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var plain = new List<(string Tile, EntityUid Person)>();
        EntityUid esper = default;
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            foreach (var kind in prototypes.EnumeratePrototypes<WGLivingTilePrototype>())
            {
                Assert.That(tiles.TryGetDefinition(kind.ID, out _), $"{kind.ID} is not a tile.");
                foreach (var state in kind.States)
                {
                    Assert.That(server.ResolveDependency<IResourceManager>()
                        .ContentFileExists($"/Textures/_WG/Psionics/Lab/Floor/response.rsi/{state}.png"), $"{kind.ID} has no {state}.");
                }
            }

            foreach (var tile in OtherTiles)
            {
                var x = (plain.Count + 1) * 6;
                Set(server, map, x, tile);
                plain.Add((tile, Esper(x)));
            }

            Set(server, map, 0, WGLivingFloor.Tile);
            esper = Esper(0);
        });
        await pair.RunTicksSync(server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(esper), "The sensor floor stayed dark.");
            foreach (var (tile, person) in plain)
                Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(person), Is.False, $"{tile} lit up.");
        });
        await pair.CleanReturnAsync();
        return;

        EntityUid Esper(int x)
        {
            var uid = Put(server, map, "MobHuman", x, 0);
            server.System<WGPsionicsSystem>().MakePsion(uid, 1, "WGPsionicKinesis");
            return uid;
        }
    }

    [Test]
    public async Task TheClientLightsTheHexagonsAndLeavesTheRestOfTheLabDark()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid walker = default;
        await server.WaitAssertion(() =>
        {
            Lay(server, map);
            // The room's other tiles lie right beside the sensors, where the pool would reach them if it could.
            for (var i = 0; i < OtherTiles.Length; i++)
                Set(server, map, -5 - i, OtherTiles[i]);
            walker = Put(server, map, "MobHuman", -4, 0);
            server.PlayerMan.SetAttachedEntity(pair.Player!, walker);
            server.System<WGPsionicsSystem>().MakePsion(walker, 1, "WGPsionicHush");
        });

        var grid = server.EntMan.GetNetEntity(map.Grid.Owner);
        var light = client.System<Content.Client._WG.Psionics.Lab.WGLivingFloorSystem>();
        for (var x = -4; x >= -5; x--)
        {
            await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(walker, Tile(map, x, 0)));
            await pair.RunTicksSync(server.Timing.TickRate);
            await client.WaitAssertion(() =>
            {
                light.FrameUpdate(0.2f);
                var here = client.EntMan.GetEntity(grid);
                Assert.That(light.Cells.TryGetValue((here, new Vector2i(-4, 0)), out var cell) && cell.Level > 0f, "The sensors stayed dark.");
                Assert.That(light.Cells.Keys.Where(k => k.At.X < -4), Is.Empty, "Light leaked onto the rest of the lab.");
            });
        }

        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(walker, Tile(map, -10, 0)));
        await pair.RunTicksSync(server.Timing.TickRate);
        await client.WaitAssertion(() =>
        {
            light.FrameUpdate(WGLivingFloor.Afterglow + 1f);
            Assert.That(light.Cells, Is.Empty, "The light followed the Esper off the sensors.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABlackoutBurnsTheCellAndGoldMendsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var floor = server.System<WGLivingFloorSystem>();
        EntityUid esper = default, mender = default;
        await server.WaitAssertion(() =>
        {
            Lay(server, map);
            esper = Put(server, map, "MobHuman", 0, 0);
            mender = Put(server, map, "MobHuman", 1, 0);
            var psionics = server.System<WGPsionicsSystem>();
            var psion = psionics.MakePsion(esper, 6, "WGPsionicHush").Value;
            psionics.SetHolds(psion, 0);
            psion.Comp.OverdrawArmed = true;
            Assert.That(psionics.TryCast(psion, "WGPsionicStillwater", null, Tile(map, 1, 0)), "The borrowed cast failed.");
            var cell = floor.CellAt(Grid(server, map), Vector2i.Zero);
            Assert.That(cell, Is.Not.Null, "Nothing burnt.");
            Assert.That(cell!.Value.Comp.Mended, Is.False);
            Assert.That(floor.Burn(esper), Is.Null, "The same cell burnt out twice.");

            var gold = Put(server, map, "IngotGold1", 1, 0);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(mender, gold));
            server.System<SharedInteractionSystem>().InteractUsing(mender, gold, cell.Value, Tile(map, 0, 0));
        });
        await pair.RunTicksSync(server.Timing.TickRate * 6);
        await server.WaitAssertion(() =>
        {
            var cell = floor.CellAt(Grid(server, map), Vector2i.Zero);
            Assert.That(cell?.Comp.Mended, Is.True, "Gold didn't mend it.");
            Assert.That(floor.Burn(esper), Is.Not.Null, "A mended cell should be able to burn again.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheVisitorStandsByTheBurntCellAndGoes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var floor = server.System<WGLivingFloorSystem>();
        EntityUid visitor = default;
        await server.WaitAssertion(() =>
        {
            Lay(server, map);
            var desk = Put(server, map, "WGEsperLabControl", 5, 3);
            server.System<WGEsperLabControlSystem>().SetFloor((desk, server.EntMan.GetComponent<WGEsperLabControlComponent>(desk)), false);
            Put(server, map, "WGEsperLabCellBurnt", 0, 0);
            visitor = floor.Visit(Grid(server, map), new Vector2i(2, 2), false) ?? default;
            Assert.That(visitor.Valid);
        });
        await pair.RunTicksSync(server.Timing.TickRate * 9);
        await server.WaitAssertion(() =>
        {
            var at = server.EntMan.GetComponent<TransformComponent>(visitor).LocalPosition;
            Assert.That((at - new Vector2(0.5f, 0.5f)).Length(), Is.EqualTo(1f).Within(0.01f), "They didn't stop beside it.");
            Assert.That(server.EntMan.HasComponent<WGFloorPresenceComponent>(visitor), "A switch should make no difference to them.");
        });
        await pair.RunTicksSync(server.Timing.TickRate * 8);
        await server.WaitAssertion(() => Assert.That(server.EntMan.Deleted(visitor), "They never left."));
        await pair.CleanReturnAsync();
    }

    [Test]
    public void TheWholeMessageFitsInTheEastBay()
    {
        var cells = (from x in Enumerable.Range(3, 7) from y in Enumerable.Range(-4, 9) select new Vector2i(x, y)).ToHashSet();
        cells.Remove(new Vector2i(9, -4));
        var phrase = "HOLD YOUR BREATH";
        var letters = WGLivingFloorSystem.LayWords(cells, phrase);
        Assert.That(new string(letters.Select(letter => letter.Letter).ToArray()), Is.EqualTo("holdyourbreath"));
        Assert.That(letters.Select(letter => letter.At.Y).Distinct().Count(), Is.EqualTo(3));
        Assert.That(letters.All(letter => cells.Contains(letter.At)));
        cells.RemoveWhere(cell => cell.X == 6);
        Assert.That(WGLivingFloorSystem.LayWords(cells, phrase), Is.Empty);
    }

    [Test]
    public async Task ItOnlyWritesWhatFits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var floor = server.System<WGLivingFloorSystem>();
        await server.WaitAssertion(() =>
        {
            Lay(server, map);
            var grid = Grid(server, map);
            Assert.That(floor.Cells(grid, Vector2i.Zero), Has.Count.EqualTo(9 * 7));
            Assert.That(floor.Project(grid, Vector2i.Zero, WGFieldResponseFloorAct.Listen));
            Assert.That(floor.Project(grid, Vector2i.Zero, WGFieldResponseFloorAct.Enough));
            Assert.That(floor.Project(grid, Vector2i.Zero, (WGFieldResponseFloorAct) 255), Is.False);
            Assert.That(floor.Write(grid, Vector2i.Zero, "Still", Color.White), "Five letters should fit in nine cells.");
            Assert.That(floor.Write(grid, Vector2i.Zero, "too long for the floor", Color.White), Is.False);
            Assert.That(floor.Write(grid, Vector2i.Zero, "?!", Color.White), Is.False);
            foreach (var y in Enumerable.Range(-3, 7))
                Put(server, map, "WGEsperLabCellBurnt", 0, y);
            Assert.That(floor.Write(grid, Vector2i.Zero, "still", Color.White), Is.False, "It wrote across dead cells.");
            Assert.That(floor.Write(grid, Vector2i.Zero, "one", Color.White));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A floor of 23 by 11 with nine by seven sensor cells in the middle.</summary>
    private static void Lay(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map)
    {
        server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
        var maps = server.System<SharedMapSystem>();
        var sensor = new Tile(server.ResolveDependency<ITileDefinitionManager>()[WGLivingFloor.Tile].TileId);
        for (var x = -11; x <= 11; x++)
        for (var y = -5; y <= 5; y++)
            maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), Math.Abs(x) <= 4 && Math.Abs(y) <= 3 ? sensor : map.Tile.Tile);
    }

    private static Entity<MapGridComponent> Grid(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map)
    {
        return (map.Grid, server.EntMan.GetComponent<MapGridComponent>(map.Grid));
    }

    private static EntityCoordinates Tile(TestMapData map, int x, int y)
    {
        return new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f);
    }

    private static void Set(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map, int x, string tile)
    {
        server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0),
            new Tile(server.ResolveDependency<ITileDefinitionManager>()[tile].TileId));
    }

    private static EntityUid Put(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map, string prototype, int x, int y)
    {
        return server.EntMan.SpawnAttachedTo(prototype, Tile(map, x, y));
    }
}

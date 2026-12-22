#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.ShipRepair;
using Content.Server._NF.GameRule;
using Content.Server._NF.SectorServices;
using Content.Server._WG.CaelEngineers;
using Content.Server._WG.StationRoles;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.CaelEngineers;
using Content.Shared._WG.StationRoles;
using Content.Shared.CCVar;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CaelEngineers;

/// <summary>Repair pay: what earns it, once a part, up to the hourly limit, and what never does.</summary>
[TestFixture]
[TestOf(typeof(WGRepairPaySystem))]
public sealed class WGRepairPayTest
{
    private const string Job = "WGCaelEngineer";
    private const string Wall = "WallSolid";
    private static readonly ProtoId<WGRepairPayPrototype> PayProto = Job;

    /// <summary>The pay names a salaried job, and every station on its list exists and records a blueprint.</summary>
    [Test]
    public async Task ListedStationsCanBeRepaired()
    {
        await using var pair = await PoolManager.GetServerClient();
        var prototypes = pair.Server.ProtoMan;

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(prototypes.HasIndex<WGStationSalaryPrototype>(Job), Is.True, "Only a job with a wage can earn repair pay.");
            foreach (var station in prototypes.Index(PayProto).Stations)
            {
                // Caelestinus is a game map, and its map file holds the component.
                if (station == "Frontier")
                    continue;

                Assert.That(prototypes.TryIndex<PointOfInterestPrototype>(station, out var poi), Is.True, $"{station} is not a POI.");
                Assert.That(poi!.AddComponents.ContainsKey("InitRepairSnapshot"), Is.True, $"{station} has no blueprint to repair from.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PaysOncePerPartUpToTheLimit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var em = server.EntMan;
        var salaries = server.System<WGStationSalarySystem>();
        var repairPay = server.System<WGRepairPaySystem>();
        var ticker = server.System<GameTicker>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var preset = ticker.Preset;
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var worker = (await server.AddDummySessions(1)).Single();
        await PoolManager.WaitUntil(server, () => preferences.HavePreferencesLoaded(worker));
        var slot = 0;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            var prefs = preferences.GetPreferences(worker.UserId);
            slot = prefs.SelectedCharacterIndex;
            preferences.SetProfile(worker.UserId, slot, ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithBankBalance(0)).Wait();
            ticker.SetGamePreset("Sandbox");
            ticker.StartRound(force: true);
            if (!server.System<SectorServiceSystem>().GetServiceEntity().Valid)
                em.AddComponent<StationSectorServiceHostComponent>(em.Spawn(null, MapCoordinates.Nullspace));
        });
        await pair.RunTicksSync(5);
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;

        EntityUid body = default;
        EntityUid tool = default;
        await server.WaitPost(() =>
        {
            ticker.PlayerJoinGame(worker, silent: true);
            body = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(worker.UserId, "Cael Engineer"), body);
            salaries.AssignRole(body, worker, Job, slot);
        });
        await pair.RunTicksSync(5);

        int Banked() => ((HumanoidCharacterProfile) preferences.GetPreferences(worker.UserId).Characters[slot]).BankBalance;

        // Uses the device on a tile, which finishes at once, and gives what it brought in.
        int Repair(Vector2i tile)
        {
            var before = Banked();
            var at = new EntityCoordinates(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));
            em.EventBus.RaiseLocalEvent(tool, new AfterInteractEvent(body, tool, null, at, true));
            return Banked() - before;
        }

        bool Walled(Vector2i tile) => WallOn(tile) != null;

        EntityUid? WallOn(Vector2i tile)
        {
            var anchored = server.System<SharedMapSystem>().GetAnchoredEntities(grid, em.GetComponent<MapGridComponent>(grid), tile);
            while (anchored.MoveNext(out var uid))
            {
                if (em.GetComponent<MetaDataComponent>(uid.Value).EntityPrototype?.ID == Wall)
                    return uid;
            }

            return null;
        }

        await server.WaitAssertion(() =>
        {
            var pay = server.ProtoMan.Index(PayProto);
            Assert.That(server.ProtoMan.Index<EntityPrototype>(Wall).TryComp<ShipRepairableComponent>(out var repairable, em.ComponentFactory), Is.True);
            var wallPay = repairable!.RepairCost * pay.PerCharge;

            DrydockTest.SetFloor(pair, grid, 6);
            Vector2i first = new(1, 1), second = new(2, 1), third = new(3, 1), fourth = new(4, 1), floor = new(3, 3), added = new(6, 1);
            foreach (var tile in new[] { first, second, third, fourth })
                DrydockTest.SpawnAnchored(pair, grid, Wall, tile);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            foreach (var tile in new[] { first, second, third, fourth })
                em.DeleteEntity(WallOn(tile)!.Value);

            tool = em.SpawnAttachedTo("ShipRepairDeviceRecharging", map.GridCoords);
            em.GetComponent<ShipRepairToolComponent>(tool).RepairTimeMultiplier = 0f;

            // A grid that isn't a station, such as a ship, and then a faction's base.
            Assert.That(Repair(first), Is.Zero, "A repair on a ship paid.");
            Assert.That(Walled(first), Is.True, "The device did not rebuild the wall.");
            var station = em.AddComponent<WGTradeStationComponent>(grid);
            station.Id = "HeliosFortress";
            em.DeleteEntity(WallOn(first)!.Value);
            Assert.That(Repair(first), Is.Zero, "A repair on a faction base paid.");

            // Another job on a public station.
            station.Id = "CargoDepot";
            salaries.AssignRole(body, worker, "SecurityGuard", slot);
            em.DeleteEntity(WallOn(first)!.Value);
            Assert.That(Repair(first), Is.Zero, "Another job was paid for a repair.");
            Assert.That(Walled(first), Is.True);

            // The job on a public station: once for a part, however often it breaks.
            salaries.AssignRole(body, worker, Job, slot);
            Assert.That(Repair(second), Is.EqualTo(wallPay));
            em.DeleteEntity(WallOn(second)!.Value);
            Assert.That(Repair(second), Is.Zero, "The same wall paid twice.");
            Assert.That(Walled(second), Is.True, "A wall that was paid for must still be repairable.");

            // A blueprint recorded anew doesn't forget it.
            em.DeleteEntity(WallOn(first)!.Value);
            DrydockTest.SpawnAnchored(pair, grid, Wall, first);
            DrydockTest.SpawnAnchored(pair, grid, Wall, third);
            DrydockTest.SpawnAnchored(pair, grid, Wall, fourth);
            server.System<ShipRepairSystem>().GenerateRepairData(grid);
            em.DeleteEntity(WallOn(second)!.Value);
            Assert.That(Repair(second), Is.Zero, "A new blueprint paid for the same wall again.");

            // The floor pays by the tile, and a tile somebody added doesn't.
            var maps = server.System<SharedMapSystem>();
            var gridComp = em.GetComponent<MapGridComponent>(grid);
            var plating = maps.GetTileRef(grid, gridComp, floor).Tile;
            maps.SetTile(grid, gridComp, floor, Tile.Empty);
            Assert.That(Repair(floor), Is.EqualTo(em.GetComponent<ShipRepairToolComponent>(tool).TileRepairCost * pay.PerCharge));
            maps.SetTile(grid, gridComp, floor, Tile.Empty);
            Assert.That(Repair(floor), Is.Zero, "The same tile paid twice.");
            maps.SetTile(grid, gridComp, added, plating);
            Assert.That(Repair(added), Is.Zero, "A tile outside the blueprint paid.");

            // Up to the limit, and no further. The part that found it full can still pay later.
            var before = Banked();
            var big = new WGRepairPart("Test", Vector2i.Zero, 0);
            Assert.That(repairPay.Pay(body, grid, big, pay.HourlyCap), Is.EqualTo(pay.HourlyCap - before), "The limit counts what was earned before.");
            Assert.That(Banked(), Is.EqualTo(pay.HourlyCap));
            em.DeleteEntity(WallOn(third)!.Value);
            Assert.That(Repair(third), Is.Zero, "A repair paid past the limit.");
            Assert.That(Walled(third), Is.True);
            Assert.That(repairPay.Pay(body, grid, big, 1), Is.Null, "A part that paid is not at the limit, it is done.");

            // A new body is the same player.
            var newBody = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.GetMind(body)!.Value, newBody);
            salaries.AssignRole(newBody, worker, Job, slot);
            Assert.That(repairPay.Pay(newBody, grid, new WGRepairPart("Test", Vector2i.One, 0), 1), Is.Zero, "A new body started a new limit.");
            Assert.That(repairPay.Pay(body, grid, new WGRepairPart("Test", Vector2i.One, 0), 1), Is.Null, "A body its player left was paid.");
        });

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote);
            ticker.SetGamePreset(preset);
            ticker.RestartRound();
        });
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }
}
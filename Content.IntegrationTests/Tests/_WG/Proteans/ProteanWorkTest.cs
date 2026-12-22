#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Station.Components;
using Content.Shared._WG.Proteans;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Tiles;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean's work around a ship: plugging a breach, feeling things out, eating the furniture, folding down and its hunger.</summary>
[TestFixture]
[TestOf(typeof(WGProteanWorkSystem))]
public sealed class ProteanWorkTest
{
    private const string Protean = "MobWGProtean";
    private const int Edge = 6;
    private static readonly Vector2i Hole = new(Edge, 3);
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<WGProteanAppetitePrototype> Appetite = "WGProtean";

    private static EntityCoordinates At(EntityUid grid, Vector2i tile) => new(grid, new Vector2(tile.X + 0.5f, tile.Y + 0.5f));

    /// <summary>A walled 5 by 5 room in space with one wall missing, and its floor too with <paramref name="hole"/>.</summary>
    private static async Task<Entity<MapGridComponent>> BuildRoom(TestPair pair, bool hole)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= Edge; x++)
            {
                for (var y = 0; y <= Edge; y++)
                {
                    tiles.Add((new Vector2i(x, y), new Tile(plating)));
                }
            }

            var maps = server.System<SharedMapSystem>();
            maps.SetTiles(map.Grid, map.Grid.Comp, tiles);
            foreach (var (index, _) in tiles)
            {
                if ((index.X is 0 or Edge || index.Y is 0 or Edge) && index != Hole)
                    entMan.SpawnAttachedTo("WallSolid", At(map.Grid, index));
            }

            if (hole)
                maps.SetTile(map.Grid, Hole, Tile.Empty);
            entMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
        });
        await server.WaitRunTicks(30);
        return map.Grid;
    }

    /// <summary>An atmosphere of nitrogen at room temperature, whatever venting has left the tile at.</summary>
    private static void Fill(AtmosphereSystem atmos, EntityUid grid, Vector2i tile)
    {
        var air = atmos.GetTileMixture(grid, null, tile, true)!;
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard);
        air.Temperature = Atmospherics.T20C;
    }

    private static Entity<WGProteanWorkComponent> SpawnProtean(IEntityManager entMan, EntityCoordinates coords, float mass = 100f)
    {
        var mob = entMan.SpawnAttachedTo(Protean, coords);
        entMan.System<WGNanomassSystem>().SetMass(mob, mass);
        return (mob, entMan.GetComponent<WGProteanWorkComponent>(mob));
    }

    private static string TileAt(TestPair pair, Entity<MapGridComponent> grid, Vector2i tile)
    {
        return pair.Server.System<TurfSystem>().GetContentTileDefinition(pair.Server.System<SharedMapSystem>().GetTileRef(grid, tile).Tile).ID;
    }

    /// <summary>
    /// A patch takes four seconds and 15 mass, holds the room's air where a wall and its floor are gone, gives way to
    /// plating and, once its time is up, is a hole again.
    /// </summary>
    [Test]
    public async Task PatchHoldsAirAndEndsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var plug = entMan.System<WGProteanPlugSystem>();
        var atmos = entMan.System<AtmosphereSystem>();
        var nanomass = entMan.System<WGNanomassSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var grid = await BuildRoom(pair, hole: true);
        Entity<WGProteanWorkComponent> mob = default;

        await server.WaitAssertion(() =>
        {
            mob = SpawnProtean(entMan, At(grid, new Vector2i(5, 3)));
            Assert.That(plug.StartPlug(mob, mob, At(grid, Hole)), "a missing tile in the outer wall should take a patch");
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() => Assert.That(plug.PatchOn(grid, Hole), Is.Null, "it should take four seconds"));
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(plug.PatchOn(grid, Hole), Is.Not.Null, "the patch should be laid");
                Assert.That(TileAt(pair, grid, Hole), Is.EqualTo("WGProteanPatch"));
                Assert.That(nanomass.GetMass(mob), Is.EqualTo(85f).Within(1f), "it should cost 15 mass");
                Assert.That(atmos.IsTileAirBlocked(grid, Hole, AtmosDirection.East), "the side facing space should be closed");
                Assert.That(atmos.IsTileAirBlocked(grid, Hole, AtmosDirection.West), Is.False, "the side facing the room should be open");
                Assert.That(server.System<TurfSystem>().IsTileBlocked(grid, Hole, Content.Shared.Physics.CollisionGroup.MobMask), Is.False,
                    "it should be walkable, and nothing should stand in the way of plating");
            });
        });

        await pair.RunSeconds(2f);
        await server.WaitPost(() =>
        {
            for (var x = 1; x < Edge; x++)
            {
                for (var y = 1; y < Edge; y++)
                {
                    Fill(atmos, grid, new Vector2i(x, y));
                }
            }
        });
        await pair.RunSeconds(10f);
        await server.WaitAssertion(() =>
        {
            Assert.That(atmos.GetTileMixture(grid.Owner, null, new Vector2i(3, 3))!.Pressure, Is.GreaterThan(60f), "the room should have kept its air");

            // As laying a sheet over it does.
            var defs = server.ResolveDependency<ITileDefinitionManager>();
            Assert.That(entMan.System<FloorTileSystem>().HasBaseTurf((ContentTileDefinition) defs["Plating"], "WGProteanPatch"),
                "plating should go straight over a patch");
            entMan.SpawnAttachedTo("WallSolid", At(grid, Hole));
            maps.SetTile(grid, Hole, new Tile(defs["Plating"].TileId));
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(plug.PatchOn(grid, Hole), Is.Null, "a wall on plating should replace the patch");
            Assert.That(TileAt(pair, grid, Hole), Is.EqualTo("Plating"), "the plating should stay");

            // A hole in the floor well inside the room, this time left to run out.
            maps.SetTile(grid, new Vector2i(3, 3), Tile.Empty);
            var patch = plug.Lay(grid, new Vector2i(3, 3), "WGProteanPatch");
            entMan.GetComponent<WGProteanPatchComponent>(patch).ExpiresAt = TimeSpan.Zero;
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(plug.PatchOn(grid, new Vector2i(3, 3)), Is.Null, "its time was up");
            Assert.That(TileAt(pair, grid, new Vector2i(3, 3)), Is.EqualTo("Space"), "the hole should be back");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What can't be plugged: sound hull, open space beside a straight wall and a planet. A floor whose wall is gone can.</summary>
    [Test]
    public async Task PatchRefusalTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var plug = entMan.System<WGProteanPlugSystem>();
        var grid = await BuildRoom(pair, hole: false);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(plug.Refusal(grid, Hole), Is.Null, "a floor with its wall gone is open to space");
                Assert.That(plug.Refusal(grid, new Vector2i(3, 3)), Is.EqualTo((LocId) "wg-protean-plug-sound"));
                Assert.That(plug.Refusal(grid, new Vector2i(0, 3)), Is.EqualTo((LocId) "wg-protean-plug-sound"), "a wall holds already");
                Assert.That(plug.Refusal(grid, new Vector2i(Edge + 1, 3)), Is.EqualTo((LocId) "wg-protean-plug-edge"), "no bridges into space");
            });

            var patch = plug.Lay(grid, Hole, "WGProteanPatch");
            Assert.That(TileAt(pair, grid, Hole), Is.EqualTo("Plating"), "a floor should stay as it is under a patch");
            Assert.That(entMan.System<AtmosphereSystem>().IsTileAirBlocked(grid, Hole, AtmosDirection.East));

            // Deleting the ship under a patch must leave nothing to put back.
            entMan.QueueDeleteEntity(patch);
            entMan.DeleteEntity(grid);
        });
        await pair.RunSeconds(2f);

        var planet = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var ground = entMan.EnsureComponent<MapGridComponent>(planet.MapUid);
            Assert.That(plug.Refusal((planet.MapUid, ground), Vector2i.Zero), Is.EqualTo((LocId) "wg-protean-plug-planet"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Worn, it has the same actions and plugs a breach from where its host stands; drawing the patch in gives 10 back.</summary>
    [Test]
    public async Task WornPlugAndTakeUpTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var plug = entMan.System<WGProteanPlugSystem>();
        var nanomass = entMan.System<WGNanomassSystem>();
        var actions = entMan.System<SharedActionsSystem>();
        var grid = await BuildRoom(pair, hole: true);
        Entity<WGProteanWorkComponent> mob = default;
        EntityUid host = default;

        string?[] Granted() => actions.GetActions(mob).Select(a => entMan.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID)
            .Where(id => mob.Comp!.Actions.Any(own => own.Id == id)).ToArray();

        await server.WaitPost(() =>
        {
            mob = SpawnProtean(entMan, At(grid, new Vector2i(5, 3)));
            host = entMan.SpawnAttachedTo("MobHuman", At(grid, new Vector2i(5, 3)));
            entMan.System<SharedGodmodeSystem>().EnableGodmode(host);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(Granted(), Has.Length.EqualTo(mob.Comp!.Actions.Count), "each action once, unworn");
            Assert.That(entMan.System<WGProteanWornSystem>().TryWear(mob, host));
            nanomass.SetMass(mob.Owner, 100f);
            Assert.That(Granted(), Has.Length.EqualTo(mob.Comp.Actions.Count), "each action once, worn");
            Assert.That(entMan.System<WGProteanWorkSystem>().Body(mob), Is.EqualTo(host));
            Assert.That(plug.StartPlug(mob, host, At(grid, Hole)), "it should plug the breach from its host's back");
        });
        await pair.RunSeconds(5f);

        var before = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(plug.PatchOn(grid, Hole), Is.Not.Null);
            before = nanomass.GetMass(mob);
            Assert.That(plug.StartPlug(mob, host, At(grid, Hole)), "using it on a patch should draw it in");
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(plug.PatchOn(grid, Hole), Is.Null);
            Assert.That(nanomass.GetMass(mob) - before, Is.EqualTo(10f).Within(1f), "drawing a patch in gives 10 mass");
            Assert.That(TileAt(pair, grid, Hole), Is.EqualTo("Space"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A door says whether there is air past it; an item says what it is made of and what it would come to.</summary>
    [Test]
    public async Task FeelTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var feel = entMan.System<WGProteanFeelSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var grid = await BuildRoom(pair, hole: false);

        await server.WaitAssertion(() =>
        {
            var mob = SpawnProtean(entMan, At(grid, new Vector2i(5, 3)));
            var door = entMan.SpawnAttachedTo("Airlock", At(grid, Hole));
            Assert.That(feel.DoorLine(mob, mob, door), Is.EqualTo(loc.GetString("wg-protean-feel-air-none") + "\n" + loc.GetString("wg-protean-feel-steps-none")),
                "space lies past the outer door");

            var inside = entMan.SpawnAttachedTo("Airlock", At(grid, new Vector2i(3, 3)));
            Fill(entMan.System<AtmosphereSystem>(), grid, new Vector2i(2, 3));
            Assert.That(feel.DoorLine(mob, mob, inside), Does.StartWith(loc.GetString("wg-protean-feel-air-good")));

            var steel = entMan.SpawnAttachedTo("SheetSteel1", At(grid, new Vector2i(5, 3)));
            Assert.That(feel.ItemLine(mob, steel), Is.EqualTo(loc.GetString("wg-protean-feel-item",
                ("materials", loc.GetString("materials-steel")), ("mass", 10))));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Furniture goes in bites of its own material, says so when bitten, and is refused while in use or part of a station.</summary>
    [Test]
    public async Task EatFurnitureTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var chew = entMan.System<WGProteanChewSystem>();
        var nanomass = entMan.System<WGNanomassSystem>();
        var grid = await BuildRoom(pair, hole: false);

        await server.WaitAssertion(() =>
        {
            var mob = SpawnProtean(entMan, At(grid, new Vector2i(2, 2)), 50f);
            var table = entMan.SpawnAttachedTo("Table", At(grid, new Vector2i(3, 2)));
            Assert.That(chew.Refusal(mob, table), Is.Null, "a table is on the menu");
            Assert.That(chew.TryBite(mob, mob, table, true));
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(60f).Within(0.01f), "a bite is 10 mass");
            Assert.That(entMan.TryGetComponent(table, out WGProteanBittenComponent? bitten), "a bitten thing should show it");
            Assert.That(bitten!.Left, Is.EqualTo(10f).Within(0.01f));
            Assert.That(chew.TryBite(mob, mob, table, false));
            Assert.That(entMan.IsQueuedForDeletion(table), "two bites finish a table");

            // Taste is once a round for each material.
            Assert.That(mob.Comp.Tasted, Is.EquivalentTo(new[] { "Steel" }));
            Assert.That(nanomass.Taste(mob, new[] { "Steel" }), Is.Null);
            Assert.That(nanomass.Taste(mob, new[] { "Steel", "Gold" }), Is.Not.Null);

            var locker = entMan.SpawnAttachedTo("ClosetTool", At(grid, new Vector2i(3, 3)));
            Assert.That(chew.Refusal(mob, locker), Is.Null, "an empty locker is on the menu");
            var wrench = entMan.SpawnAttachedTo("Wrench", At(grid, new Vector2i(3, 3)));
            var containers = entMan.System<SharedContainerSystem>();
            containers.Insert(wrench, containers.GetContainer(locker, "entity_storage"), force: true);
            Assert.That(chew.Refusal(mob, locker), Is.EqualTo((LocId) "wg-protean-absorb-refuse-container"));

            foreach (var proto in new[] { "WallSolid", "Airlock", "Window", "ComputerId" })
            {
                var thing = entMan.SpawnAttachedTo(proto, At(grid, new Vector2i(4, 4)));
                Assert.That(chew.Refusal(mob, thing), Is.EqualTo((LocId) "wg-protean-eat-refuse"), $"{proto} was on the menu");
                entMan.DeleteEntity(thing);
            }

            // Somebody else's ship can be eaten, and hears it; a station can't.
            var access = entMan.EnsureComponent<WGShipAccessComponent>(grid);
            Assert.That(chew.IsOwned(grid), Is.False);
            access.OwnerUsers.Add(new NetUserId(Guid.NewGuid()));
            Assert.That(chew.IsOwned(grid));
            Assert.That(chew.IsCrew(mob, grid), Is.False);
            var rack = entMan.SpawnAttachedTo("Rack", At(grid, new Vector2i(3, 4)));
            Assert.That(chew.Refusal(mob, rack), Is.Null);
            entMan.EnsureComponent<BecomesStationComponent>(grid);
            Assert.That(chew.Refusal(mob, rack), Is.EqualTo((LocId) "wg-protean-eat-refuse-station"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Of every entity prototype, nothing that is hull, a door, powered or a console is on the menu, and each dish feeds.</summary>
    [Test]
    public async Task MenuTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var chew = entMan.System<WGProteanChewSystem>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var appetite = server.ProtoMan.Index(Appetite);
            var served = new HashSet<WGProteanDish>();
            Assert.Multiple(() =>
            {
                foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (chew.DishOf(appetite, proto) is not { } dish)
                        continue;

                    served.Add(dish);
                    var family = chew.Family(proto.ID);
                    Assert.That(proto.HasComp<AirtightComponent>(factory) || proto.HasComp<DoorComponent>(factory)
                                || proto.HasComp<ApcPowerReceiverComponent>(factory), Is.False, $"{proto.ID} is on the menu");
                    Assert.That(family.Overlaps(new[] { "BaseWall", "Window", "BaseMachine", "BaseComputer", "BaseStructureIndestructible" }), Is.False,
                        $"{proto.ID} is on the menu");
                }

                Assert.That(served, Is.EquivalentTo(appetite.Dishes), "a dish matches nothing");
                foreach (var line in appetite.Cravings.Select(c => c.Line).Concat(appetite.Idle).Concat(appetite.Tastes.Values))
                {
                    Assert.That(loc.HasString(line), $"{line} has no string");
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Folded down it keeps its mass and its hurts, never rebuilds by itself and doesn't count as killed; it stands up for
    /// 10 mass, as hurt as before.
    /// </summary>
    [Test]
    public async Task FoldTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var fold = entMan.System<WGProteanFoldSystem>();
        var nanomass = entMan.System<WGNanomassSystem>();
        var minds = entMan.System<SharedMindSystem>();
        Entity<WGProteanWorkComponent> mob = default;
        EntityUid mind = default;
        var hurt = 0f;
        var mass = 0f;

        await server.WaitAssertion(() =>
        {
            mob = SpawnProtean(entMan, map.GridCoords);
            mind = minds.CreateMind(null, "Protean");
            minds.TransferTo(mind, mob);
            entMan.System<DamageableSystem>().TryChangeDamage(mob, new DamageSpecifier(server.ProtoMan.Index(Blunt), 20));
            hurt = entMan.GetComponent<DamageableComponent>(mob).TotalDamage.Float();
            mass = nanomass.GetMass(mob);
            var slurry = Slurry(entMan);

            Assert.That(fold.TryFold(mob), "it should fold down");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGProteanDormantComponent>(mob));
                Assert.That(nanomass.GetMass(mob), Is.EqualTo(mass).Within(0.01f), "folding keeps the mass");
                Assert.That(Slurry(entMan), Is.EqualTo(slurry).Within(0.01f), "folding spills nothing");
                Assert.That(minds.IsCharacterDeadIc(entMan.GetComponent<MindComponent>(mind)), Is.False, "folding down is not being killed");
            });
        });

        await pair.RunSeconds(60f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent(mob, out WGProteanFoldedComponent? folded), "it should wait for as long as it likes");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(mass).Within(0.01f), "a folded seed costs no upkeep");
            Assert.That(fold.TryUnfold((mob, folded!)), "it should stand up");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<WGProteanDormantComponent>(mob), Is.False);
                Assert.That(entMan.HasComponent<WGProteanFoldedComponent>(mob), Is.False);
                Assert.That(nanomass.GetMass(mob), Is.EqualTo(mass - 10f).Within(0.01f), "standing up costs 10");
                Assert.That(entMan.GetComponent<DamageableComponent>(mob).TotalDamage.Float(), Is.EqualTo(hurt).Within(0.01f), "folding must not heal");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static float Slurry(IEntityManager entMan)
    {
        return entMan.EntityQuery<WGProteanSlurryComponent>().Sum(slurry => slurry.Mass);
    }

    /// <summary>Hungry, it thinks of what is near before anything else, and never the same thing twice running.</summary>
    [Test]
    public async Task HungerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var hunger = entMan.System<WGProteanHungerSystem>();
        var grid = await BuildRoom(pair, hole: false);

        await server.WaitAssertion(() =>
        {
            var mob = SpawnProtean(entMan, At(grid, new Vector2i(2, 2)), 30f);
            Assert.That(hunger.Thought(mob, mob), Is.Not.Null, "an empty room still leaves it thinking");
            Assert.That(server.ProtoMan.Index(Appetite).Idle, Does.Contain(mob.Comp.LastHunger!.Value));

            entMan.SpawnAttachedTo("Rack", At(grid, new Vector2i(3, 2)));
            hunger.Thought(mob, mob);
            Assert.That(mob.Comp.LastHunger, Is.EqualTo((LocId) "wg-protean-hunger-rack"));
            hunger.Thought(mob, mob);
            Assert.That(mob.Comp.LastHunger, Is.Not.EqualTo((LocId) "wg-protean-hunger-rack"), "not twice running");
        });

        await pair.CleanReturnAsync();
    }
}

#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Fold;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics.Fold;
using Content.Shared.CCVar;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>A ship sleeps while nobody is near. What an Esper left aboard is still theirs, and the Deep never does.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicFoldSystem))]
public sealed class WGPsionicAsleepTest
{
    private const string Fold = "WGPsionicFold";
    private const int Size = 5;

    /// <summary>A Gate opens onto a ship that sleeps and wakes it, unless a jammer was left running there.</summary>
    [Test]
    public async Task AGateOpensOntoAShipThatSleeps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var fold = server.System<WGPsionicFoldSystem>();
        var stasis = server.System<WGGridStasisSystem>();
        var open = TimeSpan.FromSeconds(3);
        var map = await Start(pair);
        EntityUid mob = default, seam = default, ship = default, jammer = default;

        try
        {
            await server.WaitPost(() =>
            {
                ship = BuildShip(pair, map, new Vector2(300f, 0f));
                mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, new Vector2(1.5f, 1.5f)));
                server.System<WGPsionicsSystem>().MakePsion(mob, 6, Fold);
                seam = fold.PressSeam(mob);
                jammer = entMan.SpawnAttachedTo("WGPsionicWhiteNoiseGenerator", new EntityCoordinates(ship, new Vector2(3.5f, 3.5f)));
                server.System<SharedTransformSystem>().AnchorEntity(jammer);
                server.System<SharedPowerReceiverSystem>().SetNeedsPower(jammer, false);
                server.System<SharedTransformSystem>().SetCoordinates(mob, map.GridCoords);
            });
            await WGPsionicTrip.WaitFor(pair, () => server.System<SharedPowerReceiverSystem>().IsPowered(jammer), "Precondition: the jammer runs.", 120);
            await server.WaitPost(() => Enable(pair));
            await WGPsionicTrip.WaitFor(pair, () => stasis.IsInStasis(ship) && Paused(entMan, seam) && Paused(entMan, jammer),
                "Precondition: the ship sleeps, and what is aboard with it.", 120);

            await server.WaitAssertion(() =>
            {
                Assert.That(fold.SeamOf(mob), Is.EqualTo(seam), "The Seam was lost with the ship asleep.");
                Assert.That(fold.OpenGate(mob, open, false, out _), Is.False, "A jammer stopped counting because its ship slept.");
                Assert.That(entMan.Count<WGPsionicRiftComponent>(), Is.Zero, "A refused Gate left a rift.");

                entMan.DeleteEntity(jammer);
                Assert.That(fold.OpenGate(mob, open, false, out var refusal), refusal);
            });
            await WGPsionicTrip.WaitFor(pair, () => !stasis.IsAsleep(ship) && !Paused(entMan, seam), "A Gate opened onto a ship that slept on.", 30);

            // It sleeps again once the Gate has closed.
            await WGPsionicTrip.WaitFor(pair, () => stasis.IsInStasis(ship) && Paused(entMan, seam), "The ship never slept again.", 600);
            await server.WaitPost(() => fold.PressSeam(mob));
            await pair.RunTicksSync(2);
            Assert.That(entMan.EntityExists(seam), Is.False, "An Esper had two Seams, the first on a ship that sleeps.");
        }
        finally
        {
            await Disable(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A creature nobody plays keeps nothing awake, so the Deep has to stay so by itself for it to be fetched back.</summary>
    [Test]
    public async Task ACreatureSentToTheDeepComesBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var deep = server.System<WGPsionicDeepSystem>();
        var stasis = server.System<WGGridStasisSystem>();
        var map = await Start(pair);
        EntityUid mob = default, island = default;

        try
        {
            await server.WaitAssertion(() =>
            {
                mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                Assert.That(deep.Exile(mob, TimeSpan.FromSeconds(0.5f)));
                island = entMan.GetComponent<TransformComponent>(mob).GridUid!.Value;
                Enable(pair);
            });
            await WGPsionicTrip.WaitFor(pair, () => !deep.IsInDeep(mob), "They never came back.", 120);
            await pair.RunSeconds(1f);
            Assert.That(stasis.Grids.ContainsKey(island) && !stasis.IsAsleep(island), "The Deep slept with nobody there.");

            // Long enough for whatever turns up on a sleeping grid to be put to sleep as well.
            await server.WaitAssertion(() => Assert.That(deep.Exile(mob, TimeSpan.FromSeconds(3))));
            await WGPsionicTrip.WaitFor(pair, () => !deep.IsInDeep(mob), "It was left in the Deep.", 600);
            Assert.That(entMan.GetComponent<TransformComponent>(mob).GridUid, Is.EqualTo(map.Grid.Owner));
        }
        finally
        {
            await Disable(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A map with air, whose own grid is never left to sleep.</summary>
    private static async Task<TestMapData> Start(TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            server.System<WGGridStasisSystem>().Pin(map.Grid.Owner, "test");
        });
        return map;
    }

    /// <summary>Puts whatever nobody is near to sleep at once; call on the server thread.</summary>
    private static void Enable(TestPair pair)
    {
        var cfg = pair.Server.CfgMan;
        cfg.SetCVar(CCVars.NPCEnabled, false);
        cfg.SetCVar(WGStasisCVars.Idle, 0f);
        cfg.SetCVar(WGStasisCVars.Sweep, 1f);
        cfg.SetCVar(WGStasisCVars.Budget, 1000f);
        cfg.SetCVar(WGStasisCVars.Enabled, true);
    }

    private static async Task Disable(TestPair pair)
    {
        await pair.Server.WaitPost(() => pair.Server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
    }

    private static EntityUid BuildShip(TestPair pair, TestMapData map, Vector2 at)
    {
        var maps = pair.Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        pair.Server.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, at);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
            tiles.Add((new Vector2i(x, y), map.Tile.Tile));

        maps.SetTiles(grid.Owner, grid.Comp, tiles);
        return grid.Owner;
    }

    private static bool Paused(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPaused;
    }
}

#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.RaceTajaran;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RaceTajaran;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceTajaran;

/// <summary>Signs are few, anyone sees and removes them, and only those who know a Tajaran language read them.</summary>
[TestFixture]
[TestOf(typeof(WGCaravanSignSystem))]
public sealed class CaravanSignTest
{
    private const string Scratcher = "WGTestCaravanScratcher";
    private const string Danger = "WGCaravanDanger";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestCaravanScratcher
  parent: MobTajaran
  components:
  - type: WGCaravanScratcher
    delay: 0.5
";

    [Test]
    public async Task SixthSignFadesTheFirst()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (cat, walls) = await SetUp(pair, 7);
        var entMan = pair.Server.EntMan;
        var signs = entMan.System<WGCaravanSignSystem>();

        for (var i = 0; i < 6; i++)
            await Scratch(pair, cat, walls[i]);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(walls.Select(wall => entMan.HasComponent<WGScratchedSurfaceComponent>(wall)),
                Is.EqualTo(new[] { false, true, true, true, true, true, false }));

            // A surface holds one, and losing the wall makes room for another.
            Assert.That(signs.TryScratch((cat, entMan.GetComponent<WGCaravanScratcherComponent>(cat)), walls[5], Danger), Is.False);
            entMan.DeleteEntity(walls[1]);
        });

        await Scratch(pair, cat, walls[6]);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[2]), Is.True, "a sign faded with room to spare");
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[6]), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AShipTakesOnlySoMany()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (cat, walls) = await SetUp(pair, WGCaravanSignSystem.MaxPerShip + 1);
        var entMan = pair.Server.EntMan;
        var signs = entMan.System<WGCaravanSignSystem>();
        EntityUid friend = default;

        await pair.Server.WaitPost(() =>
        {
            var grid = entMan.GetComponent<TransformComponent>(cat).GridUid!.Value;
            entMan.EnsureComponent<ShuttleDeedComponent>(grid);
            friend = entMan.SpawnAttachedTo(Scratcher, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            TajaranTestKit.Protect(entMan, friend);
        });

        for (var i = 0; i < WGCaravanSignSystem.MaxPerShip; i++)
            await Scratch(pair, i < 5 ? cat : friend, walls[i]);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[^2]), Is.True, "the ship filled up too soon");
            Assert.That(signs.TryScratch((friend, entMan.GetComponent<WGCaravanScratcherComponent>(friend)), walls[^1], Danger), Is.False);

            // Glass is no place for a sign, and nor is a wall nobody has built in.
            var window = entMan.SpawnAttachedTo("Window", entMan.GetComponent<TransformComponent>(friend).Coordinates);
            Assert.That(signs.TryScratch((friend, entMan.GetComponent<WGCaravanScratcherComponent>(friend)), window, Danger), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlySpeakersReadAndAnyoneRemoves()
    {
        await using var pair = await PoolManager.GetServerClient();
        var (cat, walls) = await SetUp(pair, 2);
        var server = pair.Server;
        var entMan = server.EntMan;
        var signs = entMan.System<WGCaravanSignSystem>();
        var examine = entMan.System<ExamineSystemShared>();
        EntityUid human = default, mop = default;

        await server.WaitPost(() =>
        {
            entMan.System<MetaDataSystem>().SetEntityName(cat, "Rrakir Zahirra");
            human = entMan.SpawnAttachedTo("MobHuman", entMan.GetComponent<TransformComponent>(cat).Coordinates);
            TajaranTestKit.Protect(entMan, human);
        });

        await Scratch(pair, cat, walls[0]);
        await server.WaitPost(() => signs.SetSigned((cat, entMan.GetComponent<WGCaravanScratcherComponent>(cat)), true));
        await Scratch(pair, cat, walls[1]);

        await server.WaitAssertion(() =>
        {
            var meaning = Loc.GetString("wg-caravan-sign-danger");
            string Read(EntityUid reader, EntityUid wall) => examine.GetExamineText(wall, reader).ToString();

            Assert.Multiple(() =>
            {
                Assert.That(Read(cat, walls[0]), Does.Contain(meaning));
                Assert.That(Read(cat, walls[0]), Does.Not.Contain("Zahirra"), "an unsigned sign names its maker");
                Assert.That(Read(cat, walls[1]), Does.Contain("Zahirra"));
                Assert.That(Read(cat, walls[1]), Does.Not.Contain("Rrakir"), "the sign gives more than the clan name");
                Assert.That(Read(human, walls[1]), Does.Contain("scratched"));
                Assert.That(Read(human, walls[1]), Does.Not.Contain(meaning), "a human reads the sign");
                Assert.That(Read(human, walls[1]), Does.Not.Contain("Zahirra"));
            });

            entMan.System<LanguageSystem>().AddLanguage(human, "YaSsa");
            Assert.That(Read(human, walls[1]), Does.Contain(meaning), "a speaker of a Tajaran language can't read it");

            mop = entMan.SpawnAttachedTo("MopItem", entMan.GetComponent<TransformComponent>(human).Coordinates);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, mop), Is.True);
            Assert.That(signs.TryRemove((walls[1], entMan.GetComponent<WGScratchedSurfaceComponent>(walls[1])), human, mop), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[1]), Is.False, "the mop left the sign");
            Assert.That(entMan.HasComponent<WGScratchedSurfaceComponent>(walls[0]), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A scratcher on a strip of floor with a wall north of each tile.</summary>
    private static async Task<(EntityUid Cat, EntityUid[] Walls)> SetUp(TestPair pair, int walls)
    {
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;
        EntityUid cat = default;
        var built = Array.Empty<EntityUid>();
        await pair.Server.WaitPost(() =>
        {
            TajaranTestKit.LayFloor(entMan, pair.Server.ResolveDependency<ITileDefinitionManager>(), map.Grid, walls);
            built = Enumerable.Range(0, walls)
                .Select(x => entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid, new Vector2(x + 0.5f, 1.5f))))
                .ToArray();
            cat = entMan.SpawnAttachedTo(Scratcher, new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)));
            TajaranTestKit.Protect(entMan, cat);
        });
        await pair.RunTicksSync(5);
        return (cat, built);
    }

    private static async Task Scratch(TestPair pair, EntityUid cat, EntityUid wall)
    {
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitPost(() =>
        {
            var at = entMan.GetComponent<TransformComponent>(wall).Coordinates.Offset(new Vector2(0f, -1f));
            entMan.System<SharedTransformSystem>().SetCoordinates(cat, at);
        });
        await pair.RunTicksSync(2);
        await pair.Server.WaitAssertion(() =>
        {
            var claws = entMan.GetComponent<WGCaravanScratcherComponent>(cat);
            Assert.That(entMan.System<WGCaravanSignSystem>().TryScratch((cat, claws), wall, Danger), Is.True, "couldn't start a sign");
        });
        await pair.RunSeconds(1);
    }
}
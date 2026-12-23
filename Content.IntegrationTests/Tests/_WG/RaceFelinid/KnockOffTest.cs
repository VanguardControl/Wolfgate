#nullable enable
using Content.Server._WG.RaceFelinid.KnockOff;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceFelinid;

/// <summary>Small things land on the next tile and hurt nobody. Drinks spill, and anything worse stays in its glass.</summary>
[TestFixture]
[TestOf(typeof(WGKnockOffSystem))]
public sealed class KnockOffTest
{
    [Test]
    public async Task OffTheTable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var knocking = entMan.System<WGKnockOffSystem>();
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var maps = entMan.System<SharedMapSystem>();

        EntityUid cat = default, human = default, water = default, acid = default;
        Entity<WGKnockOffComponent> knocker = default;
        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            FelinidTestKit.Place(entMan, grid, "Table", 2, 2);
            cat = FelinidTestKit.PlaceBody(entMan, grid, "MobFelinid", 1, 2);
            // Right where the glass comes down.
            human = FelinidTestKit.Place(entMan, grid, "MobHuman", 3, 2);
            knocker = (cat, entMan.GetComponent<WGKnockOffComponent>(cat));

            var floor = FelinidTestKit.Place(entMan, grid, "DrinkMug", 1, 1);
            var toolbox = FelinidTestKit.Place(entMan, grid, "ToolboxMechanical", 2, 2);
            var mouse = FelinidTestKit.Place(entMan, grid, "MobMouse", 2, 2);
            Assert.That(knocking.TryKnockOff(knocker, floor), Is.False, "knocked something off the floor");
            Assert.That(knocking.TryKnockOff(knocker, toolbox), Is.False, "knocked off something large");
            Assert.That(knocking.TryKnockOff(knocker, mouse), Is.False, "knocked off a living thing");

            water = Glass("Water");
            acid = Glass("SulfuricAcid");
            var harm = entMan.GetComponent<DamageableComponent>(human).TotalDamage;
            Assert.That(knocking.TryKnockOff(knocker, water), Is.True);
            Assert.That(knocking.TryKnockOff(knocker, acid), Is.False, "two in a row");
            Assert.That(entMan.GetComponent<DamageableComponent>(human).TotalDamage, Is.EqualTo(harm), "the glass hurt someone");
            Assert.That(HasPuddle(new Vector2i(3, 2)), Is.True, "nothing spilled beside the table");
        });
        await pair.RunSeconds(3.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(!entMan.EntityExists(water) || entMan.IsQueuedForDeletion(water), Is.True, "the glass didn't break");
            Assert.That(knocking.TryKnockOff(knocker, acid), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(acid), Is.True, "acid broke out of its glass");
            Assert.That(solutions.TryGetSolution(acid, "drink", out _, out var solution), Is.True);
            Assert.That(solution!.Volume, Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(TileOf(acid), Is.EqualTo(new Vector2i(3, 2)));
        });

        await pair.CleanReturnAsync();

        EntityUid Glass(string reagent)
        {
            var glass = FelinidTestKit.Place(entMan, grid, "DrinkGlass", 2, 2);
            Assert.That(solutions.TryGetSolution(glass, "drink", out var soln), Is.True);
            Assert.That(solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(10)), Is.True);
            return glass;
        }

        Vector2i TileOf(EntityUid uid)
        {
            return maps.TileIndicesFor(map.Grid, entMan.GetComponent<TransformComponent>(uid).Coordinates);
        }

        bool HasPuddle(Vector2i tile)
        {
            var anchored = maps.GetAnchoredEntities(map.Grid, tile);
            while (anchored.MoveNext(out var uid))
            {
                if (entMan.HasComponent<PuddleComponent>(uid.Value))
                    return true;
            }

            return false;
        }
    }
}

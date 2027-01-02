#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server.Explosion.EntitySystems;
using Content.Server._WG.Folding;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Folding;

/// <summary>What nobody is near is put away, and is back as it was before anybody sees it.</summary>
[TestFixture]
[TestOf(typeof(WGFoldSystem))]
public sealed class FoldTest
{
    private const string Wall = "WGCathedralWallOld", Rail = "WGCathedralRail";
    private const int Length = 120;

    [Test]
    public async Task PutAwayAndLaidAgain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var fold = ent.System<WGFoldSystem>();
        var maps = ent.System<SharedMapSystem>();
        var transform = ent.System<SharedTransformSystem>();
        var (map, grid) = (EntityUid.Invalid, EntityUid.Invalid);
        var pieces = new List<EntityUid>();
        var (hurt, named) = (EntityUid.Invalid, EntityUid.Invalid);

        // A long floor with a wall on every other tile of it, and rails that face every way.
        await server.WaitPost(() =>
        {
            map = maps.CreateMap(out var id);
            var made = maps.CreateGridEntity(id);
            grid = made;
            var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            maps.SetTiles(grid, made.Comp, Enumerable.Range(0, Length * 4).Select(i => (new Vector2i(i % Length, i / Length), floor)).ToList());
            for (var x = 0; x < Length; x += 2)
            {
                pieces.Add(ent.SpawnAttachedTo(Wall, new EntityCoordinates(grid, new Vector2(x + 0.5f, 0.5f))));
                pieces.Add(ent.SpawnAttachedTo(Rail, new EntityCoordinates(grid, new Vector2(x + 0.5f, 2.5f)), rotation: Angle.FromDegrees(90 * (x / 2 % 4))));
            }

            Assert.That(fold.IsPlain(Wall) && fold.IsPlain(Rail), Is.True, "These aren't plain.");
        });
        await pair.RunTicksSync(5);
        var before = await Laid();
        Assert.That(before, Has.Count.EqualTo(Length));

        await server.WaitPost(() =>
        {
            (hurt, named) = (pieces[0], pieces[2]);
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Structural");
            Assert.That(ent.System<DamageableSystem>().TryChangeDamage(hurt, new DamageSpecifier(blunt, 5), true), Is.Not.Null, "It can't be hurt.");
            ent.System<MetaDataSystem>().SetEntityName(named, "the first wall");
            fold.Take(grid, System.TimeSpan.Zero);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);

        // All of it goes but for what has been touched.
        await server.WaitAssertion(() =>
        {
            fold.PutAllAway(grid);
            Assert.That(fold.Count(grid), Is.EqualTo((0, Length - 2)));
            Assert.That(pieces.Where(piece => ent.EntityExists(piece)), Is.EquivalentTo(new[] { hurt, named }));
        });

        // Whoever comes near has all that they could see before they are there, and nothing far off.
        var viewer = await PlanetFixture.AttachViewer(pair, grid, new Vector2(10.5f, 0.5f));
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            var there = ent.GetComponent<TransformComponent>(grid).ChildCount;
            Assert.That(fold.Count(grid).Away, Is.InRange(Length / 2, Length - 30), $"{there} stand.");
            Assert.That(maps.GetAnchoredEntities(grid, ent.GetComponent<MapGridComponent>(grid), new Vector2i(10, 0)).MoveNext(out _), Is.False, "They are walled in.");
        });

        // A hull has what she might come down on, however far from everybody she is. What she stands on is only wanted once she has gone.
        var hull = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            var made = maps.CreateGridEntity(ent.GetComponent<TransformComponent>(map).MapID);
            hull = made;
            maps.SetTile(hull, made.Comp, Vector2i.Zero, new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            transform.SetWorldPosition(hull, new Vector2(100f, 6f));
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(maps.GetAnchoredEntities(grid, ent.GetComponent<MapGridComponent>(grid), new Vector2i(100, 0)).MoveNext(out _), Is.True, "She could land in a wall.");
            Assert.That(maps.GetAnchoredEntities(grid, ent.GetComponent<MapGridComponent>(grid), new Vector2i(70, 0)).MoveNext(out _), Is.False);
            ent.DeleteEntity(hull);
        });

        // Once they have moved that one is laid as well.
        await server.WaitPost(() => transform.SetCoordinates(viewer, new EntityCoordinates(grid, new Vector2(11.5f, 1.5f))));
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(maps.GetAnchoredEntities(grid, ent.GetComponent<MapGridComponent>(grid), new Vector2i(10, 0)).MoveNext(out _), Is.True, "There is a gap where they stood.");
            fold.SetEnabled(false);
            Assert.That(fold.Count(grid).Away, Is.Zero);
        });
        try
        {
            var after = await Laid();
            Assert.That(after, Is.EquivalentTo(before));
        }
        finally
        {
            await server.WaitPost(() => fold.SetEnabled(true));
        }

        await server.WaitPost(() => ent.DeleteEntity(map));
        await pair.CleanReturnAsync();

        async Task<List<string>> Laid()
        {
            var laid = new List<string>();
            await server.WaitPost(() =>
            {
                var children = ent.GetComponent<TransformComponent>(grid).ChildEnumerator;
                while (children.MoveNext(out var child))
                {
                    var xform = ent.GetComponent<TransformComponent>(child);
                    if (ent.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID is Wall or Rail)
                        laid.Add($"{ent.GetComponent<MetaDataComponent>(child).EntityPrototype!.ID} {xform.LocalPosition} {xform.LocalRotation.Degrees:0} {xform.Anchored} {string.Join(',', ent.GetComponents(child).Select(comp => comp.GetType().Name).Order())}");
                }
            });
            return laid;
        }
    }

    /// <summary>A bomb left behind goes off with nobody near: the walls round it stand again in time to be hurt, and no others.</summary>
    [Test]
    public async Task ABlastFindsTheWallsPutAway()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var ent = server.EntMan;
        var fold = ent.System<WGFoldSystem>();
        var maps = ent.System<SharedMapSystem>();
        var (map, grid) = (EntityUid.Invalid, EntityUid.Invalid);
        await server.WaitPost(() =>
        {
            map = maps.CreateMap(out var id);
            var made = maps.CreateGridEntity(id);
            grid = made;
            var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            maps.SetTiles(grid, made.Comp, Enumerable.Range(0, Length * 3).Select(i => (new Vector2i(i % Length, i / Length), floor)).ToList());
            for (var x = 0; x < Length; x++)
            {
                ent.SpawnAttachedTo(Wall, new EntityCoordinates(grid, new Vector2(x + 0.5f, 0.5f)));
            }
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => fold.Take(grid, System.TimeSpan.Zero));
        await PlanetFixture.RunWorldSeconds(pair, 1f);

        var round = new List<EntityUid>();
        await server.WaitAssertion(() =>
        {
            fold.PutAllAway(grid);
            Assert.That(fold.Count(grid), Is.EqualTo((0, Length)));
            ent.System<ExplosionSystem>().QueueExplosion(new EntityCoordinates(grid, new Vector2(60.5f, 1.5f)), "Default", 200f, 5f, 50f, null);
            round.AddRange(maps.GetAnchoredEntities(grid, ent.GetComponent<MapGridComponent>(grid), new Box2(57f, 0f, 64f, 1f)));
            Assert.That(round, Has.Count.GreaterThanOrEqualTo(7), "The walls round it are still put away.");
            Assert.That(fold.Count(grid).Away, Is.GreaterThan(Length / 2), "Walls far off were laid for it as well.");
        });

        var hurt = false;
        for (var tick = 0; tick < 300 && !hurt; tick++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => hurt = round.Any(wall => !ent.EntityExists(wall) || ent.GetComponent<DamageableComponent>(wall).TotalDamage > 0));
        }

        Assert.That(hurt, Is.True, "The blast did nothing to them.");
        await server.WaitPost(() => ent.DeleteEntity(map));
        await pair.CleanReturnAsync();
    }
}

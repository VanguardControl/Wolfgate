#nullable enable
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>Space cleanup's walk lists what it may delete, and leaves out planet ground, where nothing ever goes.</summary>
[TestFixture]
[TestOf(typeof(SpaceCleanupSystem))]
public sealed class SpaceCleanupWalkTest
{
    private const string Item = "Crowbar";

    [Test]
    public async Task PlanetGroundIsLeftOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cleanup = server.System<SpaceCleanupSystem>();
        var space = await pair.CreateTestMap();
        var planet = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // What makes a map a planet: its ground is a grid of its own.
            entMan.EnsureComponent<MapGridComponent>(planet.MapUid);

            var far = new Vector2(900f, 900f);
            var adrift = entMan.Spawn(Item, new MapCoordinates(far, space.MapId));
            var onDeck = entMan.SpawnAtPosition(Item, space.GridCoords);
            var onGround = entMan.SpawnAtPosition(Item, new EntityCoordinates(planet.MapUid, far));
            Assert.That(entMan.GetComponent<TransformComponent>(onDeck).ParentUid, Is.EqualTo(space.Grid.Owner), "Precondition: it lies on the deck.");

            var listed = cleanup.WGWalkAll();
            Assert.Multiple(() =>
            {
                Assert.That(listed, Has.Member(adrift), "The walk missed something adrift.");
                Assert.That(listed, Has.Member(onDeck), "The walk missed something loose on a deck.");
                Assert.That(listed, Has.No.Member(onGround), "The walk listed what lies on a planet.");

                // Leaving it out is only right as long as it could never go.
                Assert.That(cleanup.WGShouldEntityCleanup(adrift, 1f), Is.True);
                Assert.That(cleanup.WGShouldEntityCleanup(onGround, 1f), Is.False, "Something on planet ground can be deleted, so the walk has to list it.");
            });
        });

        await pair.CleanReturnAsync();
    }
}

#nullable enable
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>What breaks off a hull while she is between two levels.</summary>
[TestFixture]
[TestOf(typeof(CESharedZLevelsSystem))]
public sealed class TransitDebrisTest
{
    /// <summary>
    /// The server takes what lay on a lost tile out of the gap, and a client is told where it went. A client that moves it as well while it applies that
    /// state logs an error, and a logged error fails the test.
    /// </summary>
    [Test]
    public async Task OnlyTheServerMovesIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = (pair.Server, pair.Client);
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var lost = new Vector2i(1, 0);

        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        Entity<MapGridComponent> hull = new(default, default!);
        var (gap, sheet) = (EntityUid.Invalid, EntityUid.Invalid);
        await server.WaitAssertion(() =>
        {
            hull = maps.CreateGridEntity(entMan.GetComponent<MapComponent>(layers[1]).MapId);
            maps.SetTile(hull, hull.Comp, Vector2i.Zero, new Tile(1));
            maps.SetTile(hull, hull.Comp, lost, new Tile(1));
            Assert.That(server.System<CEZLevelsSystem>().TryEnterTransit((hull, hull.Comp), 0.9f), Is.True, "Precondition: the hull never left its layer.");
            gap = entMan.GetComponent<TransformComponent>(hull).MapUid!.Value;
            sheet = entMan.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(hull, new Vector2(1.5f, 0.5f)));
        });
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
            Assert.That(client.EntMan.GetComponent<TransformComponent>(pair.ToClientUid(sheet)).ParentUid, Is.EqualTo(pair.ToClientUid(hull))));

        // It is on its way as it comes loose, so the client is told of its next place as well.
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<CEZTransitMapComponent>(entMan.GetComponent<TransformComponent>(hull).MapUid), Is.True, "Precondition: she is down already.");
            maps.SetTile(hull, hull.Comp, lost, Tile.Empty);
            server.System<SharedPhysicsSystem>().SetLinearVelocity(sheet, new Vector2(6f, 0f));
        });
        await pair.RunTicksSync(10);

        EntityUid? on = null;
        await server.WaitAssertion(() =>
        {
            on = entMan.GetComponent<TransformComponent>(sheet).MapUid;
            Assert.That(on, Is.EqualTo(layers[0]).And.Not.EqualTo(gap));
        });
        await client.WaitAssertion(() =>
            Assert.That(client.EntMan.GetComponent<TransformComponent>(pair.ToClientUid(sheet)).MapUid, Is.EqualTo(pair.ToClientUid(on!.Value))));

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}

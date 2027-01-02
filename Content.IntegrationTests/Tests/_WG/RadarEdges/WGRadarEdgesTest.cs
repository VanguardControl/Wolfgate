#nullable enable
using System.Numerics;
using Content.Shared._Mono.GridEdgeMarker;
using Content.Shared._WG.RadarEdges;
using Robust.Server.GameObjects;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RadarEdges;

/// <summary>
/// A client knows the radar lines of a whole grid, the markers out of its view included, and hears of moved and
/// deleted ones.
/// </summary>
[TestFixture]
public sealed class WGRadarEdgesTest
{
    private const int Far = 120;

    [Test]
    public async Task ClientKnowsEveryEdge()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = pair;
        var testMap = await pair.CreateTestMap();
        var mapSys = server.EntMan.System<MapSystem>();
        var transform = server.EntMan.System<TransformSystem>();
        EntityUid marker = default;
        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, true));

        await server.WaitAssertion(() =>
        {
            testMap.Grid.Comp.CanSplit = false;
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            mapSys.SetTile(testMap.Grid, testMap.Grid.Comp, new Vector2i(Far, 0), plating);
            mapSys.SetTile(testMap.Grid, testMap.Grid.Comp, new Vector2i(Far + 1, 0), plating);

            var ghost = server.EntMan.SpawnAttachedTo("AdminObserver", testMap.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost);
            marker = server.EntMan.SpawnAttachedTo("RadarEdgeMarkerStraight",
                new EntityCoordinates(testMap.Grid, Far + 0.5f, 0.5f));
        });
        await pair.RunTicksSync(20);

        var grid = pair.ToClientUid(testMap.Grid);
        WGRadarEdgesComponent Edges() => client.EntMan.GetComponent<WGRadarEdgesComponent>(grid);

        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.EntityQuery<GridEdgeMarkerComponent>(true), Is.Empty, "The marker is out of view.");
            Assert.That(Edges().Edges, Is.EqualTo(new[]
            {
                new WGRadarEdge(new Vector2(Far + 1f, 1f), new Vector2(Far + 1f, 0f)),
            }));
        });

        var version = Edges().Version;
        await server.WaitPost(() =>
            transform.SetCoordinates(marker, new EntityCoordinates(testMap.Grid, Far + 1.5f, 0.5f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(Edges().Version, Is.GreaterThan(version), "Radars build the outline again.");
            Assert.That(Edges().Edges[0].Begin, Is.EqualTo(new Vector2(Far + 2f, 1f)));
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(marker));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Edges().Edges, Is.Empty));

        await pair.CleanReturnAsync();
    }
}

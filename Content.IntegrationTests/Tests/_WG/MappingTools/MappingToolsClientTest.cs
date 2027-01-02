#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.MappingTools;
using Content.Client._WG.Spawning;
using Content.Client.Decals;
using Content.Shared._WG.MappingTools;
using Content.Shared.Tag;
using Content.Shared.Wires;
using Robust.Client.GameObjects;
using Robust.Client.Input;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.MappingTools;

/// <summary>
/// The client half of the mapping tools: a right click with a decal chosen removes the decals under it, icons hold
/// every sprite layer, every diagonal wall counts as a wall for Hide Walls, walls dragged with their floor stay on the
/// grid, and a cable joins its neighbours before the server answers.
/// </summary>
[TestFixture]
public sealed class MappingToolsClientTest
{
    private static readonly ProtoId<TagPrototype> Wall = "Wall";
    private static readonly ProtoId<TagPrototype> Window = "Window";
    private static readonly ProtoId<TagPrototype> Diagonal = "Diagonal";

    [Test]
    public async Task RightClickErasesDecals()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = pair;
        var testMap = await pair.CreateTestMap();
        var decals = server.EntMan.System<Content.Server.Decals.DecalSystem>();
        var placing = client.EntMan.System<DecalPlacementSystem>();
        var input = client.EntMan.System<InputSystem>();
        var tools = client.EntMan.System<MappingToolsSystem>();
        var binds = client.ResolveDependency<IInputManager>().NetworkBindMap;
        var timing = client.ResolveDependency<IGameTiming>();
        int Count() => decals.GetDecalsInRange(testMap.Grid, new System.Numerics.Vector2(0.5f, 0.5f)).Count;

        await server.WaitAssertion(() =>
        {
            var ghost = server.EntMan.SpawnAttachedTo("AdminObserver", testMap.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost);
            Assert.That(decals.TryAddDecal("Bot", new EntityCoordinates(testMap.Grid, 0, 0), out _), Is.True);
            Assert.That(decals.TryAddDecal("Dirt", new EntityCoordinates(testMap.Grid, 0, 0), out _, zIndex: 5), Is.True);
            Assert.That(Count(), Is.EqualTo(2));
        });
        await pair.RunTicksSync(20);

        var grid = pair.ToClientUid(testMap.Grid);
        var function = EngineKeyFunctions.EditorCancelPlace;
        async Task Press(BoundKeyState state)
        {
            await client.WaitPost(() => input.HandleInputCommand(client.Session, function,
                new ClientFullInputCmdMessage(timing.CurTick, timing.TickFraction, binds.KeyFunctionID(function))
                {
                    State = state,
                    Coordinates = new EntityCoordinates(grid, 0.5f, 0.5f),
                }));
        }

        await client.WaitAssertion(() =>
        {
            Assert.That(tools.DecalsInCell(grid, Vector2i.Zero), Is.EqualTo(new List<string> { "Dirt", "Bot" }),
                "The Erase list names the decals of a cell, topmost first.");
            placing.UpdateDecalInfo("Bot", Color.White, 0f, true, 0, false);
            placing.SetActive(true);
        });
        await Press(BoundKeyState.Down);
        await Press(BoundKeyState.Up);
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() => Assert.That(Count(), Is.Zero, "The right click removes the cell's decals."));

        await client.WaitPost(() => placing.SetActive(false));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task IconsHoldEveryLayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var icons = client.EntMan.System<WGEntityIconSystem>();
        await client.WaitAssertion(() =>
        {
            var before = client.EntMan.EntityCount;
            Assert.Multiple(() =>
            {
                foreach (var id in MappingToolsPipeDevices.Ids)
                {
                    Assert.That(icons.Get(id)?.Layers, Is.Not.Null.And.Not.Empty, id);
                }

                foreach (var id in new[] { "GasPressurePump", "GasVentPump", "GasVentScrubber", "GasFilter" })
                {
                    Assert.That(icons.Get(id)!.Layers, Has.Count.GreaterThan(1), $"{id} is more than its pipe stub.");
                }

                Assert.That(icons.Get("WallReinforced")!.Layers, Has.Count.EqualTo(1), "A wall keeps its own icon.");
                Assert.That(icons.Get("WGNoSuchPrototype"), Is.Null);
                Assert.That(client.EntMan.EntityCount, Is.EqualTo(before), "No dummy stays behind.");
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MovedWallsStayOnTheirGrid()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = pair;
        var testMap = await pair.CreateTestMap();
        var mapSys = server.System<SharedMapSystem>();
        var tools = server.System<Content.Server._WG.MappingTools.MappingToolsSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var walls = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            var ghost = server.EntMan.SpawnAttachedTo("AdminObserver", testMap.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost);
            testMap.Grid.Comp.CanSplit = false;
            for (var x = 0; x < 3; x++)
            {
                mapSys.SetTile(testMap.Grid, testMap.Grid.Comp, new Vector2i(x, 3), new Tile(tileDefs["Plating"].TileId));
                walls.Add(server.EntMan.SpawnAttachedTo("WallReinforced", new EntityCoordinates(testMap.Grid, x + 0.5f, 3.5f)));
                walls.Add(server.EntMan.SpawnAttachedTo("AirAlarm", new EntityCoordinates(testMap.Grid, x + 0.5f, 3.5f)));
            }
        });
        await pair.RunTicksSync(20);

        var selection = new MappingSelection
        {
            Grid = server.EntMan.GetNetEntity(testMap.Grid),
            Area = new Box2i(0, 3, 3, 4),
        };

        async Task AssertSameOnClient(string when)
        {
            await pair.RunTicksSync(10);
            await client.WaitAssertion(() => Assert.Multiple(() =>
            {
                foreach (var wall in walls)
                {
                    var theirs = client.EntMan.GetComponent<TransformComponent>(pair.ToClientUid(wall));
                    var ours = server.EntMan.GetComponent<TransformComponent>(wall);
                    Assert.That(theirs.ParentUid, Is.EqualTo(pair.ToClientUid(testMap.Grid)), when);
                    Assert.That(theirs.Anchored, Is.EqualTo(ours.Anchored), when);
                    Assert.That(theirs.LocalPosition, Is.EqualTo(ours.LocalPosition), when);
                }
            }));
        }

        // The floor goes along, so the client sees the cells under the walls empty.
        await server.WaitPost(() => tools.Move(pair.Player!, selection, new Vector2i(0, 2), 0));
        await AssertSameOnClient("moved");
        await server.WaitPost(() => tools.StepHistory(pair.Player!, redo: false));
        await AssertSameOnClient("moved back");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PredictedCableJoinsItsNeighbour()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = pair;
        var testMap = await pair.CreateTestMap();
        var mapSys = server.System<SharedMapSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid placed = default;
        await server.WaitPost(() =>
        {
            mapSys.SetTile(testMap.Grid, testMap.Grid.Comp, new Vector2i(1, 0), new Tile(tileDefs["Plating"].TileId));
            placed = server.EntMan.SpawnAttachedTo("CableApcExtension", new EntityCoordinates(testMap.Grid, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var appearance = client.EntMan.System<AppearanceSystem>();
            WireVisDirFlags Joined(EntityUid uid) =>
                appearance.TryGetData(uid, WireVisVisuals.ConnectedMask, out WireVisDirFlags mask) ? mask : WireVisDirFlags.None;

            var next = new EntityCoordinates(pair.ToClientUid(testMap.Grid), 1.5f, 0.5f);
            var other = client.EntMan.SpawnAttachedTo("CableMV", next);
            Assert.That(Joined(other), Is.EqualTo(WireVisDirFlags.None), "Another voltage doesn't join.");

            var predicted = client.EntMan.SpawnAttachedTo("CableApcExtension", next);
            Assert.Multiple(() =>
            {
                Assert.That(Joined(predicted), Is.EqualTo(WireVisDirFlags.West));
                Assert.That(Joined(pair.ToClientUid(placed)), Is.EqualTo(WireVisDirFlags.East));
            });
            client.EntMan.DeleteEntity(predicted);
            client.EntMan.DeleteEntity(other);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DiagonalWallsAreWalls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var tags = server.System<TagSystem>();
            var missing = new List<string>();
            foreach (var prototype in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.Abstract || !prototype.TryComp(out TagComponent? tag, server.EntMan.ComponentFactory) ||
                    !tags.HasTag(tag, Diagonal) || tags.HasTag(tag, Window) || tags.HasTag(tag, Wall) ||
                    !prototype.ID.Contains("Wall"))
                {
                    continue;
                }

                missing.Add(prototype.ID);
            }

            Assert.That(missing.Order(), Is.Empty, "Hide Walls goes by the Wall tag.");
        });
        await pair.CleanReturnAsync();
    }
}

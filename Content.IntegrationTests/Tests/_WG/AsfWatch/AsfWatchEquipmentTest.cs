#nullable enable
using System.Linq;
using Content.Server._WG.LazyParts;
using Content.Server.Construction.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.AsfWatch;
using Content.Shared.CartridgeLoader;
using Content.Shared.Construction.Components;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.AsfWatch;

/// <summary>Checks the equipment a mapper places on Lantern before the watch service is available.</summary>
[TestFixture]
public sealed class AsfWatchEquipmentTest
{
    /// <summary>Fresh desks contain their own boards, have bound controls and cannot pilot the station.</summary>
    [Test]
    public async Task DesksSpawnWithMatchingBoardsAndBoundInterfaces()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        var maps = em.System<SharedMapSystem>();
        var containers = em.System<SharedContainerSystem>();
        var ui = em.System<SharedUserInterfaceSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            for (var x = -1; x <= 5; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(map.Grid, map.Grid, new Vector2i(x, y), map.Tile.Tile);

            EntityUid PlaceDesk(string deskId, string boardId, int x)
            {
                var desk = em.SpawnAttachedTo(deskId, new EntityCoordinates(map.Grid, x + 0.5f, 0.5f));
                Assert.That(em.GetComponent<TransformComponent>(desk).Anchored, Is.True, deskId);
                Assert.That(em.GetComponent<ComputerComponent>(desk).BoardPrototype, Is.EqualTo(boardId), deskId);
                Assert.That(em.HasComponent<ShuttleConsoleComponent>(desk), Is.False, deskId);

                var key = em.GetComponent<ActivatableUIComponent>(desk).Key;
                Assert.That(key, Is.Not.Null, deskId);
                Assert.That(ui.HasUi(desk, key!), Is.True, deskId);

                em.System<WGLazyPartsSystem>().Make(desk); // A fresh computer's board waits as data until asked for.
                var boards = containers.GetContainer(desk, "board").ContainedEntities;
                Assert.That(boards, Has.Count.EqualTo(1), deskId);
                var board = boards.Single();
                Assert.That(em.GetComponent<MetaDataComponent>(board).EntityPrototype?.ID, Is.EqualTo(boardId), deskId);
                Assert.That(em.GetComponent<ComputerBoardComponent>(board).Prototype, Is.EqualTo(deskId), boardId);
                return desk;
            }

            var console = PlaceDesk("WGAsfWatchConsole", "WGAsfWatchConsoleBoard", 0);
            Assert.That(em.HasComponent<RadarConsoleComponent>(console), Is.True);
            Assert.That(em.GetComponent<ActivatableUIComponent>(console).Key, Is.EqualTo(RadarConsoleUiKey.Key));
            var table = PlaceDesk("WGAsfWatchChartTable", "WGAsfWatchChartBoard", 4);
            Assert.That(em.GetComponent<ActivatableUIComponent>(table).Key, Is.EqualTo(WGAsfWatchChartUiKey.Key));
            Assert.That(em.HasComponent<RadarConsoleComponent>(table), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The logbook accepts writing and the watch PDA can host cartridges.</summary>
    [Test]
    public async Task PortableEquipmentRetainsItsNativeFunctions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var book = em.SpawnAttachedTo("WGAsfWatchLogbook", map.GridCoords);
            var paper = em.GetComponent<PaperComponent>(book);
            Assert.That(paper.EditingDisabled, Is.False);
            Assert.That(paper.ContentSize, Is.GreaterThan(paper.Content.Length));
            Assert.That(em.System<SharedUserInterfaceSystem>().HasUi(book, PaperComponent.PaperUiKey.Key), Is.True);

            var clasp = em.GetComponent<ItemToggleComponent>(book);
            Assert.That(clasp.OnUse || clasp.OnActivate, Is.False);
            Assert.That(clasp.OnAltUse, Is.True);
            var toggle = em.System<ItemToggleSystem>();
            Assert.That(toggle.TryActivate((book, clasp), predicted: false), Is.True);
            Assert.That(clasp.Activated, Is.True);
            Assert.That(toggle.TryDeactivate((book, clasp), predicted: false), Is.True);
            Assert.That(clasp.Activated, Is.False);

            var pda = em.SpawnAttachedTo("WGAsfWatchPDA", map.GridCoords);
            Assert.That(em.GetComponent<PdaComponent>(pda).ContainedId, Is.Null,
                "A loose watch PDA must not come with anyone's credentials.");
            Assert.That(em.HasComponent<CartridgeLoaderComponent>(pda), Is.True);
            Assert.That(em.System<SharedUserInterfaceSystem>().HasUi(pda, PdaUiKey.Key), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}

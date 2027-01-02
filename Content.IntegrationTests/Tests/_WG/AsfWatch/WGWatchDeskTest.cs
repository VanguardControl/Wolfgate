#nullable enable
using System.Linq;
using Content.Client._WG.AsfWatch;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.AsfWatch;
using Content.Server._WG.LazyParts;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Paper;
using Content.Shared.PDA;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.AsfWatch;

/// <summary>Both corner desks share the instruments. Only the ASF desk offers Lantern's register.</summary>
[TestFixture]
public sealed class WGWatchDeskTest : InteractionTest
{
    private const string Cradle = "wgWatchDeskPda";

    /// <summary>Check the two physical arms, the matching board and an empty, removable PDA slot.</summary>
    [TestCase("WGAsfWatchDesk", true)]
    [TestCase("WGPdvWatchDesk", false)]
    public async Task CornerDeskHardware(string prototype, bool lantern)
    {
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            for (var x = 1; x <= 2; x++)
            for (var y = 0; y <= 1; y++)
                maps.SetTile(MapData.Grid, MapData.Grid.Comp, new Vector2i(x, y), MapData.Tile.Tile);

            var desk = SEntMan.SpawnAttachedTo(prototype, new EntityCoordinates(MapData.Grid, 1.5f, 0.5f));
            Assert.That(SEntMan.GetComponent<TransformComponent>(desk).Anchored);
            Assert.That(SEntMan.HasComponent<RadarConsoleComponent>(desk));
            Assert.That(SEntMan.HasComponent<ShuttleConsoleComponent>(desk), Is.False);
            Assert.That(SEntMan.HasComponent<WGWatchTerminalComponent>(desk), Is.EqualTo(lantern));
            Assert.That(SEntMan.GetComponent<ActivatableUIComponent>(desk).Key, Is.EqualTo(RadarConsoleUiKey.Key));
            var paper = SEntMan.GetComponent<PaperComponent>(desk);
            Assert.That(paper.EditingDisabled, Is.False);
            Assert.That(paper.ContentSize, Is.GreaterThan(paper.Content.Length));

            var fixtures = SEntMan.System<FixtureSystem>();
            Assert.That(fixtures.GetFixtureCount(desk), Is.EqualTo(2));
            var upright = fixtures.GetFixtureOrNull(desk, "fix1")!;
            var wing = fixtures.GetFixtureOrNull(desk, "fix2")!;
            var left = upright.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, 0);
            var top = wing.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, 0);
            Assert.That(left.Contains(0, 0) && left.Contains(0, 1) && top.Contains(1, 1));
            var seat = new Box2(0.5f, -0.5f, 1.5f, 0.5f);
            Assert.That(left.Intersects(seat) || top.Intersects(seat), Is.False);

            var containers = SEntMan.System<SharedContainerSystem>();
            var boardId = prototype + "Board";
            SEntMan.System<WGLazyPartsSystem>().Make(desk); // A fresh computer's board waits as data until asked for.
            Assert.That(SEntMan.GetComponent<ComputerComponent>(desk).BoardPrototype, Is.EqualTo(boardId));
            var board = containers.GetContainer(desk, "board").ContainedEntities.Single();
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(board).EntityPrototype?.ID, Is.EqualTo(boardId));
            Assert.That(SEntMan.GetComponent<ComputerBoardComponent>(board).Prototype, Is.EqualTo(prototype));

            var slots = SEntMan.System<ItemSlotsSystem>();
            Assert.That(containers.GetContainer(desk, Cradle).ContainedEntities, Is.Empty);
            var pen = SEntMan.SpawnAttachedTo("Pen", MapData.GridCoords);
            Assert.That(slots.TryInsert(desk, Cradle, pen, null), Is.False);
            var handset = SEntMan.SpawnAttachedTo("WGAsfWatchPDA", MapData.GridCoords);
            Assert.That(slots.TryInsert(desk, Cradle, handset, null));
            Assert.That(slots.GetItemOrNull(desk, Cradle), Is.EqualTo(handset));
            Assert.That(slots.TryEject(desk, Cradle, null, out var returned));
            Assert.That(returned, Is.EqualTo(handset));
            Assert.That(SEntMan.GetComponent<PdaComponent>(handset).ContainedId, Is.Null);
            Assert.That(slots.GetItemOrNull(desk, Cradle), Is.Null);
        });
    }

    /// <summary>The first crowbar turns the desk into a frame and leaves the PDA on the floor.</summary>
    [TestCase("WGAsfWatchDesk")]
    [TestCase("WGPdvWatchDesk")]
    public async Task ACrowbarHandsThePdaBack(string prototype)
    {
        await StartDeconstruction(prototype);
        EntityUid handset = default;
        await Server.WaitAssertion(() =>
        {
            handset = SEntMan.SpawnAttachedTo("WGAsfWatchPDA", MapData.GridCoords);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(STarget!.Value, Cradle, handset, null));
        });
        await InteractUsing(Pry);
        AssertPrototype("ComputerFrame");
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(handset), "The PDA was deleted with the desk.");
            Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(handset), Is.False);
        });
    }

    /// <summary>Open the native watch face, switch to the plot and open the desk's separate paper volume.</summary>
    [TestCase("WGAsfWatchDesk")]
    [TestCase("WGPdvWatchDesk")]
    public async Task CornerDeskWindows(string prototype)
    {
        await SpawnTarget(prototype);
        var desk = STarget!.Value;
        var ui = SEntMan.System<SharedUserInterfaceSystem>();
        await Server.WaitPost(() =>
        {
            SEntMan.GetComponent<ApcPowerReceiverComponent>(desk).NeedsPower = false;
            ui.OpenUi(desk, RadarConsoleUiKey.Key, SPlayer);
        });
        await RunTicks(10);
        var watch = GetWindow<WGWatchWindow>();
        await Client.WaitAssertion(() =>
        {
            Assert.That(watch.Scanner, Is.Not.Null);
            Assert.That(watch.IsVanguard, Is.EqualTo(prototype == "WGPdvWatchDesk"));
            Assert.That(watch.IsChart, Is.False);
            watch.Select(true);
            Assert.That(watch.IsChart);
            watch.Select(false);
            Assert.That(watch.IsChart, Is.False);
        });
        await Server.WaitPost(() => ui.CloseUi(desk, RadarConsoleUiKey.Key, SPlayer));
        await RunTicks(5);
        Assert.That(TryFindWindow<WGWatchWindow>(out _), Is.False);
        await Server.WaitPost(() => ui.OpenUi(desk, PaperComponent.PaperUiKey.Key, SPlayer));
        await RunTicks(10);
        Assert.That(GetWindow<WGWatchPaperWindow>().IsOpen);
        Assert.That(TryFindWindow<WGWatchWindow>(out _), Is.False);
        await Server.WaitPost(() => ui.CloseUi(desk, PaperComponent.PaperUiKey.Key, SPlayer));
        await RunTicks(5);
        Assert.That(TryFindWindow<WGWatchPaperWindow>(out _), Is.False);
    }
}

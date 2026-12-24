#nullable enable
using System.Numerics;
using System.Linq;
using Content.Server.Silicons.Borgs;
using Content.Shared.APC;
using Content.Shared._Mono.Shipyard;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>
/// A cyborg works electrical machinery within its wireless range and line of sight, but not machinery on a locked
/// ship it has no access to. Guest access and unrestricted ships admit it.
/// </summary>
[TestFixture]
public sealed class BorgRemoteInteractionTest
{
    private const string Borg = "BorgChassisEngineer";
    private const string Cell = "PowerCellHigh";
    private const string Apc = "APCBasic";

    private static EntityUid SpawnBorg(IEntityManager entMan, TestMapData map, float x)
    {
        var containers = entMan.System<SharedContainerSystem>();
        var borg = entMan.SpawnAttachedTo(Borg, new EntityCoordinates(map.Grid.Owner, x, 0.5f));
        var cell = entMan.SpawnAttachedTo(Cell, new EntityCoordinates(map.Grid.Owner, x, 0.5f));
        containers.Insert(cell, containers.GetContainer(borg, "cell_slot"), force: true);
        entMan.EnsureComponent<WGBorgSs13ModeComponent>(borg).Enabled = true;
        entMan.System<BorgSystem>().WgInitializeSs13Mode(borg);
        return borg;
    }

    [Test]
    public async Task RemoteUseRespectsRangeAndLineOfSight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 1; x <= 10; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var remote = entMan.System<WGBorgRemoteInteractionSystem>();
            var borg = SpawnBorg(entMan, map, 0.5f);
            var near = entMan.SpawnAttachedTo(Apc, new EntityCoordinates(map.Grid.Owner, 5.5f, 0.5f));
            var far = entMan.SpawnAttachedTo(Apc, new EntityCoordinates(map.Grid.Owner, 9.5f, 0.5f));

            Assert.That(remote.CanRemoteUse(borg, near), Is.True, "The cyborg could not reach an APC in view range.");
            Assert.That(remote.CanRemoteUse(borg, far), Is.False, "The cyborg reached an APC past its view range.");

            var interaction = entMan.System<SharedInteractionSystem>();
            Assert.That(interaction.InteractionActivate(borg, near), Is.True,
                "The cyborg could not activate an APC in view range.");

            entMan.DeleteEntity(borg);
            entMan.DeleteEntity(near);
            entMan.DeleteEntity(far);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RemoteClickWithEmptyGripperActivatesMachineAndStillPicksUpItems()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 1; x <= 6; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var borgs = entMan.System<BorgSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var ui = entMan.System<SharedUserInterfaceSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var borg = SpawnBorg(entMan, map, 0.5f);
            var apc = entMan.SpawnAttachedTo(Apc, new EntityCoordinates(map.Grid.Owner, 4.5f, 0.5f));
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            var gripper = tray.Entries.First(e => e.Droppable && e.Prototype == "PowerCellSmallPrinted" && e.Item != null);
            Assert.That(borgs.TrySelectTrayItem(borg, gripper.Module, gripper.Index, true, gripper.Item), Is.True);
            var handComp = entMan.GetComponent<HandsComponent>(borg);
            Assert.That(hands.TryDrop(borg, handComp.ActiveHand!, checkActionBlocker: false, handsComp: handComp), Is.True);
            var placeholder = handComp.ActiveHandEntity;
            Assert.That(placeholder, Is.Not.Null);
            Assert.That(entMan.HasComponent<HandPlaceholderComponent>(placeholder!.Value), Is.True,
                "The active hand was not an empty gripper placeholder.");

            var apcCoords = entMan.GetComponent<TransformComponent>(apc).Coordinates;
            Assert.That(interaction.InteractUsing(borg, placeholder.Value, apc, apcCoords,
                checkCanInteract: false, checkCanUse: false), Is.True);
            Assert.That(ui.IsUiOpen(apc, ApcUiKey.Key, borg), Is.True,
                "Clicking a remote machine with an empty gripper did not activate it.");

            var cell = entMan.SpawnAttachedTo("PowerCellSmallPrinted", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var cellCoords = entMan.GetComponent<TransformComponent>(cell).Coordinates;
            Assert.That(interaction.InteractUsing(borg, placeholder.Value, cell, cellCoords,
                checkCanInteract: false, checkCanUse: false), Is.True);
            Assert.That(hands.IsHolding(borg, cell), Is.True, "An empty gripper stopped picking up items.");

            entMan.DeleteEntity(cell);
            entMan.DeleteEntity(apc);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RemoteUseRespectsShipAccess()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 1; x <= 8; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var remote = entMan.System<WGBorgRemoteInteractionSystem>();
            var borg = SpawnBorg(entMan, map, 0.5f);
            var apc = entMan.SpawnAttachedTo(Apc, new EntityCoordinates(map.Grid.Owner, 4.5f, 0.5f));
            var ship = entMan.EnsureComponent<WGShipAccessComponent>(map.Grid.Owner);
            ship.Locked = true;
            ship.Mode = WGShipAccessMode.Private;

            Assert.That(remote.CanRemoteUse(borg, apc), Is.False,
                "A cyborg worked machinery on a locked ship it has no access to.");

            ship.Locked = false;
            Assert.That(remote.CanRemoteUse(borg, apc), Is.True,
                "An unlocked ship still blocked the cyborg.");

            ship.Locked = true;
            var guest = entMan.EnsureComponent<ShipGuestAccessComponent>(map.Grid.Owner);
            guest.GuestCyborgs.Add(borg);
            Assert.That(remote.CanRemoteUse(borg, apc), Is.True, "A ship guest could not use the machinery.");
            guest.GuestCyborgs.Remove(borg);

            ship.Mode = WGShipAccessMode.Public;
            Assert.That(remote.CanRemoteUse(borg, apc), Is.True, "A public ship blocked the cyborg.");

            // Another ship's machinery is still out of reach while that ship is locked.
            var other = maps.CreateGridEntity(map.MapId);
            entMan.System<SharedTransformSystem>().SetCoordinates(other, new EntityCoordinates(map.MapUid, new Vector2(2f, 8f)));
            maps.SetTile(other.Owner, other.Comp, Vector2i.Zero, map.Tile.Tile);
            var foreignApc = entMan.SpawnAttachedTo(Apc, new EntityCoordinates(other.Owner, 0.5f, 0.5f));
            // Put the borg near the foreign grid's APC to test access rather than range.
            entMan.System<SharedTransformSystem>().SetCoordinates(borg, new EntityCoordinates(other.Owner, 1.5f, 0.5f));
            var foreignShip = entMan.EnsureComponent<WGShipAccessComponent>(other.Owner);
            foreignShip.Locked = true;
            Assert.That(remote.CanRemoteUse(borg, foreignApc), Is.False,
                "A cyborg worked another locked ship's machinery.");
            foreignShip.Locked = false;
            Assert.That(remote.CanRemoteUse(borg, foreignApc), Is.True,
                "An unlocked foreign ship still blocked the cyborg.");

            entMan.DeleteEntity(foreignApc);
            entMan.DeleteEntity(other.Owner);
            entMan.DeleteEntity(apc);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }
}

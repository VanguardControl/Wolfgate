#nullable enable
using System.Linq;
using Content.Client.PDA;
using Content.Client._WG.Cyborgs;
using Content.Server._WG.Cyborgs;
using Content.Server.Silicons.Borgs;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared._NF.Interaction.Components;
using Content.Shared.PDA;
using Content.Shared.Players;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>
/// The SS13-style module tray: installed modules fill the tray, at most three slots are active, stale items cannot
/// be selected after their module is removed, and upgrades add, replace and restore equipment.
/// </summary>
[TestFixture]
public sealed class BorgModuleTrayTest
{
    private const string Engineer = "BorgChassisEngineer";
    private const string Medical = "BorgChassisMedical";
    private const string Mining = "BorgChassisMining";
    private const string Cell = "PowerCellHigh";
    private const string ToolModule = "BorgModuleTool";
    private const string MiningModule = "BorgModuleMining";
    private const string ConstructionModule = "BorgModuleConstruction";

    private static EntityUid SpawnBorg(IEntityManager entMan, TestMapData map, string proto)
    {
        var containers = entMan.System<SharedContainerSystem>();
        var borg = entMan.SpawnAttachedTo(proto, map.GridCoords);
        var cell = entMan.SpawnAttachedTo(Cell, map.GridCoords);
        containers.Insert(cell, containers.GetContainer(borg, "cell_slot"), force: true);
        entMan.EnsureComponent<WGBorgSs13ModeComponent>(borg).Enabled = true;
        entMan.System<BorgSystem>().WgInitializeSs13Mode(borg);
        return borg;
    }

    private static string Proto(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty;
    }

    [Test]
    public async Task ModeToggleIsReadOnSpawnAndLockedUntilNextSpawn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var minds = entMan.System<SharedMindSystem>();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);

        await client.WaitPost(() => client.CfgMan.SetCVar(WolfgateCVars.BorgSs13Mode, false));

        EntityUid firstBorg = default;
        await server.WaitPost(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            firstBorg = entMan.SpawnAttachedTo(Engineer, map.GridCoords);
            var cell = entMan.SpawnAttachedTo(Cell, map.GridCoords);
            containers.Insert(cell, containers.GetContainer(firstBorg, "cell_slot"), force: true);
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, firstBorg);
        });
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<WGBorgSs13ModeComponent>(firstBorg, out var mode) && !mode.Enabled, Is.True,
                "The default mode should be the stock cyborg behavior.");
            Assert.That(entMan.HasComponent<BorgModuleTrayComponent>(firstBorg), Is.False,
                "A stock cyborg should have no module tray.");
            var hands = entMan.GetComponent<HandsComponent>(firstBorg);
            Assert.That(hands.SortedHands.Any(name => name.StartsWith(BorgSystem.WgSlotHandPrefix)), Is.False,
                "A stock cyborg should have its per-module hands, not three module slots.");
            Assert.That(hands.Count, Is.GreaterThan(3),
                "A stock cyborg should have the stock per-module hands.");
            Assert.That(entMan.GetComponent<IntrinsicUIComponent>(firstBorg).UIs.ContainsKey(PdaUiKey.Key), Is.True,
                "The stock cyborg should keep its PDA action.");
        });

        // Turning the option on in game does not change a chassis that already spawned.
        await client.WaitPost(() => client.CfgMan.SetCVar(WolfgateCVars.BorgSs13Mode, true));
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGBorgSs13ModeComponent>(firstBorg).Enabled, Is.False,
                "Changing the option in game changed the current cyborg.");
            Assert.That(entMan.HasComponent<BorgModuleTrayComponent>(firstBorg), Is.False);
        });

        EntityUid secondBorg = default;
        await server.WaitPost(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            secondBorg = entMan.SpawnAttachedTo(Engineer, map.GridCoords);
            var cell = entMan.SpawnAttachedTo(Cell, map.GridCoords);
            containers.Insert(cell, containers.GetContainer(secondBorg, "cell_slot"), force: true);
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, secondBorg);
        });
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGBorgSs13ModeComponent>(secondBorg).Enabled, Is.True,
                "A new spawn did not read the enabled option.");
            Assert.That(entMan.HasComponent<WGBorgRemoteInteractionComponent>(secondBorg), Is.True,
                "The SS13-mode cyborg did not get the wireless machinery component.");
            Assert.That(entMan.HasComponent<BorgModuleTrayComponent>(secondBorg), Is.True,
                "The SS13-mode cyborg has no module tray.");
            var secondHands = entMan.GetComponent<HandsComponent>(secondBorg);
            Assert.That(secondHands.Count, Is.EqualTo(3),
                "The SS13-mode cyborg did not replace its stock hands with three module slots.");
            Assert.That(secondHands.SortedHands.All(name => name.StartsWith(BorgSystem.WgSlotHandPrefix)), Is.True);
            Assert.That(entMan.GetComponent<IntrinsicUIComponent>(secondBorg).UIs.ContainsKey(PdaUiKey.Key), Is.False,
                "The SS13 HUD should replace the old PDA action.");
        });

        await server.WaitPost(() => minds.WipeMind(session.ContentData()?.Mind));
        await pair.RunTicksSync(5);
        await client.WaitPost(() => client.CfgMan.SetCVar(WolfgateCVars.BorgSs13Mode, false));
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(firstBorg);
            entMan.DeleteEntity(secondBorg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InstalledModulesFillTrayAndSlotsStayAtThree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var borg = SpawnBorg(entMan, map, Engineer);
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            Assert.That(tray.MaxSlots, Is.EqualTo(3));
            Assert.That(tray.Slots, Has.Count.EqualTo(3));
            Assert.That(tray.Entries.Any(e => e.Prototype == "Crowbar"), Is.True, "The tool module did not fill the tray.");
            Assert.That(tray.Entries.Any(e => e.Prototype == "WGSheetSteelBorg"), Is.True, "The construction module did not fill the tray.");

            var module = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
                .Single(m => Proto(entMan, m) == ToolModule);
            var toolEntries = tray.Entries.Where(e => e.Module == module && e.Item != null).ToList();
            Assert.That(toolEntries.Count, Is.GreaterThanOrEqualTo(4), "The tool module should provide several items.");

            foreach (var entry in toolEntries.Take(3))
                Assert.That(borgs.TrySelectTrayItem(borg, entry.Module, entry.Index, entry.Droppable, entry.Item), Is.True);

            Assert.That(borgs.TrySelectTrayItem(borg, toolEntries[3].Module, toolEntries[3].Index,
                toolEntries[3].Droppable, toolEntries[3].Item), Is.False, "A fourth module slot became active.");
            Assert.That(tray.Slots.Count(slot => slot != null), Is.EqualTo(3),
                "The cyborg did not have exactly three active module slots.");
            Assert.That(tray.Slots.Distinct().Count(slot => slot != null), Is.EqualTo(3),
                "A module slot was filled with a duplicate item.");
            Assert.That(entMan.GetComponent<HandsComponent>(borg).ActiveHandEntity, Is.EqualTo(toolEntries[2].Item),
                "A rejected tray selection changed the active hand.");

            Assert.That(borgs.TryClearTraySlot(borg, 0), Is.True);
            Assert.That(borgs.TrySelectTrayItem(borg, toolEntries[3].Module, toolEntries[3].Index,
                toolEntries[3].Droppable, toolEntries[3].Item), Is.True, "Clearing a slot did not free it.");
            Assert.That(entMan.GetComponent<HandsComponent>(borg).ActiveHandEntity, Is.EqualTo(toolEntries[3].Item));

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CyborgUsesThreeSlotHands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var handsSystem = entMan.System<SharedHandsSystem>();
            var borg = SpawnBorg(entMan, map, Engineer);
            borgs.InstallAllModules(borg);

            var hands = entMan.GetComponent<HandsComponent>(borg);
            Assert.That(hands.Count, Is.EqualTo(3), "A cyborg should have exactly three module slot hands.");
            Assert.That(hands.SortedHands.Count, Is.EqualTo(3));
            Assert.That(hands.SortedHands.All(name => name.StartsWith(BorgSystem.WgSlotHandPrefix)), Is.True,
                "The cyborg kept old per-module hands alongside its module slots.");
            Assert.That(handsSystem.EnumerateHeld(borg).Count(), Is.EqualTo(1),
                "Selecting the first module should only fill one slot, not put every module item in hands.");

            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            var construction = entMan.GetComponent<BorgChassisComponent>(borg).ModuleContainer.ContainedEntities
                .Single(m => Proto(entMan, m) == ConstructionModule);
            var steel = tray.Entries.First(e => e.Module == construction && e.Prototype == "WGSheetSteelBorg");
            Assert.That(borgs.TrySelectTrayItem(borg, steel.Module, steel.Index, steel.Droppable, steel.Item), Is.True);
            Assert.That(handsSystem.EnumerateHeld(borg).Count(), Is.EqualTo(2),
                "Selecting a second tray entry should fill a second slot only.");
            Assert.That(handsSystem.IsHolding(borg, steel.Item!.Value), Is.True,
                "The selected tray item was not put in a module slot hand.");

            var intrinsic = entMan.GetComponent<IntrinsicUIComponent>(borg);
            Assert.That(intrinsic.UIs.ContainsKey(BorgUiKey.Key), Is.False,
                "The tray action should be gone; the HUD tray icon replaces it.");

            Assert.That(borgs.TryClearTraySlot(borg, 1), Is.True);
            Assert.That(handsSystem.EnumerateHeld(borg).Count(), Is.EqualTo(1),
                "Storing a module item did not empty its slot hand.");
            Assert.That(hands.Count, Is.EqualTo(3), "Storing an item removed a module slot hand.");
            Assert.That(borgs.TrySelectTrayItem(borg, steel.Module, steel.Index, steel.Droppable, steel.Item), Is.True,
                "A stored item could not be selected again from the tray.");
            Assert.That(handsSystem.EnumerateHeld(borg).Count(), Is.EqualTo(2));

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TrayShowsOnCyborgHudWithoutWindow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var minds = entMan.System<SharedMindSystem>();
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);

        EntityUid borg = default;
        await server.WaitPost(() =>
        {
            borg = SpawnBorg(entMan, map, Engineer);
            entMan.System<BorgSystem>().InstallAllModules(borg);
            minds.WipeMind(session.ContentData()?.Mind);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, borg);
        });
        await pair.RunTicksSync(15);

        await client.WaitAssertion(() =>
        {
            var clientBorg = client.EntMan.GetEntity(entMan.GetNetEntity(borg));
            Assert.That(client.EntMan.System<SharedUserInterfaceSystem>()
                .TryGetOpenUi<Content.Client.Silicons.Borgs.BorgBoundUserInterface>(clientBorg, BorgUiKey.Key, out _), Is.False,
                "The tray opened as a separate window instead of living on the HUD.");

            var hudSystem = client.EntMan.System<WGBorgHudClientSystem>();
            Assert.That(hudSystem.Hud, Is.Not.Null, "The cyborg HUD was not created.");
            var hud = hudSystem.Hud!;
            Assert.That(hud.Visible, Is.True);
            Assert.That(hud.SlotButtonCount, Is.EqualTo(3), "The HUD did not show three module slot buttons.");
            Assert.That(hud.ModelIconState, Is.EqualTo("engineer"), "The HUD did not use the cyborg model icon.");
            Assert.That(hud.TrayItemCount, Is.GreaterThan(0), "The HUD tray was not filled from the modules.");
            var barCenter = hud.BottomBarPosition.X + hud.BottomBarSize.X / 2f;
            Assert.That(barCenter, Is.EqualTo(hud.Width / 2f).Within(1f),
                $"The cyborg HUD row is not centered: hud {hud.Size}, bar {hud.BottomBarPosition}+{hud.BottomBarSize}.");
            Assert.That(hud.TrayOpen, Is.False, "The equipment tray should start closed.");
            hud.ToggleTray();
            Assert.That(hud.TrayOpen, Is.True, "The tray icon did not open the equipment tray.");
            hud.ToggleTray();
            Assert.That(hud.TrayOpen, Is.False, "The tray icon did not close the equipment tray.");

            var entries = hudSystem.State!.Tray.Where(e => e.Item.IsValid()).Take(2).ToList();
            Assert.That(entries, Has.Count.EqualTo(2), "The HUD state did not carry two selectable tray entries.");
            hudSystem.Select(entries[0].Module, entries[0].Index, entries[0].Droppable);
            hudSystem.Select(entries[1].Module, entries[1].Index, entries[1].Droppable);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            var hands = entMan.GetComponent<HandsComponent>(borg);
            Assert.That(tray.Slots.Count(slot => slot != null), Is.EqualTo(2),
                "Selecting two HUD tray entries did not fill two module slots.");
            Assert.That(hands.ActiveHandEntity, Is.EqualTo(tray.Slots[1]),
                "The last HUD tray selection was not the active module slot.");
        });

        await client.WaitAssertion(() =>
        {
            var hudSystem = client.EntMan.System<WGBorgHudClientSystem>();
            hudSystem.ActivateSlot(0);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            var hands = entMan.GetComponent<HandsComponent>(borg);
            Assert.That(hands.ActiveHandEntity, Is.EqualTo(tray.Slots[0]),
                "Clicking the first HUD module slot did not make it the active hand.");
        });

        await client.WaitAssertion(() =>
        {
            var hudSystem = client.EntMan.System<WGBorgHudClientSystem>();
            hudSystem.StoreActive();
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            Assert.That(tray.Slots[0], Is.Null, "The HUD store button did not empty the active module slot.");
            Assert.That(tray.Slots.Count(slot => slot != null), Is.EqualTo(1));
        });

        await client.WaitAssertion(() =>
        {
            var hudSystem = client.EntMan.System<WGBorgHudClientSystem>();
            hudSystem.OpenPda();
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var clientBorg = client.EntMan.GetEntity(entMan.GetNetEntity(borg));
            Assert.That(client.EntMan.System<SharedUserInterfaceSystem>()
                .TryGetOpenUi<PdaBoundUserInterface>(clientBorg, PdaUiKey.Key, out _), Is.True,
                "The HUD modular interface button did not open the cyborg's PDA.");
        });

        await server.WaitPost(() => minds.WipeMind(session.ContentData()?.Mind));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.System<WGBorgHudClientSystem>().Hud, Is.Null,
                "The cyborg HUD stayed on screen after leaving the chassis.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RemovingModuleRemovesItsTrayItemsAndStaleSelectionFails()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var borg = SpawnBorg(entMan, map, Engineer);
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var component = entMan.GetComponent<BorgChassisComponent>(borg);
            var module = component.ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == ToolModule);
            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            var entry = tray.Entries.First(e => e.Module == module && e.Item != null);
            Assert.That(borgs.TrySelectTrayItem(borg, module, entry.Index, entry.Droppable, entry.Item), Is.True);
            var item = entry.Item!.Value;

            Assert.That(containers.Remove(module, component.ModuleContainer), Is.True);
            borgs.RefreshModuleTray(borg);

            Assert.That(tray.Entries.Any(e => e.Module == module), Is.False,
                "A removed module's equipment stayed in the tray.");
            Assert.That(entMan.System<SharedHandsSystem>().IsHolding(borg, item), Is.False,
                "An item from a removed module stayed in a hand.");
            Assert.That(borgs.TrySelectTrayItem(borg, item), Is.False,
                "A stale tray item from a removed module was selected.");
            Assert.That(borgs.WgIsProvidedItemAvailable(borg, item), Is.False);

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UpgradeAddsReplacesAndRestoresEquipment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var borg = SpawnBorg(entMan, map, Mining);
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var component = entMan.GetComponent<BorgChassisComponent>(borg);
            var mining = component.ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == MiningModule);
            var itemComp = entMan.GetComponent<ItemBorgModuleComponent>(mining);
            var dropComp = entMan.GetComponent<DroppableBorgModuleComponent>(mining);
            var originalFixed = itemComp.Items.ToList();
            var originalDrop = dropComp.Items.Select(spec => spec.Id.ToString()).ToList();

            var diamond = entMan.SpawnAttachedTo("BorgUpgradeDiamondDrill", map.GridCoords);
            Assert.That(borgs.CanInstallUpgrade(borg, diamond), Is.True);
            Assert.That(borgs.TryInstallUpgrade(borg, diamond), Is.True);
            Assert.That(itemComp.Items, Does.Contain("MiningDrillDiamond"));
            Assert.That(itemComp.Items, Does.Not.Contain("MiningDrill"));
            Assert.That(itemComp.Items, Does.Not.Contain("Shovel"));
            Assert.That(entMan.GetComponent<BorgModuleTrayComponent>(borg).Entries.Any(e => e.Prototype == "MiningDrillDiamond"), Is.True);

            Assert.That(borgs.TryInstallUpgrade(borg, diamond), Is.False, "A duplicate upgrade was installed.");
            Assert.That(borgs.TryRemoveUpgrade(borg, diamond), Is.True);
            Assert.That(itemComp.Items, Is.EquivalentTo(originalFixed), "Removing the upgrade did not restore the fixed items.");

            var soh = entMan.SpawnAttachedTo("BorgUpgradeSoh", map.GridCoords);
            Assert.That(borgs.TryInstallUpgrade(borg, soh), Is.True);
            Assert.That(dropComp.Items.Select(spec => spec.Id.ToString()), Does.Contain("OreBagOfHolding"));
            Assert.That(dropComp.Items.Select(spec => spec.Id.ToString()), Does.Not.Contain("OreBag"));
            Assert.That(borgs.TryRemoveUpgrade(borg, soh), Is.True);
            Assert.That(dropComp.Items.Select(spec => spec.Id.ToString()), Is.EquivalentTo(originalDrop),
                "Removing the droppable upgrade did not restore the original definitions.");
            Assert.That(dropComp.Items.Count, Is.EqualTo(originalDrop.Count));

            entMan.DeleteEntity(borg);
            entMan.DeleteEntity(diamond);
            entMan.DeleteEntity(soh);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TrayUiFollowsModuleAndUpgradeChanges()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var ui = entMan.System<UserInterfaceSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var borg = SpawnBorg(entMan, map, Engineer);
            var viewer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            borgs.InstallAllModules(borg);
            ui.OpenUi(borg, BorgUiKey.Key, viewer);
            Assert.That(ui.TryGetUiState<BorgBuiState>(borg, BorgUiKey.Key, out var state), Is.True);
            Assert.That(state!.TraySlotCount, Is.EqualTo(3));
            Assert.That(state.TraySlots, Has.Count.EqualTo(3));
            var entry = state.Tray.First(e => e.Prototype == "Crowbar" && e.Item.IsValid());
            ui.RaiseUiMessage(borg, BorgUiKey.Key, new BorgSelectTrayItemBuiMessage(entry.Module, entry.Index, entry.Item, entry.Droppable)
            {
                Actor = viewer,
            });
            var crowbar = entMan.GetEntity(entry.Item);
            Assert.That(entMan.GetComponent<HandsComponent>(borg).ActiveHandEntity, Is.EqualTo(crowbar),
                "Selecting a tray entry from the cyborg window did not set the active hand.");
            Assert.That(ui.TryGetUiState<BorgBuiState>(borg, BorgUiKey.Key, out state), Is.True);
            Assert.That(state!.TraySlotPrototypes, Does.Contain("Crowbar"),
                "The client window was not told which icon to draw in the loaded slot.");

            var component = entMan.GetComponent<BorgChassisComponent>(borg);
            var construction = component.ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == ConstructionModule);
            Assert.That(containers.Remove(construction, component.ModuleContainer), Is.True);
            Assert.That(ui.TryGetUiState<BorgBuiState>(borg, BorgUiKey.Key, out state), Is.True);
            Assert.That(state!.Tray.Any(e => e.Prototype == "WGSheetSteelBorg"), Is.False,
                "The window kept showing equipment from a removed module.");

            var upgrade = entMan.SpawnAttachedTo("BorgUpgradeDiamondDrill", map.GridCoords);
            Assert.That(borgs.TryInstallUpgrade(borg, upgrade), Is.False,
                "An engineering cyborg accepted a mining upgrade.");
            var welder = entMan.SpawnAttachedTo("BorgUpgradeWelder", map.GridCoords);
            Assert.That(borgs.TryInstallUpgrade(borg, welder), Is.True);
            Assert.That(ui.TryGetUiState<BorgBuiState>(borg, BorgUiKey.Key, out state), Is.True);
            Assert.That(state!.Upgrades, Has.Count.EqualTo(1), "The window did not show the installed upgrade.");
            Assert.That(borgs.TryRemoveUpgrade(borg, welder), Is.True);
            Assert.That(ui.TryGetUiState<BorgBuiState>(borg, BorgUiKey.Key, out state), Is.True);
            Assert.That(state!.Upgrades, Is.Empty, "The window kept showing a removed upgrade.");

            ui.CloseUi(borg, BorgUiKey.Key, viewer);
            entMan.DeleteEntity(viewer);
            entMan.DeleteEntity(welder);
            entMan.DeleteEntity(upgrade);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UpgradeWhileModuleActiveAndPowerCycle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var borg = SpawnBorg(entMan, map, Mining);
            borgs.InstallAllModules(borg);
            var component = entMan.GetComponent<BorgChassisComponent>(borg);
            var mining = component.ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == MiningModule);
            borgs.UnselectModule(borg);
            borgs.SelectModule(borg, mining);
            Assert.That(component.SelectedModule, Is.EqualTo(mining));

            var hands = entMan.System<SharedHandsSystem>();
            var active = entMan.GetComponent<HandsComponent>(borg).ActiveHandEntity;
            Assert.That(active, Is.Not.Null);
            Assert.That(Proto(entMan, active!.Value), Is.EqualTo("MiningDrill"));

            var diamond = entMan.SpawnAttachedTo("BorgUpgradeDiamondDrill", map.GridCoords);
            Assert.That(borgs.TryInstallUpgrade(borg, diamond), Is.True);
            Assert.That(component.SelectedModule, Is.EqualTo(mining), "The active module was lost applying an upgrade.");
            active = entMan.GetComponent<HandsComponent>(borg).ActiveHandEntity;
            Assert.That(active, Is.Not.Null);
            Assert.That(Proto(entMan, active!.Value), Is.EqualTo("MiningDrillDiamond"),
                "The upgraded tool was not the active tool.");
            Assert.That(hands.EnumerateHeld(borg).Count(ent => Proto(entMan, ent) == "MiningDrill"), Is.Zero,
                "The old tool was left in a hand.");

            borgs.DisableAllModules(borg);
            Assert.That(borgs.GetTrayItems(borg), Is.Empty, "Modules powered off but still filled the tray.");
            borgs.InstallAllModules(borg);
            Assert.That(borgs.GetTrayItems(borg).Any(e => e.Prototype == "MiningDrillDiamond"), Is.True,
                "The upgrade was lost on reactivation.");

            Assert.That(borgs.TryRemoveUpgrade(borg, diamond), Is.True);
            Assert.That(entMan.GetComponent<ItemBorgModuleComponent>(mining).Items, Does.Contain("MiningDrill"));
            Assert.That(entMan.GetComponent<ItemBorgModuleComponent>(mining).Items, Does.Not.Contain("MiningDrillDiamond"));
            Assert.That(hands.EnumerateHeld(borg).Count(ent => Proto(entMan, ent) == "MiningDrillDiamond"), Is.Zero,
                "The upgraded tool stayed in a hand after removing the upgrade.");

            entMan.DeleteEntity(diamond);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DroppingSlotItemsStowsFixedAndMarksGripperDropsUnavailable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var handsSystem = entMan.System<SharedHandsSystem>();
            var borg = SpawnBorg(entMan, map, Engineer);
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var component = entMan.GetComponent<BorgChassisComponent>(borg);
            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            var crowbar = tray.Entries.First(e => !e.Droppable && e.Prototype == "Crowbar" && e.Item != null);
            Assert.That(borgs.TrySelectTrayItem(borg, crowbar.Module, crowbar.Index, crowbar.Droppable, crowbar.Item), Is.True);

            Assert.That(borgs.WgTryDropActiveSlot(borg), Is.True,
                "Q did not stow a fixed module item back into its module.");
            Assert.That(tray.Slots.All(slot => slot != crowbar.Item || slot == null), Is.True);
            var crowbarAfter = tray.Entries.First(e => e.Module == crowbar.Module &&
                e.Index == crowbar.Index && e.Droppable == crowbar.Droppable);
            Assert.That(crowbarAfter.Item, Is.Not.Null, "The stowed crowbar disappeared from the tray.");
            Assert.That(entMan.System<SharedContainerSystem>()
                .TryGetContainingContainer(crowbarAfter.Item!.Value, out var container) &&
                container.Owner == crowbar.Module, Is.True, "The stowed crowbar did not return to its module.");

            var gripper = tray.Entries.First(e => e.Droppable && e.Item != null);
            var gripperIndex = gripper.Index;
            var gripperModule = gripper.Module;
            Assert.That(borgs.TrySelectTrayItem(borg, gripperModule, gripperIndex, true, gripper.Item), Is.True,
                "A gripper item could not be loaded into a module slot.");
            var hands = entMan.GetComponent<HandsComponent>(borg);
            var hand = hands.ActiveHand!;
            var dropped = hand.HeldEntity;
            Assert.That(dropped, Is.Not.Null);
            Assert.That(borgs.WgTryDropActiveSlot(borg), Is.False,
                "Q should keep letting gripper items drop out onto the floor.");

            Assert.That(handsSystem.TryDrop(borg, hand, checkActionBlocker: false, handsComp: hands), Is.True,
                "The gripper item could not be dropped.");
            borgs.RefreshModuleTray(borg);

            var state = new BorgBuiState(0f, false);
            borgs.WgPopulateBorgUi(borg, component, state);
            var droppedState = state.Tray.FirstOrDefault(e =>
                entMan.GetEntity(e.Module) == gripperModule && e.Index == gripperIndex && e.Droppable);
            Assert.That(droppedState, Is.Not.Null);
            Assert.That(droppedState!.Available, Is.False,
                "An item dropped out of a gripper slot still looks available in the tray.");
            Assert.That(state.TraySlotAvailable.Any(available => !available), Is.True,
                "The slot that dropped its item did not report itself as missing the item.");
            Assert.That(borgs.TrySelectTrayItem(borg, gripperModule, gripperIndex, true), Is.True,
                "The dropped gripper entry did not offer its empty gripper hand.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DroppedGripperItemSurvivesUpgradeReinstallWithoutDuplicate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        static int CountProto(IEntityManager entities, string proto)
        {
            var count = 0;
            var query = entities.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == proto)
                    count++;
            }

            return count;
        }

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var handsSystem = entMan.System<SharedHandsSystem>();
            var borg = SpawnBorg(entMan, map, Mining);
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var component = entMan.GetComponent<BorgChassisComponent>(borg);
            var mining = component.ModuleContainer.ContainedEntities.Single(m => Proto(entMan, m) == MiningModule);
            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);

            var soh = entMan.SpawnAttachedTo("BorgUpgradeSoh", map.GridCoords);
            Assert.That(borgs.TryInstallUpgrade(borg, soh), Is.True);
            var upgraded = tray.Entries.First(e => e.Module == mining && e.Prototype == "OreBagOfHolding");
            Assert.That(borgs.TrySelectTrayItem(borg, upgraded.Module, upgraded.Index, true, upgraded.Item), Is.True);
            var hands = entMan.GetComponent<HandsComponent>(borg);
            Assert.That(handsSystem.TryDrop(borg, hands.ActiveHand!, checkActionBlocker: false, handsComp: hands), Is.True);
            Assert.That(hands.ActiveHandEntity, Is.Not.Null);
            Assert.That(entMan.HasComponent<HandPlaceholderComponent>(hands.ActiveHandEntity!.Value), Is.True,
                "Dropping the gripper item did not leave its empty hand placeholder.");

            Assert.That(borgs.TryRemoveUpgrade(borg, soh), Is.True);
            Assert.That(tray.Entries.First(e => e.Module == mining && e.Droppable).Prototype, Is.EqualTo("OreBag"));
            Assert.That(CountProto(entMan, "OreBag"), Is.Zero,
                "Removing the upgrade replaced a dropped gripper item.");
            Assert.That(CountProto(entMan, "OreBagOfHolding"), Is.EqualTo(1),
                "Removing the upgrade duplicated the dropped bag.");

            Assert.That(borgs.TryInstallUpgrade(borg, soh), Is.True);
            Assert.That(CountProto(entMan, "OreBag"), Is.Zero);
            Assert.That(CountProto(entMan, "OreBagOfHolding"), Is.EqualTo(1),
                "Reinstalling the upgrade spawned a second upgraded bag.");

            entMan.DeleteEntity(soh);
            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TrayDedupesSharedToolsAndShowsStackStock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var borg = SpawnBorg(entMan, map, Engineer);
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            Assert.That(tray.Entries.Count(e => !e.Droppable && e.Prototype == "Wirecutter"), Is.EqualTo(1),
                "The engineering cyborg still lists wirecutters once per module.");
            Assert.That(tray.Entries.Count(e => !e.Droppable && e.Prototype == "Crowbar"), Is.EqualTo(1));

            var state = new BorgBuiState(0f, false);
            borgs.WgPopulateBorgUi(borg, entMan.GetComponent<BorgChassisComponent>(borg), state);
            var steel = state.Tray.Single(e => e.Prototype == "WGSheetSteelBorg");
            Assert.That(steel.StackCount, Is.EqualTo(15), "The tray did not show the construction module's steel stock.");
            Assert.That(steel.Refillable, Is.True, "Refillable steel was not marked as such.");
            var plasteel = state.Tray.Single(e => e.Prototype == "WGSheetPlasteelBorg");
            Assert.That(plasteel.StackCount, Is.EqualTo(10), "The tray did not show the one-off plasteel stock.");
            Assert.That(plasteel.Refillable, Is.False, "Plasteel should not claim to refill from the cell.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SwapHandsAlsoSwapsActiveModuleSlot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var borg = SpawnBorg(entMan, map, Engineer);
            borgs.InstallAllModules(borg);
            borgs.RefreshModuleTray(borg);

            var tray = entMan.GetComponent<BorgModuleTrayComponent>(borg);
            var hands = entMan.GetComponent<HandsComponent>(borg);
            var first = tray.Entries.First(e => !e.Droppable && e.Item != null);
            Assert.That(borgs.TrySelectTrayItem(borg, first.Module, first.Index, first.Droppable, first.Item), Is.True);
            var initialHand = hands.ActiveHand?.Name;
            Assert.That(initialHand, Is.Not.Null);
            Assert.That(hands.ActiveHand?.Name, Is.EqualTo(BorgSystem.WgSlotHandName(tray.ActiveSlot)));

            Assert.That(borgs.WgTrySwapHands(borg, 1), Is.True);
            Assert.That(hands.ActiveHand?.Name, Is.Not.EqualTo(initialHand), "Swap hands did not move to another module slot.");
            Assert.That(hands.ActiveHand?.Name, Is.EqualTo(BorgSystem.WgSlotHandName(tray.ActiveSlot)),
                "The HUD active module slot did not follow the swapped hand.");

            Assert.That(borgs.WgTrySwapHands(borg, -1), Is.True);
            Assert.That(hands.ActiveHand?.Name, Is.EqualTo(initialHand),
                "Swapping hands back did not return to the original module slot.");

            var targetSlot = (tray.ActiveSlot + 1) % tray.MaxSlots;
            var handsSystem = entMan.System<SharedHandsSystem>();
            Assert.That(handsSystem.TrySetActiveHand(borg, BorgSystem.WgSlotHandName(targetSlot), hands), Is.True);
            Assert.That(tray.ActiveSlot, Is.EqualTo(targetSlot),
                "The HUD active module slot did not follow a direct active hand change.");

            entMan.DeleteEntity(borg);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UpgradeAddsItemAndRespectsModel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var borgs = entMan.System<BorgSystem>();
            var medical = SpawnBorg(entMan, map, Medical);
            var module = entMan.SpawnAttachedTo("BorgModuleAdvancedTreatment", map.GridCoords);
            borgs.InsertModule((medical, entMan.GetComponent<BorgChassisComponent>(medical)), module);
            borgs.InstallAllModules(medical);
            var treatment = entMan.GetComponent<BorgChassisComponent>(medical).ModuleContainer.ContainedEntities
                .Single(m => Proto(entMan, m) == "BorgModuleAdvancedTreatment");
            var dropComp = entMan.GetComponent<DroppableBorgModuleComponent>(treatment);
            var originalCount = dropComp.Items.Count;

            var miningUpgrade = entMan.SpawnAttachedTo("BorgUpgradeDiamondDrill", map.GridCoords);
            Assert.That(borgs.CanInstallUpgrade(medical, miningUpgrade), Is.False,
                "A mining upgrade fit a medical cyborg.");
            Assert.That(borgs.TryInstallUpgrade(medical, miningUpgrade), Is.False);

            var extraBeaker = entMan.SpawnAttachedTo("BorgUpgradeBeakerStorage", map.GridCoords);
            Assert.That(borgs.TryInstallUpgrade(medical, extraBeaker), Is.True);
            Assert.That(dropComp.Items.Count, Is.EqualTo(originalCount + 1));
            Assert.That(dropComp.Items.Count(spec => spec.Id.ToString() == "Beaker"), Is.EqualTo(5));
            Assert.That(entMan.GetComponent<BorgModuleTrayComponent>(medical).Entries.Count(e =>
                e.Module == treatment && e.Prototype == "Beaker" && e.Droppable), Is.EqualTo(5));

            Assert.That(borgs.TryRemoveUpgrade(medical, extraBeaker), Is.True);
            Assert.That(dropComp.Items.Count, Is.EqualTo(originalCount));

            entMan.DeleteEntity(medical);
            entMan.DeleteEntity(miningUpgrade);
            entMan.DeleteEntity(extraBeaker);
        });

        await pair.CleanReturnAsync();
    }
}

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.Options.UI.Tabs;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.VerbMenu;
using Content.Client._WG.WithinReach;
using Content.Client._WG.WithinReach.UI;
using Content.Client.Administration.Managers;
using Content.Client.ContextMenu.UI;
using Content.Client.UserInterface.Screens;
using Content.Client.Verbs;
using Content.Client.Verbs.UI;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Storage.Controls;
using Content.Server._WG.WithinReach;
using Content.Server.Administration.Managers;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.VerbMenu;
using Content.Shared._WG.WithinReach;
using Content.Shared.CCVar;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.IdentityManagement;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.WithinReach;

/// <summary>The Within Reach window itself: when it opens, where it stands, and how much of a big pile it draws.</summary>
[TestOf(typeof(WGWithinReachUIController))]
public sealed class WGWithinReachWindowTest : WGReachTestBase
{
    private IConfigurationManager Config => Client.ResolveDependency<IConfigurationManager>();
    private WGWithinReachUIController Reach => UiMan.GetUIController<WGWithinReachUIController>();

    private ContextMenuUIController Context => UiMan.GetUIController<ContextMenuUIController>();

    /// <summary>Makes the player an active admin, or one who is de-adminned or no admin at all.</summary>
    private async Task SetAdmin(bool active)
    {
        var admins = Server.ResolveDependency<IAdminManager>();
        await Server.WaitPost(() =>
        {
            if (!active)
            {
                if (admins.IsAdmin(ServerSession))
                    admins.DeAdmin(ServerSession);
            }
            else if (admins.IsAdmin(ServerSession, includeDeAdmin: true))
                admins.ReAdmin(ServerSession);
            else
                admins.PromoteHost(ServerSession);
        });
        var client = Client.ResolveDependency<IClientAdminManager>();
        await WaitFor(Client, () => client.IsActive() == active, active ? "the client to be an active admin" : "the client to be no active admin");
    }

    /// <summary>Waits until the open window shows rows and has kept its place and size for three ticks.</summary>
    private async Task WaitForLayout()
    {
        var last = default(UIBox2);
        var still = 0;
        await WaitFor(Client, () =>
        {
            if (Reach.Window is not { IsOpen: true } window || !window.Items.Shown.Any() || !window.GlobalRect.Equals(last))
            {
                still = 0;
                last = Reach.Window?.GlobalRect ?? default;
                return false;
            }

            return ++still >= 3;
        }, "the window to be laid out");
    }

    /// <summary>
    /// Turns the client's field of view off or on again. A headless client has no view, and without this every right-click
    /// is outside it and finds nothing.
    /// </summary>
    private async Task SetFov(bool on)
    {
        await Client.WaitPost(() => Client.ResolveDependency<IEyeManager>().CurrentEye.DrawFov = on);
    }

    /// <summary>Right-clicks the pile with the key itself, and checks that either the window or the list opens.</summary>
    private async Task RightClick(bool window, string why, float x = 0.66f)
    {
        await SetKey(EngineKeyFunctions.UseSecondary, BoundKeyState.Down, SEntMan.GetNetCoordinates(At(x, 0.1f)));
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Reach.IsOpen, Is.EqualTo(window), $"The window, for {why}");
            Assert.That(Context.RootMenu.Visible, Is.EqualTo(!window), $"The list, for {why}");
        }));
        await SetKey(EngineKeyFunctions.UseSecondary, BoundKeyState.Up, SEntMan.GetNetCoordinates(At(x, 0.1f)));
        await RunTicks(3);
    }

    private async Task CloseAll()
    {
        await Client.WaitPost(() =>
        {
            Context.Close();
            Reach.Close();
        });
    }

    /// <summary>A right-click opens the window from the set number of things on, and leaves smaller piles to the list.</summary>
    [Test]
    public async Task OpensForAPile()
    {
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SetAdmin(false);
        await SpawnMany(Item, 7, 0.6f);
        await Spawn("MobHuman", 0.6f, 0.3f);
        await RunTicks(5);
        try
        {
            await SetFov(false);
            await RightClick(window: false, "seven things and a person");
            await CloseAll();

            await Spawn(Item, 0.6f);
            await RunTicks(5);
            await RightClick(window: true, "eight things");
            await Client.WaitAssertion(() => Assert.That(Reach.Rows.Count, Is.EqualTo(8)));
            await CloseAll();

            await Client.WaitPost(() => Config.SetCVar(WGVerbMenuCVars.Classic, true));
            await RightClick(window: false, "a player with the classic menu");
            await CloseAll();
            await Client.WaitPost(() => Config.SetCVar(WGVerbMenuCVars.Classic, false));

            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.Threshold, WGWithinReachCVars.Never));
            await RightClick(window: false, "a player who never wants the window");
        }
        finally
        {
            await CloseAll();
            await SetFov(true);
            await Client.WaitPost(() => Config.SetCVar(WGVerbMenuCVars.Classic, false));
            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.Threshold, WGWithinReachCVars.Threshold.DefaultValue));
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>
    /// A right-click at the edge of a pile, which hits less than the number of things, opens the window for the whole pile.
    /// </summary>
    [Test]
    public async Task OpensAtTheEdgeOfAPile()
    {
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SetAdmin(false);
        await SpawnMany(Item, 10, 0.6f);
        try
        {
            await SetFov(false);
            var hit = 0;
            await Client.WaitPost(() =>
            {
                var at = Client.System<SharedTransformSystem>().ToMapCoordinates(CEntMan.GetCoordinates(SEntMan.GetNetCoordinates(At(1.3f, 0.1f))));
                if (Client.System<VerbSystem>().TryGetEntityMenuEntities(at, out var entities))
                    hit = entities.Count;
            });
            Assert.That(hit, Is.GreaterThan(0).And.LessThan(8), "The click isn't at the edge of the pile.");
            await RightClick(window: true, "the edge of a pile", 1.3f);
        }
        finally
        {
            await CloseAll();
            await SetFov(true);
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>The spot that was clicked goes along with a ship that flies on, so the window stays and keeps its things.</summary>
    [Test]
    public async Task SpotGoesWithTheShip([Values(WGReachWhere.AboveHands, WGReachWhere.Pointer)] WGReachWhere where)
    {
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SetAdmin(false);
        var pile = await SpawnMany(Item, 9, 0.6f);
        try
        {
            await SetFov(false);
            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.Where, (int) where));
            await RightClick(window: true, "a pile on a ship");

            await Server.WaitAssertion(() =>
            {
                var grid = MapData.Grid.Owner;
                Assert.That(pile.Append(SPlayer).Select(uid => SEntMan.GetComponent<TransformComponent>(uid).ParentUid), Is.All.EqualTo(grid),
                    "Not all of it is aboard, so this tests nothing.");
                Transform.SetWorldPosition(grid, Transform.GetWorldPosition(grid) + new System.Numerics.Vector2(6f, 4f));
            });
            await RunTicks(15);

            await Client.WaitAssertion(() =>
            {
                Reach.FrameUpdate(new FrameEventArgs(1f));
                Assert.That(Reach.IsOpen, "The ship left the window behind.");
                Assert.That(CReach.SpotCount, Is.EqualTo(9), "The ship left the spot behind.");
            });
        }
        finally
        {
            await CloseAll();
            await SetFov(true);
            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.Where, WGWithinReachCVars.Where.DefaultValue));
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>
    /// What isn't an item has a button with its name. Past six, one more says how many are left and opens the full list.
    /// </summary>
    [Test]
    public async Task MachinesAtTheSpotCanBeFound()
    {
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SetAdmin(false);
        await SpawnMany(Item, 9, 0.6f);
        EntityUid fan = default;
        for (var i = 0; i < 8; i++)
        {
            fan = await Spawn("AtmosDeviceFanDirectional", 0.6f);
        }

        await RunTicks(5);
        try
        {
            await SetFov(false);
            await RightClick(window: true, "a pile on eight fans");
            await WaitForLayout();

            Button? more = null;
            await Client.WaitAssertion(() =>
            {
                var window = Reach.Window!;
                var name = WGVerbMenuSystem.Title(CEntMan.GetComponent<MetaDataComponent>(ToClient(fan)).EntityName);
                var names = Descendants(window).OfType<Label>().Where(label => label.Text == name).ToList();

                // The player's own button takes one of the six, should the click have hit them.
                Assert.That(names, Has.Count.EqualTo(Reach.Others.Contains(CPlayer) ? 5 : 6));
                Assert.That(names.All(label => label.Width > 0), "A button shows no name.");

                var left = Loc.GetString("wg-within-reach-more", ("count", Reach.Others.Count - 6));
                more = Descendants(window).OfType<Button>().SingleOrDefault(button => button.Text == left);
                Assert.That(more, Is.Not.Null, "Nothing says that there are more.");
            });
            await ClickControl(more!);
            await Client.WaitAssertion(() => Assert.That(Context.RootMenu.Visible, "The button didn't open the full list."));
        }
        finally
        {
            await CloseAll();
            await SetFov(true);
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>A construction ghost is built by a click in the list, so a right-click on one gets the list, pile or not.</summary>
    [Test]
    public async Task AGhostUnderAPileGetsTheList()
    {
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SetAdmin(false);
        await SpawnMany(Item, 9, 0.6f);
        try
        {
            await SetFov(false);
            await RightClick(window: true, "a pile");
            await CloseAll();

            await Client.WaitAssertion(() =>
            {
                var girder = Client.ResolveDependency<IPrototypeManager>().Index<ConstructionPrototype>("Girder");
                var at = CEntMan.GetCoordinates(SEntMan.GetNetCoordinates(At(0.6f)));
                Assert.That(CConSys.TrySpawnGhost(girder, at, Direction.South, out _), "No ghost was placed.");
            });
            await RunTicks(5);
            await RightClick(window: false, "a construction ghost in a pile");
        }
        finally
        {
            await CloseAll();
            await Client.WaitPost(() => CConSys.ClearAllGhosts());
            await SetFov(true);
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>
    /// A right-click on a pile one stands in gives one a button of one's own, first in the row. With something in hand it
    /// uses that on oneself, as the list does, and with an empty hand it opens one's menu.
    /// </summary>
    [Test]
    public async Task YourOwnButtonComesFirst()
    {
        const string slot = "wg-test-slot";
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SetAdmin(false);
        await SpawnMany(Item, 9, 0f);

        // Takes what is used on the player, so a use shows.
        await Server.WaitPost(() => Server.System<ItemSlotsSystem>().AddItemSlot(SPlayer, slot, new ItemSlot()));
        var held = SEntMan.GetEntity(await PlaceInHands(Item));
        await RunTicks(5);
        try
        {
            await SetFov(false);
            await RightClick(window: true, "a pile underfoot", 0.1f);
            await WaitForLayout();

            ContainerButton? own = null;
            await Client.WaitAssertion(() =>
            {
                Assert.That(Reach.Others.FirstOrDefault(), Is.EqualTo(CPlayer), "The player's button isn't first.");
                own = Descendants(Reach.Window!).OfType<ContainerButton>()
                    .Single(button => button.ToolTip == Loc.GetString("wg-within-reach-self-tooltip"));
            });

            await ClickControl(own!);
            await WaitFor(Server, () => Server.System<ItemSlotsSystem>().GetItemOrNull(SPlayer, slot) == held, "the held thing to be used on the player");
            await Client.WaitAssertion(() =>
                Assert.That(UiMan.GetUIController<VerbMenuUIController>().OpenMenu is { Visible: true }, Is.False, "The menu opened as well."));

            await ClickControl(own!);
            await Client.WaitAssertion(() =>
                Assert.That(UiMan.GetUIController<VerbMenuUIController>().OpenMenu is { Visible: true }, "An empty hand doesn't open the menu."));
        }
        finally
        {
            await CloseAll();
            await SetFov(true);
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>The window is on the screen whichever place it had before, in every order of the three.</summary>
    [Test]
    public async Task StaysOnTheScreenFromPlaceToPlace()
    {
        await SpawnMany(Item, 3, 0.4f);
        var places = Enum.GetValues<WGReachWhere>();
        try
        {
            foreach (var first in places)
            foreach (var second in places)
            foreach (var third in places)
            {
                if (first == second || second == third || first == third)
                    continue;

                foreach (var where in new[] { first, second, third })
                {
                    await Client.WaitPost(() =>
                    {
                        Config.SetCVar(WGWithinReachCVars.Where, (int) where);
                        Reach.Open(null);
                    });
                    await WaitForLayout();
                    await Client.WaitAssertion(() =>
                    {
                        var box = Reach.Window!.GlobalRect;
                        var screen = UiMan.RootControl.Size;
                        Assert.That(Inside(box, UIBox2.FromDimensions(System.Numerics.Vector2.Zero, screen)),
                            $"{where} of {first}, {second}, {third}: {box} on {screen}");
                        Assert.That(box.Width > 300 && box.Height > 200, $"{where}: {box}");
                        Reach.Close();
                    });
                }
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Reach.Close();
                Config.SetCVar(WGWithinReachCVars.Where, WGWithinReachCVars.Where.DefaultValue);
            });
        }
    }

    /// <summary>The count on a tile sends all of its things to the bag.</summary>
    [Test]
    public async Task TileCountSendsTheWholeRow()
    {
        var bag = await Wear(Bag, "back");
        await SpawnMany(Item, 3, 0.4f);
        try
        {
            await Client.WaitPost(() =>
            {
                Config.SetCVar(WGWithinReachCVars.View, (int) WGReachView.Tiles);
                Reach.Open(null);
            });
            await WaitForLayout();

            Button? count = null;
            await Client.WaitAssertion(() =>
            {
                count = Descendants(Reach.Window!.Items.Shown.Single()).OfType<Button>().Single(button => button.VisibleInTree);
                Assert.That(count.Text, Is.EqualTo("x3"));
                Assert.That(count.Width >= 24 && count.Height >= 20, $"The count is {count.Size}, too small to hit.");
            });
            await ClickControl(count!);
            await WaitFor(Server, () => Stored(bag) == 3, "all three things to be in the bag");
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Reach.Close();
                Config.SetCVar(WGWithinReachCVars.View, WGWithinReachCVars.View.DefaultValue);
            });
        }
    }

    /// <summary>
    /// An active admin gets the list, or with their setting on the window, from which the list is one press away. The
    /// setting shows to everybody with admin rights.
    /// </summary>
    [Test]
    public async Task AdminsChooseTheWindow()
    {
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SpawnMany(Item, 9, 0.6f);
        try
        {
            await SetAdmin(true);
            await SetFov(false);
            await RightClick(window: false, "an admin with the setting off");
            await CloseAll();

            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.ForAdmins, true));
            await RightClick(window: true, "an admin with the setting on");
            await ClickControl(Reach.Window!.FullList);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Context.RootMenu.Visible, "The list can't be opened from the window.");
                Config.SetCVar(WGWithinReachCVars.ForAdmins, false);
            });
            await CloseAll();

            await SetAdmin(false);
            await RightClick(window: true, "a de-adminned admin with the setting off");
            await Client.WaitAssertion(() =>
            {
                var tab = new WGInterfaceTab();
                Assert.That(tab.FindControl<CheckBox>("WithinReachAdminCheckBox").Visible, "A de-adminned admin doesn't see the setting.");
            });
        }
        finally
        {
            await CloseAll();
            await SetFov(true);
            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.ForAdmins, WGWithinReachCVars.ForAdmins.DefaultValue));
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>
    /// In every place, both layouts of the HUD, at two sizes and with one and two bags open, docked and as windows, the window
    /// is on the screen and off the hands and bags. A bag window it has no way around is on top. The skins take turns.
    /// </summary>
    [Test]
    public async Task WindowFitsTheScreen()
    {
        var bag = await Wear(Bag, "back");
        var belt = await Wear("ClothingBeltUtility", "belt");
        await SpawnMany(Item, 12, 0.5f);

        var scale = Config.GetCVar(CVars.DisplayUIScale);
        var skin = Config.GetCVar(WolfgateCVars.UiStyle);
        var layout = Config.GetCVar(CCVars.UILayout);
        var serverConfig = Server.ResolveDependency<IConfigurationManager>();
        var limit = serverConfig.GetCVar(CCVars.StorageLimit);
        var docked = Config.GetCVar(CCVars.StaticStorageUI);
        var turn = 0;
        try
        {
            await Server.WaitPost(() => serverConfig.SetCVar(CCVars.StorageLimit, 2));
            foreach (var hud in Enum.GetValues<ScreenType>())
            foreach (var dock in new[] { false, true })
            {
                await SetBags(open: false, bag, belt);
                await Client.WaitPost(() =>
                {
                    Config.SetCVar(CCVars.UILayout, hud.ToString());
                    Config.SetCVar(CCVars.StaticStorageUI, dock);
                });
                await RunTicks(5);
                foreach (var bags in new[] { new[] { bag }, new[] { bag, belt } })
                {
                    await SetBags(open: true, bags);
                    await WaitFor(Client, () => OpenBags() == bags.Length, $"{bags.Length} open bags");
                    foreach (var size in new[] { 1f, 1.25f })
                    {
                        var style = WolfgateSkins.All[turn++ % WolfgateSkins.All.Length];
                        foreach (var where in Enum.GetValues<WGReachWhere>())
                        {
                            await Client.WaitPost(() =>
                            {
                                Config.SetCVar(WolfgateCVars.UiStyle, style.Id);
                                Config.SetCVar(CVars.DisplayUIScale, size);
                                Config.SetCVar(WGWithinReachCVars.Where, (int) where);
                                Reach.Open(null);
                            });
                            await WaitForLayout();
                            await Client.WaitAssertion(() =>
                            {
                                Assert.That(OpenBags(), Is.EqualTo(bags.Length), "The bags aren't open.");
                                Check($"{where}, {hud}, {bags.Length} {(dock ? "docked" : "floating")}, {style.Id} at {size}");
                            });
                            await Client.WaitPost(() => Reach.Close());
                        }
                    }
                }
            }
        }
        finally
        {
            await SetBags(open: false, bag, belt);
            await Server.WaitPost(() => serverConfig.SetCVar(CCVars.StorageLimit, limit));
            await Client.WaitPost(() =>
            {
                Reach.Close();
                Config.SetCVar(CCVars.UILayout, layout);
                Config.SetCVar(CCVars.StaticStorageUI, docked);
                Config.SetCVar(WolfgateCVars.UiStyle, skin);
                Config.SetCVar(CVars.DisplayUIScale, scale);
                Config.SetCVar(WGWithinReachCVars.Where, WGWithinReachCVars.Where.DefaultValue);
            });
        }

        int OpenBags() => Descendants(UiMan.RootControl).OfType<StorageWindow>().Count(window => window.VisibleInTree);

        async Task SetBags(bool open, params EntityUid[] bags)
        {
            await Server.WaitPost(() =>
            {
                foreach (var storage in bags)
                {
                    var ui = Server.System<SharedUserInterfaceSystem>();
                    if (!open)
                        ui.CloseUi(storage, StorageComponent.StorageUiKey.Key, SPlayer);
                    else if (!ui.IsUiOpen(storage, StorageComponent.StorageUiKey.Key, SPlayer))
                        Server.System<SharedStorageSystem>().OpenStorageUI(storage, SPlayer);
                }
            });
            await RunTicks(5);
        }
        void Check(string what)
        {
            Assert.That(Reach.IsOpen, what);
            var window = Reach.Window!;
            var box = window.GlobalRect;
            var screen = UiMan.RootControl.Size;
            var hotbar = UiMan.GetActiveUIWidget<HotbarGui>();
            Assert.Multiple(() =>
            {
                Assert.That(box.Left >= -1 && box.Top >= -1 && box.Right <= screen.X + 1 && box.Bottom <= screen.Y + 1, $"{what}: {box} on {screen}");
                TestContext.Out.WriteLine($"{what}: window {box.Size}, list {window.Items.Height:F0} high");
                Assert.That(window.Items.Height, Is.GreaterThanOrEqualTo(4 * 32), $"{what}: no room for four rows");
                Assert.That(window.Items.Shown.Any(), $"{what}: no rows");
                Assert.That(Inside(window.Send.GlobalRect, box), $"{what}: the button is cut");
                foreach (var chip in Descendants(window).OfType<WGReachIconButton>().Where(chip => chip.VisibleInTree))
                {
                    Assert.That(Inside(chip.GlobalRect, box), $"{what}: a header button is cut");
                }

                if (Reach.Where == WGReachWhere.Pointer)
                    return;

                Assert.That(Overlap(box, hotbar.HandContainer.GlobalRect), Is.False, $"{what}: covers the hands");
                foreach (var storage in Descendants(UiMan.RootControl).OfType<StorageWindow>().Where(storage => storage.VisibleInTree))
                {
                    // Its own size, as it is drawn whole however little room it is given.
                    var drawn = UIBox2.FromDimensions(storage.GlobalPosition, System.Numerics.Vector2.Max(storage.Size, storage.DesiredSize));
                    var below = storage.Parent == window.Parent && window.GetPositionInParent() < storage.GetPositionInParent();
                    Assert.That(!Overlap(box, drawn) || below, $"{what}: {box} covers the open bag at {drawn}");
                    if (below && Overlap(box, drawn))
                        TestContext.Out.WriteLine($"{what}: no free place, the bag at {drawn} is on top");
                }
            });
        }
    }

    /// <summary>
    /// Something that is stealthed loses its outline in the room at once, and a person who is loses their button until they
    /// are back. The pointer stays on the row all the while.
    /// </summary>
    [Test]
    public async Task WhatIsHiddenIsNotPointedOut()
    {
        var wasAdmin = Server.ResolveDependency<IAdminManager>().IsAdmin(ServerSession);
        await SetAdmin(false);
        await SpawnMany(Item, 9, 0.6f);
        var human = await Spawn("MobHuman", 0.6f, 0.3f);
        await RunTicks(5);
        try
        {
            await SetFov(false);
            await RightClick(window: true, "a pile and a person");
            await WaitForLayout();
            await Client.WaitAssertion(() =>
            {
                var overlays = Client.ResolveDependency<IOverlayManager>();
                var stealth = Client.System<SharedStealthSystem>();
                var person = ToClient(human);
                var row = Reach.Window!.Items.Shown.First();
                UiMan.SetHovered(row);
                Reach.FrameUpdate(new FrameEventArgs(0f));
                Assert.That(overlays.TryGetOverlay<WGReachHighlightOverlay>(out var outline), "Nothing is outlined.");
                Assert.That(outline!.Targets, Has.Count.EqualTo(9));
                Assert.That(Reach.Others, Does.Contain(person));

                var hidden = row.Row!.Items[0];
                foreach (var uid in new[] { hidden, person })
                {
                    CEntMan.EnsureComponent<StealthComponent>(uid);
                    stealth.SetVisibility(uid, -1f);
                }

                Reach.FrameUpdate(new FrameEventArgs(0f));
                Assert.That(outline.Targets, Does.Not.Contain(hidden), "The stealthed item is still outlined.");

                // The next look at what is in reach.
                Reach.FrameUpdate(new FrameEventArgs(1f));
                Assert.That(Reach.Others, Does.Not.Contain(person), "The stealthed person still has a button.");
                Assert.That(Reach.Rows.Count, Is.EqualTo(8), "The stealthed item is still listed.");

                stealth.SetVisibility(person, 1f);
                Reach.FrameUpdate(new FrameEventArgs(1f));
                Assert.That(Reach.Others, Does.Contain(person), "They are back and have no button.");

                // Somebody who comes back under another name isn't known again.
                stealth.SetVisibility(person, -1f);
                Reach.FrameUpdate(new FrameEventArgs(1f));
                Client.System<MetaDataSystem>().SetEntityName(Identity.Entity(person, CEntMan), "somebody else");
                var name = Identity.Name(person, CEntMan);
                stealth.SetVisibility(person, 1f);
                Reach.FrameUpdate(new FrameEventArgs(1f));
                Assert.That(name, Is.EqualTo("somebody else"), "They have no other name, so this tests nothing.");
                Assert.That(Reach.Others, Does.Not.Contain(person), "The button tells who they were.");
                UiMan.SetHovered(null);
            });
        }
        finally
        {
            await CloseAll();
            await SetFov(true);
            await SetAdmin(wasAdmin);
        }
    }

    /// <summary>Take These takes as many as its button says, in one run and with the rate limit on: all, or a part of a huge pile.</summary>
    [Test]
    [TestCase(301, 301)]
    [TestCase(WGReachRequestEvent.MaxItems + 1, WGReachRequestEvent.MaxItems)]
    public async Task TakeTheseTakesAsManyAsItSays(int count, int taken)
    {
        await Wear(Bag, "back");
        await SpawnMany(Item, count, 0.4f);
        await LimitRate();
        try
        {
            await Client.WaitPost(() => Reach.Open(null));
            await WaitForLayout();
            await Client.WaitAssertion(() =>
            {
                var window = Reach.Window!;
                Assert.That(window.Send.Text, Is.EqualTo(taken == count
                    ? Loc.GetString("wg-within-reach-take-these", ("count", count))
                    : Loc.GetString("wg-within-reach-take-part", ("part", taken), ("count", count))));
                Assert.That(Inside(window.Send.GlobalRect, window.GlobalRect), "The button is cut.");
            });

            await ClickControl(Reach.Window!.Send);
            var asked = 0;
            await WaitFor(Server, () =>
            {
                if (SEntMan.TryGetComponent(SPlayer, out WGReachRunComponent? run))
                    asked = Math.Max(asked, run.Items.Count);
                return asked > 0;
            }, "the run to start");
            Assert.That(asked, Is.EqualTo(taken));
        }
        finally
        {
            await Client.WaitPost(() => Reach.Close());
        }
    }

    /// <summary>The button for a whole row says how many it takes once that isn't all of them, in the list and on a tile.</summary>
    [Test]
    public async Task AllSaysWhenItIsNotAll([Values] bool tile)
    {
        const int most = WGReachRequestEvent.MaxItems;
        await Client.WaitAssertion(() =>
        {
            foreach (var count in new[] { most, most + 1 })
            {
                var row = new WGReachRow(new WGReachKey("thing", "", 0), WGItemKinds.Other);
                row.Items.AddRange(Enumerable.Range(1, count).Select(id => new EntityUid(id)));
                var control = new WGReachRowControl(new WGReachList(), tile);
                control.Display(row, "Bag");
                var wanted = count > most ? Loc.GetString("wg-within-reach-row-part", ("count", most))
                    : tile ? Loc.GetString("wg-within-reach-row-count", ("count", count))
                    : Loc.GetString("wg-within-reach-row-all");
                Assert.That(Descendants(control).OfType<Button>().Select(button => button.Text), Is.EqualTo(tile ? new[] { wanted } : new[] { "Bag", wanted }),
                    $"{count} things");
            }
        });
    }

    /// <summary>
    /// The buttons of a row leave its picture free, at both sizes, in the list and on the smallest tile, and its name is at
    /// the same height however many things there are.
    /// </summary>
    [Test]
    public async Task ButtonsLeaveThePictureFree([Values] bool tile, [Values(1f, 1.25f)] float size)
    {
        var item = await Spawn(Item, 0.4f);
        await RunTicks(5);
        var scale = Config.GetCVar(CVars.DisplayUIScale);
        WGReachRowControl? control = null;
        float? nameTop = null;
        try
        {
            foreach (var count in new[] { 1, 341, WGReachRequestEvent.MaxItems + 1 })
            {
                await Client.WaitPost(() =>
                {
                    Config.SetCVar(CVars.DisplayUIScale, size);
                    control?.Orphan();
                    var row = new WGReachRow(new WGReachKey("thing", "", 0), WGItemKinds.Other) { Shown = ToClient(item) };
                    row.Items.AddRange(Enumerable.Range(1, count).Select(id => new EntityUid(id)));
                    control = new WGReachRowControl(new WGReachList(), tile)
                    {
                        SetSize = tile
                            ? new System.Numerics.Vector2(WGReachList.TileWidth, WGReachList.TileHeight)
                            : new System.Numerics.Vector2(260, WGReachList.RowHeight),
                    };
                    control.Display(row, "Bag");
                    UiMan.WindowRoot.AddChild(control);
                });
                await WaitFor(Client, () => control!.IsArrangeValid && control.Width > 0, "the row to be laid out");
                await Client.WaitAssertion(() =>
                {
                    var picture = Descendants(control!).OfType<SpriteView>().Single().GlobalRect;
                    foreach (var button in Descendants(control!).OfType<Button>().Where(button => button.VisibleInTree))
                    {
                        Assert.That(button.Width, Is.GreaterThan(0), $"{button.Text} has no size.");
                        Assert.That(Overlap(button.GlobalRect, picture), Is.False, $"{button.Text} at {button.GlobalRect} covers the picture at {picture}.");
                    }

                    var top = Descendants(control!).OfType<WGReachCaption>().Single().GlobalPosition.Y - control!.GlobalPosition.Y;
                    nameTop ??= top;
                    Assert.That(top, Is.EqualTo(nameTop.Value).Within(0.5f), $"The name of {count} things is at another height.");
                });
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                control?.Orphan();
                Config.SetCVar(CVars.DisplayUIScale, scale);
            });
        }
    }

    /// <summary>Of a pile of 300 different things only the rows in view are made. Says how long opening it took.</summary>
    [Test]
    public async Task BigPileDrawsOnlyWhatIsInView()
    {
        // Once without a pile, so that loading and compiling isn't part of what is measured.
        await Client.WaitPost(() =>
        {
            Config.SetCVar(WGWithinReachCVars.View, (int) WGReachView.List);
            Reach.Open(null);
        });
        await RunTicks(5);
        await Client.WaitPost(() => Reach.Close());

        try
        {
            var pile = await SpawnMany(Item, 300, 0.4f);
            await Server.WaitPost(() =>
            {
                var meta = Server.System<MetaDataSystem>();
                for (var i = 0; i < pile.Count; i++)
                {
                    meta.SetEntityName(pile[i], $"thing {i}");
                }
            });
            await WaitFor(Client, () => pile.All(uid => CEntMan.TryGetComponent(ToClient(uid), out MetaDataComponent? meta) && meta.EntityName.StartsWith("thing ")),
                "the names of the things");

            await Client.WaitAssertion(() =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Reach.Open(null);
                watch.Stop();
                TestContext.Out.WriteLine($"Opened on 300 things in {watch.Elapsed.TotalMilliseconds:F1} ms");
                Assert.That(Reach.Rows.Rows, Has.Count.EqualTo(300));
            });
            await WaitForLayout();

            await Client.WaitAssertion(() =>
            {
                var items = Reach.Window!.Items;
                var fit = (int) MathF.Ceiling(items.Height / 32f) + 1;
                Assert.That(items.Made, Is.GreaterThan(0).And.LessThanOrEqualTo(fit));
                Assert.That(items.Shown.Select(row => row.Row).Distinct().Count(), Is.EqualTo(items.Shown.Count()));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Reach.Close();
                Config.SetCVar(WGWithinReachCVars.View, WGWithinReachCVars.View.DefaultValue);
            });
        }
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }

    private static bool Inside(UIBox2 inner, UIBox2 outer)
    {
        return inner.Left >= outer.Left - 1 && inner.Top >= outer.Top - 1 && inner.Right <= outer.Right + 1 && inner.Bottom <= outer.Bottom + 1;
    }

    private static bool Overlap(UIBox2 a, UIBox2 b)
    {
        return a.Left < b.Right - 1 && b.Left < a.Right - 1 && a.Top < b.Bottom - 1 && b.Top < a.Bottom - 1;
    }
}

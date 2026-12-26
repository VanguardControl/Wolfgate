#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Content.Client._WG.Options.UI.Tabs;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.WithinReach;
using Content.Client._WG.WithinReach.UI;
using Content.Client.ContextMenu.UI;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Storage.Controls;
using Content.Client.Verbs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.WithinReach;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.WithinReach;

/// <summary>The Within Reach window itself: when it opens, where it stands, and how much of a big pile it draws.</summary>
[TestOf(typeof(WGWithinReachUIController))]
public sealed class WGWithinReachWindowTest : WGReachTestBase
{
    /// <summary>The longest that opening the window on a pile of 300 may take, on a machine that is busy with other tests.</summary>
    private static readonly TimeSpan OpeningBudget = TimeSpan.FromMilliseconds(400);

    private IConfigurationManager Config => Client.ResolveDependency<IConfigurationManager>();
    private WGWithinReachUIController Reach => UiMan.GetUIController<WGWithinReachUIController>();

    /// <summary>A right-click opens the window from the set number of things on, and leaves smaller piles to the list.</summary>
    [Test]
    public async Task OpensForAPile()
    {
        await SpawnMany(Item, 7, 0.6f);
        var person = await Spawn("MobHuman", 0.6f, 0.3f);
        await RunTicks(10);
        await Try(expected: false);

        await Spawn(Item, 0.6f);
        await RunTicks(10);
        await Try(expected: true);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Reach.IsOpen);
            Assert.That(Reach.Rows.Count, Is.EqualTo(8));
            Assert.That(CEntMan.EntityExists(ToClient(person)));
            Reach.Close();
            Assert.That(Reach.IsOpen, Is.False);
        });

        try
        {
            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.Threshold, WGWithinReachCVars.Never));
            await Try(expected: false);
        }
        finally
        {
            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.Threshold, WGWithinReachCVars.Threshold.DefaultValue));
        }

        async Task Try(bool expected)
        {
            await Client.WaitAssertion(() =>
            {
                var at = Client.System<SharedTransformSystem>().ToMapCoordinates(CEntMan.GetCoordinates(SEntMan.GetNetCoordinates(At(0.66f, 0.1f))));
                Assert.That(Client.System<VerbSystem>().TryGetEntityMenuEntities(at, out var entities));
                Assert.That(Reach.TryOpenPile(entities!, at), Is.EqualTo(expected));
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
        var admins = Server.ResolveDependency<IAdminManager>();
        var wasAdmin = admins.IsAdmin(ServerSession);
        var context = UiMan.GetUIController<ContextMenuUIController>();
        await SpawnMany(Item, 9, 0.6f);
        try
        {
            await Server.WaitPost(() =>
            {
                if (admins.IsAdmin(ServerSession, includeDeAdmin: true))
                    admins.ReAdmin(ServerSession);
                else
                    admins.PromoteHost(ServerSession);
            });
            await RunTicks(10);
            await RightClick(expected: false, "an admin with the setting off");

            await Client.WaitPost(() => Config.SetCVar(WGWithinReachCVars.ForAdmins, true));
            await RightClick(expected: true, "an admin with the setting on");
            await RunTicks(5);
            await ClickControl(Reach.Window!.FullList);
            await Client.WaitAssertion(() =>
            {
                Assert.That(context.RootMenu.Visible, "The list can't be opened from the window.");
                context.Close();
                Reach.Close();
                Config.SetCVar(WGWithinReachCVars.ForAdmins, false);
            });

            await Server.WaitPost(() => admins.DeAdmin(ServerSession));
            await RunTicks(10);
            await RightClick(expected: true, "a de-adminned admin with the setting off");
            await Client.WaitAssertion(() =>
            {
                Reach.Close();
                var tab = new WGInterfaceTab();
                Assert.That(tab.FindControl<CheckBox>("WithinReachAdminCheckBox").Visible, "A de-adminned admin doesn't see the setting.");
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                context.Close();
                Reach.Close();
                Config.SetCVar(WGWithinReachCVars.ForAdmins, WGWithinReachCVars.ForAdmins.DefaultValue);
            });
            await Server.WaitPost(() =>
            {
                if (wasAdmin)
                    admins.ReAdmin(ServerSession);
                else if (admins.IsAdmin(ServerSession))
                    admins.DeAdmin(ServerSession);
            });
        }

        async Task RightClick(bool expected, string who)
        {
            await Client.WaitAssertion(() =>
            {
                var at = Client.System<SharedTransformSystem>().ToMapCoordinates(CEntMan.GetCoordinates(SEntMan.GetNetCoordinates(At(0.66f, 0.1f))));
                Assert.That(Client.System<VerbSystem>().TryGetEntityMenuEntities(at, out var entities));
                Assert.That(Reach.OpensFor(entities!, at), Is.EqualTo(expected), who);
            });
        }
    }

    /// <summary>In every place, at two sizes and in both skins, the window is on the screen and off the hands and bags.</summary>
    [Test]
    public async Task WindowFitsTheScreen()
    {
        var bag = await Wear(Bag, "back");
        await SpawnMany(Item, 12, 0.5f);
        await Server.WaitPost(() => Server.System<SharedStorageSystem>().OpenStorageUI(bag, SPlayer));
        await RunTicks(10);

        var scale = Config.GetCVar(CVars.DisplayUIScale);
        var skin = Config.GetCVar(WolfgateCVars.UiStyle);
        try
        {
            foreach (var style in WolfgateSkins.All)
            foreach (var size in new[] { 1f, 1.25f })
            foreach (var where in Enum.GetValues<WGReachWhere>())
            {
                await Client.WaitPost(() =>
                {
                    Config.SetCVar(WolfgateCVars.UiStyle, style.Id);
                    Config.SetCVar(CVars.DisplayUIScale, size);
                    Config.SetCVar(WGWithinReachCVars.Where, (int) where);
                    Reach.Open(null);
                });
                await RunTicks(10);
                await Client.WaitAssertion(() => Check($"{where} in {style.Id} at {size}"));
                await Client.WaitPost(() => Reach.Close());
            }
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                Reach.Close();
                Config.SetCVar(WolfgateCVars.UiStyle, skin);
                Config.SetCVar(CVars.DisplayUIScale, scale);
                Config.SetCVar(WGWithinReachCVars.Where, WGWithinReachCVars.Where.DefaultValue);
            });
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
                Assert.That(window.Items.Height, Is.GreaterThan(40), $"{what}: no room for the list");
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
                    if (storage.Parent != UiMan.WindowRoot)
                        Assert.That(Overlap(box, storage.GlobalRect), Is.False, $"{what}: covers the open bag");
                }
            });
        }
    }

    /// <summary>A pile of 300 different things opens quickly, and only the rows in view are made.</summary>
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
            await RunTicks(60);

            await Client.WaitAssertion(() =>
            {
                var watch = Stopwatch.StartNew();
                Reach.Open(null);
                watch.Stop();
                TestContext.Out.WriteLine($"Opened on 300 things in {watch.Elapsed.TotalMilliseconds:F1} ms");
                Assert.That(Reach.Rows.Rows, Has.Count.EqualTo(300));
                Assert.That(watch.Elapsed, Is.LessThan(OpeningBudget));
            });
            await RunTicks(5);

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

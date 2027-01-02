#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Goobstation.Research.UI;
using Content.Client._WG.Blueprints;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.CCVar;
using Content.Shared.Research.Systems;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>The R&D console's window in both Wolfgate skins.</summary>
[TestFixture]
[TestOf(typeof(WGBlueprintLocatorWindow))]
public sealed class WGBlueprintWindowTest
{
    /// <summary>The tree's background and the legend beside it take their colours from the skin the player picked.</summary>
    [Test]
    public async Task TheWindowWearsThePlayersSkin()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var before = client.CfgMan.GetCVar(WolfgateCVars.UiStyle);
            try
            {
                foreach (var skin in WolfgateSkins.All)
                {
                    client.CfgMan.SetCVar(WolfgateCVars.UiStyle, skin.Id);
                    var window = new WGBlueprintLocatorWindow();
                    window.UpdateState(new WGBlueprintLocatorState
                    {
                        Linked = true,
                        MaxPatterns = WGBlueprintRules.MaxPatterns,
                        Patterns = new List<WGBlueprintPatternState> { new("WGPatternAdminGlasses", false, true) },
                    });
                    window.OpenCentered();
                    var colours = Descendants(window).OfType<PanelContainer>().Select(panel => panel.PanelOverride).OfType<StyleBoxFlat>()
                        .Select(box => box.BackgroundColor).ToHashSet();
                    window.Close();
                    Assert.That(colours, Is.SupersetOf(new[] { skin.Ink, skin.Good, skin.Accent, skin.Danger }), $"The window doesn't follow the {skin.Id} skin.");
                }
            }
            finally
            {
                client.CfgMan.SetCVar(WolfgateCVars.UiStyle, before);
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A click on a relic's box ticks it and a click on its name only shows it, which moves nothing in the list. Another click
    /// on the box takes the tick away.
    /// </summary>
    [Test]
    public async Task ARelicsBoxTicksIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        WGBlueprintLocatorWindow window = default!;
        CheckBox box = default!;
        Control row = default!;

        await client.WaitAssertion(() =>
        {
            window = new WGBlueprintLocatorWindow();
            window.UpdateState(new WGBlueprintLocatorState
            {
                Linked = true,
                MaxPatterns = WGBlueprintRules.MaxPatterns,
                Patterns = new List<WGBlueprintPatternState> { new("WGPatternAdminGlasses", false, true) },
            });
            window.OpenCentered();
            Descendants(window).OfType<TabContainer>().Single().CurrentTab = 1;
            LayOut(window, new Vector2(1260, 800));
            // The other box, Hide Known, has a text.
            box = Descendants(window).OfType<CheckBox>().Single(check => string.IsNullOrEmpty(check.Text));
            row = box;
            while (row is not ContainerButton || row == box)
            {
                row = row.Parent!;
            }

            Assert.That(box.Visible, Is.True);
            Assert.That(box.Pressed, Is.False);
        });

        async Task Click(Control at)
        {
            Control? hit = null;
            var point = default(ScreenCoordinates);
            await client.WaitPost(() =>
            {
                point = new ScreenCoordinates(at.GlobalPixelPosition + at.PixelSize / 2, at.Window?.Id ?? default);
                hit = client.ResolveDependency<IUserInterfaceManager>().MouseGetControl(point);
            });
            Assert.That(hit, Is.Not.Null, "The click hits nothing.");
            foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
            {
                await client.DoGuiEvent(hit!, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, point, default,
                    point.Position / hit!.UIScale - hit.GlobalPosition, point.Position - hit.GlobalPixelPosition));
            }
        }

        await Click(row);
        await client.WaitAssertion(() =>
        {
            Assert.That(box.Pressed, Is.False, "A click on the name ticks the box.");
            var before = box.GlobalPosition.X;
            LayOut(window, new Vector2(1260, 800));
            Assert.That(box.GlobalPosition.X, Is.EqualTo(before), "The list moves once the detail pane shows something.");
        });
        await Click(box);
        await client.WaitAssertion(() => Assert.That(box.Pressed, Is.True, "A click on the box doesn't tick it."));
        await Click(box);
        await client.WaitAssertion(() =>
        {
            Assert.That(box.Pressed, Is.False, "A second click on the box doesn't take the tick away.");
            window.Close();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A technology for sale shows its price beside the full one, says why it is lower and has a button with the price on it. The
    /// button is off while the server is short of points.
    /// </summary>
    [TestCase(20000, true)]
    [TestCase(100, false)]
    public async Task ATechnologyForSaleShowsItsPrice(int points, bool enough)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            // The pool's rounds have no worlds, so the client was told that hunts are off.
            var research = client.System<SharedResearchSystem>();
            var before = research.WGHunting;
            research.WGSetHunting(true);
            var window = new WGBlueprintLocatorWindow();
            window.UpdateState(new WGBlueprintLocatorState
            {
                Linked = true,
                MaxPatterns = WGBlueprintRules.MaxPatterns,
                Points = points,
                PointsUsable = true,
                Disciplines = new List<string> { "Experimental" },
                Known = new HashSet<string> { "BasicParts" },
                Prices = new List<WGTechnologyPriceState> { new("AdvancedParts", 16000, 20000, 1, WGPriceCut.Buyers) },
            });
            window.OpenCentered();
            var node = Descendants(window).OfType<FancyResearchConsoleItem>().Single(item => item.Prototype.ID == "AdvancedParts");
            node.SelectAction!(node.Prototype, node.Availability);
            var buy = Descendants(window).OfType<Button>().Single(button => button.VisibleInTree && button.Text?.Contains("16,000") == true);
            Assert.That(buy.Disabled, Is.EqualTo(!enough));
            Assert.That(Descendants(window).OfType<RichTextLabel>().Count(label => label.VisibleInTree && !string.IsNullOrEmpty(label.ToolTip)), Is.EqualTo(1),
                "The window doesn't say why the price is lower.");
            Assert.That(buy, Is.TypeOf<WGWarnButton>(), "A price of 15,000 and up is spent at one press.");

            // What only this viewer is told: they may not spend the points after all.
            window.UpdateView(new WGBlueprintViewMessage(0, null, null, "wg-codex-buy-no-faction"));
            Assert.That(buy.Disabled, Is.True, "Somebody who may not spend the points can press Buy.");
            window.Close();
            research.WGSetHunting(before);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The place comes in a message of its own, before or after the state, and only counts for the hunt it is about.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task TheWindowShowsAPlaceItWasTold(bool placeFirst)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            WGBlueprintHuntState Hunt(bool told) => new()
            {
                ShowsPlace = told,
                Site = told ? "Old Mill" : string.Empty,
                World = "Verda",
                Tier = 1,
                Patterns = new List<string> { "WGPatternAdminGlasses" },
                Until = TimeSpan.FromHours(1),
            };

            var window = new WGBlueprintLocatorWindow();
            var view = new WGBlueprintViewMessage(7, Hunt(true), null, null);
            if (placeFirst)
                window.UpdateView(view);
            window.UpdateState(new WGBlueprintLocatorState { Linked = true, MaxPatterns = 4, PointsUsable = true, HuntId = 7, Hunt = Hunt(false) });
            window.OpenCentered();
            if (!placeFirst)
                window.UpdateView(view);

            bool Shown() => Descendants(window).OfType<RichTextLabel>().Any(label => label.VisibleInTree && label.GetMessage()?.Contains("Old Mill") == true);
            Assert.That(Shown(), Is.True, "Whoever may know the place isn't shown it.");
            window.UpdateState(new WGBlueprintLocatorState { Linked = true, MaxPatterns = 4, PointsUsable = true, HuntId = 8, Hunt = Hunt(false) });
            Assert.That(Shown(), Is.False, "The next hunt shows the place of the last.");
            window.Close();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>At its smallest the window holds the whole hunt bar, before the derelict is near and after.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task TheHuntBarFitsTheSmallestWindow(bool near)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var window = new WGBlueprintLocatorWindow();
            window.UpdateState(new WGBlueprintLocatorState
            {
                Linked = true,
                MaxPatterns = WGBlueprintRules.MaxPatterns,
                Hunt = new WGBlueprintHuntState
                {
                    ShowsPlace = true,
                    Site = "Forgotten Hulk XH-183",
                    World = "open space",
                    InSpace = true,
                    Position = new Vector2i(-61748, -39977),
                    Tier = 3,
                    Patterns = new List<string> { "WGPatternHandTeleporter", "WGPatternMinigun", "WGPatternPulseCells", "WGPatternXrayCells" },
                    Remaining = 4,
                    Payer = "Bartholomew Hatsuiboshi-no-Satoshi",
                    Arrived = near,
                    Area = near ? new Box2i(0, 0, 40, 40) : null,
                    SignalledAt = TimeSpan.Zero,
                },
            });
            window.OpenCentered();
            LayOut(window, window.MinSize);
            var abandon = Descendants(window).OfType<WGWarnButton>().Single(button => button.VisibleInTree);
            var bar = abandon.Parent!.Parent!;
            var edge = window.GlobalPosition.X + window.Size.X;
            Assert.Multiple(() =>
            {
                foreach (var control in Descendants(bar).Where(control => control.VisibleInTree))
                {
                    Assert.That(control.GlobalPosition.X + control.Size.X, Is.LessThanOrEqualTo(edge), $"{control} runs out of the window.");
                    Assert.That(control.Size.X + 0.5f, Is.GreaterThanOrEqualTo(control.DesiredSize.X - control.Margin.Left - control.Margin.Right), $"{control} is cut.");
                }
            });
            window.Close();
        });
        await pair.CleanReturnAsync();
    }

    private static void LayOut(Control window, Vector2 size)
    {
        window.SetSize = size;
        foreach (var control in Descendants(window))
        {
            control.InvalidateMeasure();
        }

        window.Measure(size);
        window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}

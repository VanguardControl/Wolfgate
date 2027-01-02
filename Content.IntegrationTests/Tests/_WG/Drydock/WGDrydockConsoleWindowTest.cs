#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._WG.Drydock;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Drydock;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>The drydock console window's refit lines.</summary>
[TestFixture]
[TestOf(typeof(WGDrydockConsoleWindow))]
public sealed class WGDrydockConsoleWindowTest
{
    /// <summary>A picked refit tier stays while the same ship is berthed, through a job too, and is dropped for another one.</summary>
    [Test]
    public async Task PickedTierStaysWithItsShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        WGDrydockConsoleWindow window = default!;
        WGDrydockTierPips pips = default!;
        await client.WaitPost(() =>
        {
            window = new WGDrydockConsoleWindow();
            window.UpdateState(State(1));
            pips = Descendants(window.FindControl<BoxContainer>("RefitContainer")).OfType<WGDrydockTierPips>().Single();
        });
        Assert.That(pips.Selected, Is.EqualTo(1), "A line should start on its next tier.");

        // A click past the right edge lands on the last lamp.
        await client.DoGuiEvent(pips, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, default, false,
            new Vector2(10000, 0), new Vector2(10000, 0)));
        Assert.That(pips.Selected, Is.EqualTo(3), "The last lamp should pick the last tier.");

        await client.WaitPost(() => window.UpdateState(State(1)));
        Assert.That(pips.Selected, Is.EqualTo(3), "The pick should stay while the same ship is berthed.");

        await client.WaitPost(() =>
        {
            window.UpdateState(State(1, working: true));
            window.UpdateState(State(1));
        });
        Assert.That(pips.Selected, Is.EqualTo(3), "The pick should be back once a job on another line ends.");

        await client.WaitPost(() => window.UpdateState(State(2)));
        Assert.That(pips.Selected, Is.EqualTo(1), "Another ship should start on its own next tier.");

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A tier picked on a line sold by the side is ordered for the picked side too, and only the tiers that side has walls
    /// for are on offer.
    /// </summary>
    [Test]
    public async Task PickedTierHoldsForASide()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        WGDrydockConsoleWindow window = default!;
        WGDrydockTierPips pips = default!;
        Button front = default!, back = default!, buy = default!;
        var orders = new List<(string Refit, int Tier)>();
        await client.WaitPost(() =>
        {
            window = new WGDrydockConsoleWindow();
            window.OnUpgradePressed += (refit, tier) => orders.Add((refit, tier));
            window.UpdateState(SidedState());
            var line = window.FindControl<BoxContainer>("RefitContainer");
            pips = Descendants(line).OfType<WGDrydockTierPips>().Single();
            var buttons = Descendants(line).OfType<Button>().ToList();
            front = buttons.Single(b => b.Text == Loc.GetString("wg-drydock-side-front"));
            back = buttons.Single(b => b.Text == Loc.GetString("wg-drydock-side-back"));
            buy = buttons.Single(b => !b.ToggleMode);
        });

        await client.DoGuiEvent(pips, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Down, default, false,
            new Vector2(10000, 0), new Vector2(10000, 0)));
        await client.WaitAssertion(() =>
        {
            Press(front);
            Assert.That(pips.Selected, Is.EqualTo(3), "Picking a side should keep the picked tier.");
            Press(buy);

            // The back has walls for tier 2 alone.
            Press(back);
            Assert.That(pips.Selected, Is.EqualTo(2), "A side without walls for the picked tier should start on one it has.");
            Press(buy);
        });

        Assert.That(orders, Is.EqualTo(new[]
        {
            (WGRefitSideOrder.Key("Line", WGRefitSide.Front), 3),
            (WGRefitSideOrder.Key("Line", WGRefitSide.Back), 2),
        }));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The window to fit everything starts with each line at its highest tier, asks the price of the picks, and takes no
    /// order until the drydock has answered for them.
    /// </summary>
    [Test]
    public async Task FitEverythingAsksBeforeItOrders()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var asked = new List<string>();
            var window = new WGDrydockFitAllWindow((_, _) => new List<WGDrydockReadoutRow>());
            window.OnQuote += asked.Add;
            window.UpdateState(State(1), id => id);

            var order = WGRefitBundle.Key(new List<(string, int)> { ("Line", 3) });
            var confirm = Descendants(window).OfType<WGWarnButton>().Single();
            Assert.That(asked, Is.EqualTo(new[] { order }), "The window should ask the price of every line at its highest tier.");
            Assert.That(confirm.Disabled, Is.True, "Nothing can be ordered before there is a price.");

            window.UpdateState(State(1), id => id);
            Assert.That(asked, Has.Count.EqualTo(1), "An unchanged state shouldn't ask again.");

            window.ShowQuote(new WGDrydockFitAllQuote { Order = "wg-all:0:Line#1", Price = 1 });
            Assert.That(confirm.Disabled, Is.True, "An answer to other picks shouldn't count.");

            window.ShowQuote(new WGDrydockFitAllQuote { Order = order, Price = 6, Lines = { ["Line"] = 6 } });
            Assert.That(confirm.Disabled, Is.False, "The order should be ready once it has a price.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An order refused because the price rose leaves the window open with the new price; one that went through closes it.
    /// </summary>
    [Test]
    public async Task FitEverythingStaysOpenWhenThePriceRose()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var orders = new List<string>();
            var asked = 0;
            var closed = false;
            var window = new WGDrydockFitAllWindow((_, _) => new List<WGDrydockReadoutRow>());
            window.OnQuote += _ => asked++;
            window.OnOrder += orders.Add;
            window.OnClose += () => closed = true;
            window.OpenCentered();
            window.UpdateState(State(1), id => id);

            var picks = new List<(string, int)> { ("Line", 3) };
            var order = WGRefitBundle.Key(picks);
            var confirm = Descendants(window).OfType<WGWarnButton>().Single();
            window.ShowQuote(new WGDrydockFitAllQuote { Order = order, Price = 6, Lines = { ["Line"] = 6 } });
            Confirm(confirm);
            Assert.That(orders, Is.EqualTo(new[] { WGRefitBundle.Key(picks, 6) }), "The order should carry the price that was shown.");
            Assert.That(asked, Is.EqualTo(2), "The price should be asked again after an order.");
            Assert.That(confirm.Disabled, Is.True, "The same order shouldn't go out twice.");

            window.ShowQuote(new WGDrydockFitAllQuote { Order = order, Price = 7, Lines = { ["Line"] = 7 } });
            Assert.That(closed, Is.False, "A price that rose should leave the window open.");
            Assert.That(confirm.Disabled, Is.False, "The new price should be ready to confirm.");

            Confirm(confirm);
            Assert.That(orders[^1], Is.EqualTo(WGRefitBundle.Key(picks, 7)), "The second order should carry the new price.");
            window.ShowQuote(new WGDrydockFitAllQuote { Order = order, Price = 7, Lines = { ["Line"] = 7 } });
            Assert.That(closed, Is.True, "The window should close once the order went through.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Where materials pay, the order carries the bill that was shown, a bill that rose keeps the window open, and a part
    /// put in the silos gets a new quote though no price changed.
    /// </summary>
    [Test]
    public async Task FitEverythingFollowsTheBill()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var orders = new List<string>();
            var asked = 0;
            var closed = false;
            var window = new WGDrydockFitAllWindow((_, _) => new List<WGDrydockReadoutRow>());
            window.OnQuote += _ => asked++;
            window.OnOrder += orders.Add;
            window.OnClose += () => closed = true;
            window.OpenCentered();

            WGDrydockConsoleState Stocked(int parts)
            {
                var state = State(1);
                state.PaysWithMaterials = true;
                state.StoredMaterials["Steel"] = 1000;
                state.StoredParts.Add(new WGDrydockStoredPart("Part", "Part", parts));
                return state;
            }

            window.UpdateState(Stocked(1), id => id);
            window.UpdateState(Stocked(1), id => id);
            Assert.That(asked, Is.EqualTo(1), "The same stock shouldn't ask again.");
            window.UpdateState(Stocked(2), id => id);
            Assert.That(asked, Is.EqualTo(2), "Another stored part should ask again.");

            var picks = new List<(string, int)> { ("Line", 3) };
            WGDrydockFitAllQuote Quote(int steel) => new()
            {
                Order = WGRefitBundle.Key(picks),
                Lines = { ["Line"] = 6 },
                Materials = { ["Steel"] = steel },
                Parts = { ["Part"] = 2 },
            };

            var confirm = Descendants(window).OfType<WGWarnButton>().Single();
            window.ShowQuote(Quote(100));
            Confirm(confirm);
            Assert.That(WGRefitBundle.ReadBill(orders[^1]), Is.EquivalentTo(new Dictionary<string, int> { ["Steel"] = 100, ["Part"] = 2 }));
            Assert.That(WGRefitBundle.TryParse(orders[^1], out _, out var read) && read.SequenceEqual(picks), Is.True, "The bill shouldn't get in the way of the picks.");

            window.ShowQuote(Quote(200));
            Assert.That(closed, Is.False, "A bill that rose should leave the window open.");
            Confirm(confirm);
            window.ShowQuote(Quote(200));
            Assert.That(closed, Is.True, "The window should close once the order went through.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Picking another side in the console window gets a new quote for it in the window to fit everything.</summary>
    [Test]
    public async Task FitEverythingFollowsTheSide()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var asked = new List<string>();
            var window = new WGDrydockConsoleWindow();
            window.OnFitAllQuote += asked.Add;
            window.UpdateState(SidedState());

            var buttons = Descendants(window).OfType<Button>().ToList();
            Press(buttons.Single(b => b.Text == Loc.GetString("wg-drydock-fit-all-key")));
            Press(buttons.Single(b => b.Text == Loc.GetString("wg-drydock-side-front")));
            Assert.That(asked, Is.EqualTo(new[]
            {
                WGRefitBundle.Key(new List<(string, int)> { ("Line", 3) }),
                WGRefitBundle.Key(new List<(string, int)> { (WGRefitSideOrder.Key("Line", WGRefitSide.Front), 3) }),
            }));
            window.CloseFitAll();
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Raises a warning button's confirmation, as its second press would.</summary>
    private static void Confirm(WGWarnButton button)
    {
        Assert.That(button.Disabled, Is.False, "Only an order with a price can be confirmed.");
        var confirmed = (Action<BaseButton.ButtonEventArgs>?) typeof(WGWarnButton)
            .GetField(nameof(WGWarnButton.OnConfirmed), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(button);
        confirmed!.Invoke(new BaseButton.ButtonEventArgs(button,
            new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, default, true, default, default)));
    }

    /// <summary>Raises a button's press. The window is never laid out here, so a click would miss it.</summary>
    private static void Press(BaseButton button)
    {
        Assert.That(button.Disabled, Is.False);
        var pressed = (Action<BaseButton.ButtonEventArgs>?) typeof(BaseButton)
            .GetField(nameof(BaseButton.OnPressed), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(button);
        pressed!.Invoke(new BaseButton.ButtonEventArgs(button,
            new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, BoundKeyState.Up, default, true, default, default)));
    }

    /// <summary>The stock line sold by the side: the front has walls for every tier, the back for tier 2 alone.</summary>
    private static WGDrydockConsoleState SidedState()
    {
        var state = State(1);
        foreach (var step in state.Upgrades[0].Steps)
        {
            step.Sides.Add(new WGDrydockSideEntry { Side = WGRefitSide.Front, Walls = 1, Price = step.Price });
            step.Sides.Add(new WGDrydockSideEntry { Side = WGRefitSide.Back, Walls = step.Tier == 2 ? 1 : 0, Price = step.Price });
        }

        return state;
    }

    /// <summary>A console state for a ship with one stock refit line of three tiers, which has no steps while a job runs.</summary>
    private static WGDrydockConsoleState State(int ship, bool working = false)
    {
        return new WGDrydockConsoleState
        {
            Ship = new NetEntity(ship),
            ShipName = "Twin",
            CraneCount = 1,
            Working = working,
            Upgrades = new List<WGDrydockUpgradeEntry>
            {
                new()
                {
                    Id = "Line",
                    Name = "Line",
                    Units = working ? 0 : 1,
                    MaxTier = 3,
                    NextTier = working ? 0 : 1,
                    Steps = Enumerable.Range(1, working ? 0 : 3).Select(tier => new WGDrydockRefitStep { Tier = tier, Price = tier }).ToList(),
                },
            },
        };
    }

    /// <summary>Every control under another, at any depth.</summary>
    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }
}

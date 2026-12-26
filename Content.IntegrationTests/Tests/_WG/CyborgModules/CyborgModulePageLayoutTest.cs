#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.CyborgModules;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.CyborgModules;

/// <summary>The Cyborg Modules page in the real character creator, at common window sizes.</summary>
[TestFixture]
[TestOf(typeof(WGCyborgModuleColumns))]
public sealed class CyborgModulePageLayoutTest
{
    private static readonly Vector2[] Windows = { new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440) };

    /// <summary>The creator in its own window during a round, from about the smallest one that is of use.</summary>
    private static readonly Vector2[] CreatorWindows = { new(1143, 744), new(1223, 783), new(1302, 822), new(1504, 902) };

    /// <summary>What that window's frame and title take.</summary>
    private static readonly Vector2 CreatorFrame = new(24, 64);

    /// <summary>Under this page height the page as a whole scrolls.</summary>
    private const float ShortPage = 250;

    /// <summary>
    /// The page's blocks keep clear of each other and inside the page, with everything in them, and three modules, the
    /// whole bill and how a module is lost are in view without scrolling.
    /// </summary>
    [TestCase(1f)]
    [TestCase(1.25f)]
    public async Task NothingOverlapsTest(float scale)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var client = pair.Client;
        var states = client.ResolveDependency<IStateManager>();
        var oldScale = client.CfgMan.GetCVar(CVars.DisplayUIScale);
        var oldAuto = client.CfgMan.GetCVar(CVars.ResAutoScaleEnabled);
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(client, () => states.CurrentState is LobbyState, 600);

        try
        {
            LobbyGui lobby = default!;
            HumanoidProfileEditor creator = default!;
            WGCyborgModuleEditor editor = default!;
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, false);
                client.CfgMan.SetCVar(CVars.DisplayUIScale, scale);
                lobby = ((LobbyState) states.CurrentState).Lobby!;
                lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
                creator = Descendants(lobby).OfType<HumanoidProfileEditor>().Single();
                creator.FindControl<TabContainer>("TabContainer").CurrentTab =
                    creator.FindControl<BoxContainer>("AugmentsTab").GetPositionInParent();
                editor = Descendants(creator).OfType<WGCyborgModuleEditor>().Single();
            });
            await pair.RunTicksSync(5);
            await client.WaitPost(() =>
            {
                var page = Descendants(creator).OfType<Button>().Single(button => button.Text == Loc.GetString("wg-cyborg-modules-page"));
                WGButtonTestInput.Click(page);

                // Two owned, one of them switched off, and two being bought for less than they cost.
                ProtoId<WGCyborgModulePrototype>[] owned = ["WGCyborgModuleCable", "WGCyborgModuleJetpack"];
                ProtoId<WGCyborgModulePrototype>[] order = ["WGCyborgModuleAdvancedSurgery", "WGCyborgModuleAdvancedTreatment"];
                editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human")
                    .WithBankBalance(1000)
                    .WithCyborgModules(owned, [owned[0]])
                    .WithCyborgModuleDraft([owned[0], .. order], order, []));
            });
            await pair.RunTicksSync(5);

            await client.WaitAssertion(() =>
            {
                Assert.That(editor.VisibleInTree, "The page isn't shown.");
                Assert.That(editor.UIScale, Is.EqualTo(scale).Within(0.01f));
                Assert.Multiple(() =>
                {
                    // Up and down again: at 1600 wide the shop is offered the width it had at 1280 in the other layout.
                    foreach (var window in Windows.Concat(Enumerable.Reverse(Windows)))
                    {
                        var size = window / scale;
                        lobby.Measure(size);
                        lobby.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                        Check(editor, $"{window} at {scale}");
                    }

                    if (scale > 1)
                        return;

                    var setup = Descendants(lobby).OfType<CharacterSetupGui>().Single();
                    foreach (var window in CreatorWindows.Concat(Enumerable.Reverse(CreatorWindows)))
                    {
                        var size = window - CreatorFrame;
                        setup.Measure(size);
                        setup.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                        Assert.That(editor.Parent!.Height, Is.GreaterThanOrEqualTo(ShortPage), $"The creator leaves the page no height at {window}.");
                        Check(editor, $"creator window {window}");
                    }
                });
            });
        }
        finally
        {
            await client.WaitPost(() =>
            {
                client.CfgMan.SetCVar(CVars.DisplayUIScale, oldScale);
                client.CfgMan.SetCVar(CVars.ResAutoScaleEnabled, oldAuto);
            });
            await pair.RunTicksSync(3);
        }

        await pair.CleanReturnAsync();
    }

    private static void Check(WGCyborgModuleEditor editor, string context)
    {
        var page = editor.Parent!;
        var panels = Descendants(editor)
            .Where(control => control.VisibleInTree && control.Name is "ShopPanel" or "ListPanel" or "BillPanel" or "BillBar")
            .ToArray();
        var bill = panels.Single(panel => panel.Name is "BillPanel" or "BillBar");
        Assert.That(panels, Has.Length.EqualTo(bill.Name == "BillBar" ? 2 : 3), context);

        // The page scrolls down, never sideways.
        InsideAcross(editor, page, context);
        foreach (var panel in panels)
        {
            Assert.That(panel.Width, Is.GreaterThan(200), $"{context}: {panel.Name} has no room.");
            InsideAcross(panel, page, context);
            InsideDown(panel, editor, context);
            foreach (var control in Contents(panel))
                InsideAcross(control, panel, context);
        }

        for (var i = 0; i < panels.Length; i++)
        {
            foreach (var other in panels.Skip(i + 1))
                Assert.That(Overlap(panels[i], other), Is.False, $"{context}: {panels[i].Name} and {other.Name} overlap.");
        }

        foreach (var control in Contents(bill))
            InsideDown(control, bill, context);

        if (page.Height < ShortPage)
            return;

        InsideDown(bill, page, context);
        Assert.That(Contents(bill).OfType<Label>().Any(label => label.Text == Loc.GetString("wg-augments-bill-total")), $"{context}: the bill has no total.");

        var rule = Descendants(editor).Single(control => control.VisibleInTree && control.Name == "LossRule");
        Assert.That(rule.Height, Is.GreaterThan(10), $"{context}: how a module is lost isn't shown.");
        InsideDown(rule, page, context);

        var scroll = Descendants(editor).Single(control => control.Name == "ModuleScroll");
        var cards = Descendants(scroll).Where(control => control.Name == "ModuleCard").Take(3).ToList();
        Assert.That(cards, Has.Count.EqualTo(3), context);
        InsideDown(scroll, page, context);
        foreach (var card in cards)
            InsideDown(card, scroll, context);
    }

    private static IEnumerable<Control> Contents(Control panel)
    {
        return Descendants(panel).Where(control => control.VisibleInTree && control is Label or RichTextLabel or BaseButton);
    }

    private static void InsideDown(Control inner, Control outer, string context)
    {
        Assert.That(inner.GlobalRect.Top, Is.GreaterThanOrEqualTo(outer.GlobalRect.Top - 1), $"{context}: {inner} {inner.Name} is above {outer.Name}.");
        Assert.That(inner.GlobalRect.Bottom, Is.LessThanOrEqualTo(outer.GlobalRect.Bottom + 1), $"{context}: {inner} {inner.Name} is below {outer.Name}.");
    }

    private static void InsideAcross(Control inner, Control outer, string context)
    {
        Assert.That(inner.GlobalRect.Left, Is.GreaterThanOrEqualTo(outer.GlobalRect.Left - 1), $"{context}: {inner} leaves {outer} on the left.");
        Assert.That(inner.GlobalRect.Right, Is.LessThanOrEqualTo(outer.GlobalRect.Right + 1), $"{context}: {inner} leaves {outer} on the right.");
    }

    private static bool Overlap(Control a, Control b)
    {
        var (first, second) = (a.GlobalRect, b.GlobalRect);
        return first.Left < second.Right - 1 && second.Left < first.Right - 1 && first.Top < second.Bottom - 1 && second.Top < first.Bottom - 1;
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}

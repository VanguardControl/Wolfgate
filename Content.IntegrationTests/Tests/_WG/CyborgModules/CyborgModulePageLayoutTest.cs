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

    /// <summary>
    /// The shop, the start modules and the bill keep clear of each other and inside the page, with everything in them, and
    /// where they are side by side the bill is in view without scrolling.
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
        var shop = Named(editor, "ShopPanel");
        var list = Named(editor, "ListPanel");
        var bill = Named(editor, "BillPanel");
        var panels = new[] { shop, list, bill };

        // The page scrolls down, never sideways.
        InsideAcross(editor, page, context);
        foreach (var panel in panels)
        {
            Assert.That(panel.Width, Is.GreaterThan(200), $"{context}: {panel.Name} has no room.");
            InsideAcross(panel, page, context);
            Assert.That(panel.GlobalRect.Top, Is.GreaterThanOrEqualTo(editor.GlobalRect.Top - 1), $"{context}: {panel.Name} is above the page.");
            Assert.That(panel.GlobalRect.Bottom, Is.LessThanOrEqualTo(editor.GlobalRect.Bottom + 1), $"{context}: {panel.Name} is below the page.");
            foreach (var control in Descendants(panel).Where(control => control.VisibleInTree && control is Label or RichTextLabel or BaseButton))
                InsideAcross(control, panel, context);
        }

        for (var i = 0; i < panels.Length; i++)
        {
            foreach (var other in panels.Skip(i + 1))
                Assert.That(Overlap(panels[i], other), Is.False, $"{context}: {panels[i].Name} and {other.Name} overlap.");
        }

        foreach (var control in Descendants(bill).Where(control => control.VisibleInTree && control is Label or RichTextLabel or BaseButton))
            Assert.That(control.GlobalRect.Bottom, Is.LessThanOrEqualTo(bill.GlobalRect.Bottom + 1), $"{context}: {control} sticks out of the bill.");

        if (shop.GlobalRect.Right <= bill.GlobalRect.Left)
            Assert.That(bill.GlobalRect.Bottom, Is.LessThanOrEqualTo(page.GlobalRect.Bottom + 1), $"{context}: the bill has to be scrolled to.");
        else
            Assert.That(bill.GlobalRect.Bottom, Is.LessThanOrEqualTo(shop.GlobalRect.Top + 1), $"{context}: the bill isn't over the shop.");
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

    private static Control Named(Control root, string name) => Descendants(root).Single(control => control.Name == name);

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));
    }
}

#nullable enable
using System.Collections.Generic;
using Content.Client._WG.Blueprints;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.Blueprints;
using Content.Shared._WG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
                    var colours = new HashSet<Color>();
                    Collect(window, colours);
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

    private static void Collect(Control control, HashSet<Color> colours)
    {
        if (control is PanelContainer { PanelOverride: StyleBoxFlat box })
            colours.Add(box.BackgroundColor);

        foreach (var child in control.Children)
        {
            Collect(child, colours);
        }
    }
}

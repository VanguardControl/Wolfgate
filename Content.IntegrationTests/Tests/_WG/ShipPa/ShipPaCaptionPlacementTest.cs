#nullable enable
using System.Linq;
using Content.Client._WG.ShipPa;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.ShipPa;
using Content.Shared.CCVar;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.ShipPa;

/// <summary>The PA caption sits in the middle of the game view, which isn't the window's middle with chat beside it.</summary>
[TestFixture]
[TestOf(typeof(ShipPaMeshSystem))]
public sealed class ShipPaCaptionPlacementTest : InteractionTest
{
    [Test]
    public async Task CaptionIsCentredOnTheGameView()
    {
        var config = Client.ResolveDependency<IConfigurationManager>();
        var layout = config.GetCVar(CCVars.UILayout);
        try
        {
            await Client.WaitPost(() =>
            {
                config.SetCVar(CCVars.UILayout, "Separated");
                var grid = CEntMan.GetComponent<TransformComponent>(CPlayer).GridUid!.Value;
                CEntMan.AddComponent<ShipPaBroadcastComponent>(grid).Broadcasts.Add(new ShipPaBroadcast
                    { Id = 9401, Caption = "Hold for docking.", Priority = 30, Loop = true });
            });
            await RunTicks(10);

            await Client.WaitAssertion(() =>
            {
                var view = ((InGameScreen) UiMan.ActiveScreen!).GetWidget<MainViewport>()!;
                var panel = UiMan.PopupRoot.Children.OfType<PanelContainer>().Single(c => c.Name == "ShipPaSubtitle");

                Assert.That(panel.Visible, Is.True);
                Assert.That(view.Width, Is.LessThan(UiMan.PopupRoot.Width), "chat has a pane of its own");
                Assert.That(panel.GlobalPosition.X + panel.Width / 2f,
                    Is.EqualTo(view.GlobalPosition.X + view.Width / 2f).Within(2f));
            });
        }
        finally
        {
            await Client.WaitPost(() => config.SetCVar(CCVars.UILayout, layout));
        }
    }
}

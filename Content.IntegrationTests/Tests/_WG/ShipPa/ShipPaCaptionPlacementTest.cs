#nullable enable
using System.Linq;
using Content.Client._WG.ShipPa;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.ShipPa;
using Content.Server.Power.Components;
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

        // Announcing takes a working speaker on the ship.
        await Server.WaitPost(() =>
        {
            var speaker = SEntMan.SpawnAttachedTo("WGWallmountShipPaSpeaker", MapData.GridCoords);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(speaker).NeedsPower = false;
        });
        await RunTicks(20);

        try
        {
            await Client.WaitPost(() => config.SetCVar(CCVars.UILayout, "Separated"));

            // Announced by the server, as in play: a broadcast added to the client's copy of the grid never showed.
            await Server.WaitAssertion(() => Assert.That(
                SEntMan.System<ShipPaSystem>().Announce(MapData.Grid.Owner, "Hold for docking."), Is.True));
            await RunTicks(15);

            await Client.WaitAssertion(() =>
            {
                var grid = CEntMan.GetComponent<TransformComponent>(CPlayer).GridUid;
                Assert.That(CEntMan.HasComponent<ShipPaBroadcastComponent>(grid), Is.True,
                    "the announcement reached the listener's ship");

                var panel = UiMan.PopupRoot.Children.OfType<PanelContainer>()
                    .SingleOrDefault(c => c.Name == "ShipPaSubtitle");
                Assert.That(panel, Is.Not.Null, "the caption was drawn");
                Assert.That(panel!.Visible, Is.True);

                var view = ((InGameScreen) UiMan.ActiveScreen!).GetWidget<MainViewport>()!;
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

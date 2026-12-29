using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Wheel;
using Content.Server._WG.Psionics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared.Actions;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>A new psion's client receives their component and actions, and the wheel lays them out.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicWheelSystem))]
public sealed class WGPsionicWheelTest
{
    [Test]
    public async Task TheWheelShowsALatentsCore()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var mob = server.EntMan.Spawn("MobHuman", new MapCoordinates(new Vector2(0f, 0f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            var system = server.System<WGPsionicsSystem>();
            var psion = system.MakePsion(mob).Value;
            var actions = server.System<SharedActionsSystem>();
            foreach (var button in new[] { psion.Comp.EsperAction, psion.Comp.EyesAction })
            {
                Assert.That(actions.TryGetActionData(button, out var data) && data.AutoPopulate,
                    "The window and the closed-eye view each belong on the hotbar.");
            }

            foreach (var action in psion.Comp.Actions.Values)
            {
                Assert.That(actions.TryGetActionData(action, out var power) && !power.AutoPopulate,
                    "An earned power should never take a hotbar slot automatically.");
            }

            system.SetHolds(psion, 1);
            Assert.That(system.TryCast(psion, "WGPsionicResonance", mob, null), Is.False);
            Assert.That(psion.Comp.Holds, Is.EqualTo(1), "A refused diagnostic spent a Hold.");
        });

        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var wheel = client.System<WGPsionicWheelSystem>();
            var prototypes = client.ProtoMan;
            Assert.That(wheel.LocalPsion(), Is.Not.Null, "the client never received its own psion component.");

            var view = new WGPsionicWheelView();
            wheel.Page = WGPsionicWheelPage.Powers;
            wheel.Refresh(view);
            Assert.That(view.Page, Is.EqualTo(WGPsionicWheelPage.Powers));
            Assert.That(view.Find("WGPsionicResonance")?.Action, Is.Not.Null);

            var centre = view.Find(WGPsionicWheelRing.Centre, 0);
            Assert.That(centre?.Power?.ID, Is.EqualTo(WGPsionics.BeStill), "Be Still should be the centre.");
            Assert.That(centre!.Action, Is.Not.Null, "the centre has no action behind it on the client.");

            var overdraw = view.Find(WGPsionics.Overdraw);
            Assert.That(overdraw, Is.Not.Null, "Overdraw has no cell.");
            Assert.That(overdraw!.Ring, Is.EqualTo(WGPsionicWheelRing.Outer));
            Assert.That(overdraw.Action, Is.Not.Null);

            var inner = 0;
            foreach (var cell in view.Cells)
            {
                if (cell.Ring == WGPsionicWheelRing.Inner)
                {
                    inner++;
                    Assert.That(cell.Power, Is.Null, "a latent has no discipline powers yet.");
                }
            }

            Assert.That(inner, Is.EqualTo(WGPsionicWheelLayout.InnerCells), "unearned inner slots should still be drawn.");

            // The Undercurrent page, if this psion has one, is centred on its first power.
            string first = null;
            foreach (var id in wheel.LocalPsion()!.Powers)
            {
                if (prototypes.Index(id).Page == WGPsionicPage.Undercurrent)
                {
                    first = id;
                    break;
                }
            }

            Assert.That(view.HasUndercurrent, Is.EqualTo(first != null));
            if (first == null)
                return;

            wheel.Page = WGPsionicWheelPage.Undercurrent;
            wheel.Refresh(view);
            wheel.Page = WGPsionicWheelPage.Powers;
            Assert.That(view.Page, Is.EqualTo(WGPsionicWheelPage.Undercurrent));
            Assert.That(view.Find(WGPsionicWheelRing.Centre, 0)?.Power?.ID, Is.EqualTo(first));
            Assert.That(view.Find(WGPsionics.BeStill), Is.Null, "Be Still belongs to the Powers page.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The colour's corner takes the wheel's place on a screen too low for both, and gives it back.</summary>
    [Test]
    public async Task TheColourFitsALowScreen()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var mob = server.EntMan.Spawn("MobHuman", new MapCoordinates(Vector2.Zero, map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            server.System<WGPsionicsSystem>().MakePsion(mob);
        });

        var wheel = client.System<WGPsionicWheelSystem>();
        for (var i = 0; i < 200 && wheel.LocalPsion() == null; i++)
        {
            await pair.RunTicksSync(1);
        }

        WGPsionicWheelPopup popup = null;
        WGPsionicWheelCanvas ring = null;
        WGPsionicWheelSettings corner = null;
        Button colour = null;
        Button powers = null;
        await client.WaitPost(() =>
        {
            client.CfgMan.SetCVar(CVars.ResAutoScaleUpperY, 720); // Else the scale shrinks to make room.
            popup = new WGPsionicWheelPopup(wheel);
            popup.OpenOnCursor();
            ring = Descendants(popup).OfType<WGPsionicWheelCanvas>().Single();
            corner = Descendants(popup).OfType<WGPsionicWheelSettings>().Single();
            colour = Named("wg-psionics-wheel-settings");
            powers = Named("wg-psionics-wheel-page-powers");
        });

        foreach (var back in new[] { colour, powers })
        {
            await Click(client, colour);
            await client.WaitAssertion(() =>
            {
                Assert.That(popup.Parent!.Height, Is.EqualTo(720f), "This test needs a screen too low for the wheel and the colour.");
                Assert.That(corner.Visible, Is.True, "The colour's corner should be open.");
                Assert.That(ring.Visible, Is.False, "The wheel should make room for the colour.");
                Assert.That(corner.GlobalPosition.Y + corner.Height, Is.LessThanOrEqualTo(720f), "The colour runs off the screen.");

                var height = corner.Height + corner.Margin.SumVertical;
                corner.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity)); // Its full height, whatever room it got.
                Assert.That(height, Is.GreaterThanOrEqualTo(corner.DesiredSize.Y), "The sliders are squeezed.");
            });

            await Click(client, back);
            await client.WaitAssertion(() =>
            {
                Assert.That(corner.Visible, Is.False, $"{back.Text} should have closed the colour's corner.");
                Assert.That(ring.Visible, Is.True, $"{back.Text} should have brought the wheel back.");
            });
        }

        await client.WaitPost(() =>
        {
            popup.Close();
            popup.Orphan();
        });
        await pair.CleanReturnAsync();

        Button Named(string text)
        {
            var name = Loc.GetString(text);
            return Descendants(popup).OfType<Button>().Single(b => b.Text == name);
        }
    }

    /// <summary>Presses and lets go of a button in its middle, once the client has laid it out.</summary>
    private static async Task Click(RobustIntegrationTest.ClientIntegrationInstance client, Control button)
    {
        await client.WaitRunTicks(1);
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var middle = new ScreenCoordinates(button.GlobalPixelPosition + button.PixelSize / 2, WindowId.Main);
            await client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, middle, true, button.Size / 2f, button.PixelSize / 2));
        }

        await client.WaitRunTicks(1);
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

    /// <summary>What is under the pointer hides only powers cast on a thing: a spot or no target at all is always there.</summary>
    [Test]
    public async Task OnlyAPowerCastOnAThingIsHiddenForWhatIsUnderThePointer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var power in server.ProtoMan.EnumeratePrototypes<WGPsionicPowerPrototype>())
                {
                    var action = server.ProtoMan.Index(power.Action);
                    if (!action.TryComp<WorldTargetActionComponent>(out _, server.EntMan.ComponentFactory)
                        && !action.TryComp<InstantActionComponent>(out _, server.EntMan.ComponentFactory))
                        continue;

                    foreach (var cursor in Enum.GetValues<WGCursorKind>())
                    {
                        Assert.That(WGPerception.Matches(power.Context, cursor),
                            $"{power.ID} is gone from the wheel over {cursor}.");
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}

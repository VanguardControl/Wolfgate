using System;
using System.Numerics;
using Content.Client._WG.Psionics.Wheel;
using Content.Server._WG.Psionics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared.Actions;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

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

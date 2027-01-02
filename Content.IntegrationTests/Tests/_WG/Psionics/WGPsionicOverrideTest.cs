#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Machines;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Machines;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Override: things across the room answer to a psion as they would to their own hand, and no better.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicOverrideSystem))]
public sealed class WGPsionicOverrideTest
{
    private const string Discipline = "WGPsionicNull";

    [Test]
    public async Task ThingsAcrossTheRoomAnswerAsTheyWouldByHand()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var ui = server.System<UserInterfaceSystem>();
        var hands = server.System<SharedHandsSystem>();
        var at = new Vector2(900f, 700f);
        EntityUid mob = default, door = default, locked = default, button = default, console = default, crowbar = default,
            desk = default, lathe = default, paper = default, pen = default;
        Entity<WGPsionComponent> ent = default;

        EntityUid Place(string proto, float x, float y)
        {
            var uid = entMan.Spawn(proto, new MapCoordinates(at + new Vector2(x, y), map.MapId));
            if (entMan.TryGetComponent<ApcPowerReceiverComponent>(uid, out var receiver))
                receiver.NeedsPower = false;
            return uid;
        }

        bool Work(EntityUid target)
        {
            psionics.SetHolds(ent, 1);
            var worked = psionics.TryCast(ent, "WGPsionicOverride", target, null);
            Assert.That(ent.Comp!.Holds, Is.EqualTo(worked ? 0 : 1), "it cost something else than one Focus, or a refusal cost any.");
            return worked;
        }

        bool Open(EntityUid target)
        {
            return ui.IsUiOpen(target, entMan.GetComponent<ActivatableUIComponent>(target).Key!, mob);
        }

        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = Place("MobHuman", 0f, 0f);
            door = Place("WoodDoor", 7f, 0f);
            locked = Place("AirlockCommandLocked", -7f, 0f);
            button = Place("SignalButton", 0f, 7f);
            console = Place("ComputerCrewMonitoring", 0f, -7f);
            crowbar = Place("Crowbar", 3f, 3f);
            desk = Place("WGEsperLabControl", -6f, -6f);
            lathe = Place("Autolathe", 6f, -6f);
            ent = psionics.MakePsion(mob, 2, Discipline)!.Value;
        });

        // Machines see their power about a second later.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Work(crowbar), Is.False, "there is nothing on a crowbar to work.");

            Assert.That(Work(door), "a door anybody can open stayed shut.");
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Opening));
            Assert.That(Work(door), Is.False, "a door already on the move was worked again.");

            Assert.That(Work(locked), Is.False, "a door opened for somebody it doesn't know.");
            Assert.That(entMan.GetComponent<DoorComponent>(locked).State, Is.EqualTo(DoorState.Closed));

            var before = entMan.GetComponent<SignalSwitchComponent>(button).State;
            Assert.That(Work(button), "a button wasn't pressed.");
            Assert.That(entMan.GetComponent<SignalSwitchComponent>(button).State, Is.Not.EqualTo(before));

            Assert.That(Work(lathe), Is.False, "a lathe was run with no hand on it.");
            Assert.That(Work(desk), "Lab Control wasn't opened.");
            Assert.That(Open(desk));
            Assert.That(Work(console), "a console wasn't opened.");
            Assert.That(Open(console));
            Assert.That(Open(desk), Is.False, "they had two consoles open at once.");
        });

        // Far too far for a hand, and it stays open while they can see it.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Open(console), "the window closed as if they had walked away.");

            var slot = new BoundUserInterfaceMessageAttempt(mob, console, entMan.GetComponent<ActivatableUIComponent>(console).Key!,
                new ItemSlotButtonPressedEvent("slot"));
            entMan.EventBus.RaiseEvent(EventSource.Local, ref slot);
            Assert.That(slot.Cancelled, "they took something out of a slot across the room.");

            paper = Place("Paper", 0f, -6.5f);
            pen = Place("Pen", 0.5f, 0f);
            Assert.That(hands.TryPickupAnyHand(mob, paper), Is.False, "what the console printed flew into their hand.");
            Assert.That(hands.TryPickupAnyHand(mob, pen), "they couldn't pick up what lay at their feet.");

            server.System<SharedTransformSystem>().SetWorldPosition(mob, at + new Vector2(0f, 30f));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Open(console), Is.False, "the window followed them out of sight.");
            Assert.That(entMan.HasComponent<WGPsionicOverridingComponent>(mob), Is.False);
            foreach (var uid in new[] { mob, door, locked, button, console, crowbar, desk, lathe, paper })
            {
                entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }
}

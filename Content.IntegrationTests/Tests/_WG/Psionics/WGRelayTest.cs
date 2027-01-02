using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Undertow;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Exercises both sides of a portable study on a real powered deck.</summary>
[TestFixture]
public sealed class WGRelayTest
{
    [Test]
    public async Task VoluntaryControlWithdrawalAndEchoHunt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var relay = server.System<WGRelaySystem>();
        var inventory = server.System<InventorySystem>();
        var verbs = server.System<SharedVerbSystem>();
        var monitor = server.System<WGRelayMonitorSystem>();
        var transform = server.System<SharedTransformSystem>();
        var powers = server.System<WGPsionicsSystem>();
        var floor = server.System<SharedMapSystem>();
        EntityUid user = default, handler = default, mat = default, screen = default, meter = default;
        EntityUid interrupted = default, expired = default;
        var coils = new List<EntityUid>();
        EntityCoordinates At(float x, float y) => new(map.Grid, x + .5f, y + .5f);

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            for (var x = -2; x <= 4; x++)
            for (var y = -1; y <= 3; y++)
                floor.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            handler = em.SpawnAtPosition("MobHuman", At(0, 0));
            user = em.SpawnAtPosition("MobHuman", At(2, 0));
            var cloak = em.SpawnAtPosition("WGEsperHandlerRelay", At(0, 0));
            Assert.That(inventory.TryEquip(handler, cloak, "neck", silent: true));
            void ToggleHood()
            {
                var verb = verbs.GetLocalVerbs(cloak, handler, typeof(EquipmentVerb)).Single();
                verbs.ExecuteVerb(verb, handler, cloak);
            }
            ToggleHood();
            Assert.That(inventory.TryGetSlotEntity(handler, "head", out var hood));
            Assert.That(em.HasComponent<WGRelayHoodComponent>(hood!.Value));
            Assert.That(em.GetComponent<ClothingComponent>(cloak).EquippedPrefix, Is.EqualTo("sealed"));
            ToggleHood();
            Assert.That(em.GetComponent<ClothingComponent>(cloak).EquippedPrefix, Is.Null);
            screen = em.SpawnAtPosition("WGEsperLabTerminal", At(-1, -1));
            meter = em.SpawnAtPosition("WGEsperFieldMeter", At(0, 0));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(handler, meter));
            mat = relay.Deploy(handler)!.Value;
            Assert.That(relay.Deploy(handler), Is.Null, "Mats overlapped.");
            var state = em.GetComponent<WGRelayFloorComponent>(mat);
            relay.Tap((mat, state), handler);
            Assert.That(state.State, Is.EqualTo(1));
            transform.SetCoordinates(user, At(1, 0));
            relay.Tap((mat, state), user);
            Assert.That(state.Volunteer, Is.EqualTo(user));
            relay.Tap((mat, state), handler);
            Assert.That(state.Volunteer, Is.EqualTo(user), "Operator answered on behalf of the subject.");
            relay.Tap((mat, state), user);
            Assert.That(state.Result, Is.Not.Null);
            relay.Tap((mat, state), handler);
            Assert.That(state.State, Is.Zero, "The occupied pad was treated as an empty control.");
            transform.SetCoordinates(user, At(2, 0));
            relay.Tap((mat, state), handler);
            transform.SetCoordinates(user, At(1, 0));
            relay.Tap((mat, state), user);
            transform.SetCoordinates(user, At(2, 0));
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var state = em.GetComponent<WGRelayFloorComponent>(mat);
            Assert.That(state.State, Is.EqualTo(3));
            Assert.That(state.Volunteer, Is.Null);
            Assert.That(state.Result, Is.Null);
            relay.Tap((mat, state), handler);
            transform.SetCoordinates(user, At(1, 0));
            relay.Tap((mat, state), user);
            Assert.That(relay.StartHunt(handler), Is.Null);
            for (var i = 0; i < 3; i++)
            {
                var coil = em.SpawnAtPosition("WGEsperHuntCoil", At(i, 2));
                server.System<PowerReceiverSystem>().SetNeedsPower(coil, false);
                if (!em.GetComponent<TransformComponent>(coil).Anchored)
                    transform.AnchorEntity(coil);
                coils.Add(coil);
            }
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var state = em.GetComponent<WGRelayFloorComponent>(mat);
            foreach (var coil in coils)
            {
                Assert.That(em.GetComponent<TransformComponent>(coil).Anchored, Is.True);
                Assert.That(server.System<PowerReceiverSystem>().IsPowered(coil), Is.True);
            }
            var hunt = verbs.GetLocalVerbs(meter, handler, typeof(AlternativeVerb)).Single();
            verbs.ExecuteVerb(hunt, handler, meter);
            var view = monitor.Sample((screen, em.GetComponent<WGRelayMonitorComponent>(screen)));
            Assert.That(view.Hunt, Is.True, "The meter failed to start Echo Hunt in hand.");
            Assert.That(view.LiveCoils, Is.EqualTo(3));
            Assert.That(view.Recording, Is.EqualTo(1));
            var target = relay.StartHunt(handler);
            Assert.That(target, Is.Not.Null);
            Assert.That(relay.StartHunt(user), Is.EqualTo(target));
            var psion = powers.MakePsion(user, 6, "WGPsionicKinesis", "WGPsionicEcho").Value;
            powers.SetHolds(psion, 6);
            server.System<WGPsionicUndertowSystem>().ToggleLook(user);
            var sample = server.System<WGFieldPerceptionSystem>().Read(user, map.MapUid,
                transform.GetMapCoordinates(user), em.GetComponent<WGPsionicLookingComponent>(user));
            Assert.That(sample, Is.Not.Null);
            var magnetic = sample!.Contacts.FindAll(c => (c.Bands & WGFieldBand.Magnetic) != 0);
            Assert.That(magnetic.Count, Is.EqualTo(1));
            Assert.That(magnetic[0].Target, Is.EqualTo(em.GetNetEntity(target!.Value)));
            var before = psion.Comp.Holds;
            Assert.That(powers.TryCast(psion, "WGPsionicResonance", target, null));
            Assert.That(psion.Comp.Holds, Is.EqualTo(before - 1));
            Assert.That(em.GetComponent<WGRelayNodeComponent>(target.Value).Started, Is.Null);
            Assert.That(em.GetComponent<WGMagneticSignatureComponent>(target.Value).Radius, Is.Zero);
            Assert.That(state.Result, Is.Not.Null);
            Assert.That(state.Volunteer, Is.Null);
            var after = monitor.Sample((screen, em.GetComponent<WGRelayMonitorComponent>(screen)));
            Assert.That(after.Hunt, Is.False);
            Assert.That(after.Reading, Is.EqualTo(state.Result));
            Assert.That(after.Recording, Is.Zero);
            interrupted = relay.StartHunt(handler)!.Value;
            transform.Unanchor(interrupted);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGRelayNodeComponent>(interrupted).Started, Is.Null);
            Assert.That(em.GetComponent<WGMagneticSignatureComponent>(interrupted).Radius, Is.Zero);
            expired = relay.StartHunt(handler)!.Value;
            Assert.That(expired, Is.Not.EqualTo(interrupted));
            em.GetComponent<WGRelayNodeComponent>(expired).Started -= TimeSpan.FromSeconds(91);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGRelayNodeComponent>(expired).Started, Is.Null);
            Assert.That(em.GetComponent<WGMagneticSignatureComponent>(expired).Radius, Is.Zero);
            Assert.That(monitor.Sample((screen, em.GetComponent<WGRelayMonitorComponent>(screen))).Hunt, Is.False);
            foreach (var coil in coils)
                em.DeleteEntity(coil);
            em.DeleteEntity(screen);
            em.DeleteEntity(handler);
            em.DeleteEntity(user);
            em.DeleteEntity(mat);
        });

        await pair.CleanReturnAsync();
    }
}

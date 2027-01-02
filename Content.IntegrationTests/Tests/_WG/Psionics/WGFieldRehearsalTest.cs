#if DEBUG
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Psionics.Lab;
using Content.Shared.Paper;
using Content.Server._WG.Psionics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Server.Atmos.EntitySystems;
using Content.Server._WG.Wolfmed.Life;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Test the actual Debug launcher room and seat. A separate fixture would miss layout regressions.</summary>
[TestFixture]
public sealed class WGFieldRehearsalTest
{
    [Test]
    public async Task BothSeatsStartInAirWithTheTrialEquipment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var room = server.System<WGFieldRehearsal>();
        var air = server.System<AtmosphereSystem>();
        EntityUid grid = default, esper = default, handler = default;
        await server.WaitAssertion(() =>
        {
            grid = room.MakeRoom();
            esper = em.SpawnAtPosition("MobHuman", new EntityCoordinates(grid, -3.5f, .5f));
            handler = em.SpawnAtPosition("MobHuman", new EntityCoordinates(grid, -5.5f, .5f));
            foreach (var id in new[] { esper, handler })
                Assert.That(air.GetContainingMixture(id)?.Pressure, Is.InRange(98f, 104f), "spawn pressure");

            var subject = room.SeatEsper(esper).Value;
            Assert.That(subject.Comp.Holds, Is.EqualTo(6));
            var available = subject.Comp.Powers.Select(power => power.Id).ToArray();
            Assert.That(available, Does.Contain("WGPsionicResonance"));
            Assert.That(available, Does.Contain("WGPsionicExchange"));
            Assert.That(available, Does.Contain("WGPsionicPair"));
            Assert.That(available, Does.Contain("WGPsionicTempest"));
            Assert.That(available, Does.Contain("WGPsionicKingTide"));
        });

        await pair.RunTicksSync((int) server.Timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            foreach (var id in new[] { esper, handler })
            {
                Assert.That(air.GetContainingMixture(id)?.Pressure, Is.InRange(98f, 104f));
                Assert.That(server.System<WolfmedVacuumSystem>().IsExposed(id), Is.False);
            }

            // A door, a jetpack and a radar, and one shrine at the end of the lanterns. The way there can be breathed.
            var home = em.GetComponent<TransformComponent>(grid);
            var shrines = new List<MapCoordinates>();
            var afloat = em.EntityQueryEnumerator<WGPsionicShrineComponent, TransformComponent>();
            while (afloat.MoveNext(out _, out _, out var place))
            {
                if (place.MapID == home.MapID)
                    shrines.Add(server.System<SharedTransformSystem>().GetMapCoordinates(place));
            }
            Assert.That(shrines, Has.Count.EqualTo(1));
            Assert.That(shrines[0].Position.Length(), Is.EqualTo(WGFieldRehearsal.ShrineDistance).Within(1f));
            var visitor = em.Spawn("MobHuman", shrines[0]);
            Assert.That(air.GetContainingMixture(visitor)?.Pressure, Is.InRange(98f, 104f), "pressure at the shrine");
            em.DeleteEntity(visitor);

            var deck = new List<string>();
            var cards = new List<string>();
            WGEsperLabControlComponent control = null;
            var query = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.GridUid != grid || meta.EntityPrototype is not { } proto)
                    continue;
                deck.Add(proto.ID);
                if (proto.ID == "WGEsperLabControl")
                    control = em.GetComponent<WGEsperLabControlComponent>(uid);
                if (proto.ID == "Paper")
                    cards.Add(em.GetComponent<PaperComponent>(uid).Content);
            }
            foreach (var item in new[] { "WGEsperLabTerminal", "WGEsperFieldMeter", "WGEsperTestMat",
                         "WGEsperThermalBench", "WGEsperMindScanner", "WGMeditationChamber",
                         "WGEsperPatientMonitor", "AirlockGlass", "JetpackBlueFilled", "HandHeldMassScanner" })
                Assert.That(deck, Does.Contain(item), item);
            Assert.That(cards.Count(text => text.Length > 200), Is.EqualTo(2), "Each seat needs a readable briefing.");
            Assert.That(deck.Count(id => id == "WGEsperHuntCoil"), Is.EqualTo(3));
            foreach (var (prototype, _, _) in WGEsperLabRoomKit.Fixtures)
                Assert.That(deck, Does.Contain(prototype), prototype);
            Assert.That(deck.Count(id => id == "WGEsperTestPlate"), Is.EqualTo(4));
            Assert.That(control, Is.Not.Null);
            var lines = control!.Log.Count;
            Assert.That(server.System<WGRelaySystem>().StartHunt(handler), Is.Not.Null);
            Assert.That(control.Log.Count, Is.GreaterThan(lines), "Echo Hunt was not logged by Lab Control.");
        });

        // The east bay should be usable immediately, even on a sandbox with no grants in the database.
        var powers = server.System<WGPsionicsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        foreach (var id in new[] { "WGPsionicTempest", "WGPsionicKingTide" })
        {
            await server.WaitAssertion(() =>
            {
                xforms.SetCoordinates(esper, new EntityCoordinates(grid, 3.5f, .5f));
                var spot = new EntityCoordinates(grid, 7.5f, .5f);
                var state = em.GetComponent<WGPsionComponent>(esper);
                powers.SetHolds((esper, state), 5);
                state.OverdrawArmed = false;
                Assert.That(powers.TryCast((esper, state), id, null, spot), Is.False, id + " came cheap");
                Assert.That(state.Holds, Is.EqualTo(5));
                state.OverdrawArmed = true;
                Assert.That(powers.TryCast((esper, state), id, null, spot), Is.True, id + " would not take a borrowed Hold");
                Assert.That(state.Holds, Is.Zero);
                Assert.That(state.Debt, Is.EqualTo(1));
                powers.SetHolds((esper, state), 0, 0);
            });
            await pair.RunTicksSync((int) server.Timing.TickRate * 4);
        }

        await server.WaitAssertion(() =>
        {
            server.System<SharedMapSystem>().DeleteMap(em.GetComponent<TransformComponent>(grid).MapID);
        });
        await pair.CleanReturnAsync();
    }
}
#endif

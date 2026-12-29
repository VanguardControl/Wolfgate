using System;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Machines;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Rouse: a dead machine runs on its psion for a while, and is as dead as before when that's over.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicRouseSystem))]
public sealed class WGPsionicRouseTest
{
    private const string Discipline = "WGPsionicNull";

    [Test]
    public async Task ADeadMachineRunsOnItsPsionForHalfAMinute()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var rouse = server.System<WGPsionicRouseSystem>();
        EntityUid mob = default, light = default, other = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var spot = new Vector2(500f, 800f);
            mob = entMan.Spawn("MobHuman", new MapCoordinates(spot, map.MapId));
            light = entMan.Spawn("Poweredlight", new MapCoordinates(spot + new Vector2(2f, 0f), map.MapId));
            other = entMan.Spawn("Poweredlight", new MapCoordinates(spot + new Vector2(-2f, 0f), map.MapId));
            var crowbar = entMan.Spawn("Crowbar", new MapCoordinates(spot + new Vector2(0f, 2f), map.MapId));
            var gun = entMan.Spawn("WeaponLaserGun", new MapCoordinates(spot + new Vector2(0f, -2f), map.MapId));
            server.System<PowerReceiverSystem>().SetPowerDisabled(other, true);
            var ent = psionics.MakePsion(mob, 1, Discipline).Value;

            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicRouse", crowbar, null), Is.False, "Rouse woke a crowbar.");
            Assert.That(psionics.TryCast(ent, "WGPsionicRouse", gun, null), Is.False, "Rouse loaded a gun.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "a refused Rouse wasn't refunded.");

            Assert.That(psionics.TryCast(ent, "WGPsionicRouse", light, null), "Rouse failed on a lamp with no power.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(light).NeedsPower, Is.False, "the lamp still wants power.");
            Assert.That(rouse.RousedBy(mob), Is.EqualTo(light));
            entMan.DeleteEntity(crowbar);
            entMan.DeleteEntity(gun);
        });

        // The power net looks at what it feeds about once a second.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(light).Powered, "the lamp never lit.");
            var ent = (mob, entMan.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(mob));
            psionics.SetHolds(ent, 1);
            Assert.That(rouse.Rouse(mob, light, TimeSpan.FromSeconds(30), out _), Is.False, "Rouse woke what was awake.");

            // One at a time: the next lets go of the last.
            Assert.That(rouse.Rouse(mob, other, TimeSpan.FromSeconds(2), out var why), why);
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(light).NeedsPower, "two machines ran on one Esper.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 5f));
        await server.WaitAssertion(() =>
        {
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(other);
            Assert.That(rouse.RousedBy(mob), Is.Null, "it went on past its time.");
            Assert.That(receiver.NeedsPower && !receiver.Powered, "the lamp stayed lit for nothing.");
            Assert.That(receiver.PowerDisabled, "somebody had switched it off, and it came back switched on.");

            Assert.That(rouse.Rouse(mob, light, TimeSpan.FromSeconds(30), out var why), why);
            server.System<SharedTransformSystem>().SetMapCoordinates(mob, new MapCoordinates(new Vector2(560f, 800f), map.MapId));
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(rouse.RousedBy(mob), Is.Null, "it ran on somebody sixty tiles away.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(light);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What stands on a grid that makes its own power needs none from the walls, and Null can still put it out and wake it.</summary>
    [Test]
    public async Task OnAGridThatPowersItselfMachinesStillGoDark()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var machines = server.System<WGPsionicMachinesSystem>();
        var rouse = server.System<WGPsionicRouseSystem>();
        EntityUid mob = default, light = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            entMan.EnsureComponent<WGSelfPoweredGridComponent>(map.Grid);
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            light = entMan.SpawnAttachedTo("Poweredlight", map.GridCoords);
            server.System<WGPsionicsSystem>().MakePsion(mob, 1, Discipline);
        });

        // The grid looks over what stands on it every two seconds.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 4f));
        await server.WaitAssertion(() =>
        {
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(light);
            Assert.That(!receiver.NeedsPower && receiver.Powered, "the grid didn't power the lamp.");
            Assert.That(rouse.Rouse(mob, light, TimeSpan.FromSeconds(30), out _), Is.False, "Rouse woke what was awake.");

            Assert.That(machines.HasPower(light) && machines.Kill(light, TimeSpan.FromSeconds(30)), "Null found nothing in the lamp.");
            Assert.That(receiver.PowerDisabled, "the lamp still has power.");
            Assert.That(rouse.Rouse(mob, light, TimeSpan.FromSeconds(30), out var why), why);
            Assert.That(receiver.PowerDisabled, Is.False, "the lamp stayed dark.");

            rouse.Release(mob);
            Assert.That(receiver.NeedsPower || receiver.PowerDisabled, Is.False, "it went dark on a grid that powers it.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(light);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFlatCellIsLentAChargeAndGivesItBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var rouse = server.System<WGPsionicRouseSystem>();
        var batteries = server.System<BatterySystem>();
        EntityUid mob = default, cell = default, synthetic = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var spot = new Vector2(500f, 900f);
            mob = entMan.Spawn("MobHuman", new MapCoordinates(spot, map.MapId));
            cell = entMan.Spawn("PowerCellMedium", new MapCoordinates(spot + new Vector2(1f, 0f), map.MapId));
            synthetic = entMan.Spawn("MobSynth", new MapCoordinates(spot + new Vector2(0f, 2f), map.MapId));
            psionics.MakePsion(mob, 1, Discipline);
        });

        // A synthetic's own cell is put in on its first second.
        await pair.RunTicksSync((int) server.Timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            var battery = entMan.GetComponent<BatteryComponent>(cell);
            Assert.That(rouse.Rouse(mob, cell, TimeSpan.FromSeconds(30), out _), Is.False, "a full cell isn't asleep.");

            batteries.SetCharge(cell, 0f, battery);
            Assert.That(rouse.Rouse(mob, cell, TimeSpan.FromSeconds(30), out var why), why);
            Assert.That(battery.CurrentCharge, Is.EqualTo(battery.MaxCharge).Within(1f));

            batteries.SetCharge(cell, battery.MaxCharge * 0.6f, battery);
            rouse.Release(mob);
            Assert.That(battery.CurrentCharge, Is.Zero, "some of what was lent was kept.");

            Assert.That(server.System<Content.Server._HL.Silicons.Synths.Battery.SynthBatterySystem>().TryGetBattery(synthetic, out var found),
                "the synthetic has no battery.");
            var own = found!.Value;
            batteries.SetCharge(own, 0f, own.Comp);
            Assert.That(rouse.Rouse(mob, synthetic, TimeSpan.FromSeconds(30), out why), why);
            Assert.That(own.Comp.CurrentCharge, Is.GreaterThan(own.Comp.MaxCharge * 0.9f), "a synthetic run flat stayed flat.");
            rouse.Release(mob);
            Assert.That(own.Comp.CurrentCharge, Is.LessThan(own.Comp.MaxCharge * 0.05f));
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(cell);
            entMan.DeleteEntity(synthetic);
        });

        await pair.CleanReturnAsync();
    }
}

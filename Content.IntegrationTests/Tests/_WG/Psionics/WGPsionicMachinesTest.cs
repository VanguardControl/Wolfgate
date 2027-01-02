using System;
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Machines;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Machines;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using System.Linq;
using Content.Shared.Ninja.Components;
using Content.Shared._Goobstation.Autosurgeon;
using Content.Shared._WG.Augments;
using Content.Shared.Actions;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared._Mono.Traits.Physical;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The Null discipline: machines die silently, guns refuse, whole ships go dark, and everything comes back.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicMachinesSystem))]
public sealed class WGPsionicMachinesTest
{
    private const string Discipline = "WGPsionicNull";

    [Test]
    public async Task SnuffKillsOneMachineAndItComesBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var machines = server.System<WGPsionicMachinesSystem>();
        var jam = server.System<WGPsionicJamSystem>();
        var mob = EntityUid.Invalid;
        var light = EntityUid.Invalid;
        var laser = EntityUid.Invalid;
        var crowbar = EntityUid.Invalid;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var spot = new Vector2(500f, 500f);
            mob = entMan.Spawn("MobHuman", new MapCoordinates(spot, map.MapId));
            light = entMan.Spawn("Poweredlight", new MapCoordinates(spot + new Vector2(2f, 0f), map.MapId));
            laser = entMan.Spawn("WeaponLaserGun", new MapCoordinates(spot + new Vector2(0f, 2f), map.MapId));
            crowbar = entMan.Spawn("Crowbar", new MapCoordinates(spot + new Vector2(-2f, 0f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Discipline).Value;
            psion = ent.Comp;
            psionics.SetHolds(ent, 1);

            Assert.That(psionics.TryCast(ent, "WGPsionicSnuff", crowbar, null), Is.False, "Snuff killed a crowbar.");
            Assert.That(psion.Holds, Is.EqualTo(1), "a refused Snuff wasn't refunded.");

            Assert.That(psionics.TryCast(ent, "WGPsionicSnuff", light, null), "Snuff failed on a light in sight.");
            Assert.That(psion.Holds, Is.Zero);
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(light).PowerDisabled, "the light still has power.");
            Assert.That(machines.IsDead(light));

            Assert.That(machines.Kill(laser, TimeSpan.FromSeconds(2)), "an energy weapon had no power to kill.");
            Assert.That(jam.IsJammed(laser), "a dead energy weapon would still fire.");
            entMan.DeleteEntity(mob);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 3f));
        await server.WaitAssertion(() =>
        {
            Assert.That(jam.IsJammed(laser), Is.False, "the energy weapon never came back.");
            Assert.That(machines.IsDead(light), "the light came back early.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 29f));
        await server.WaitAssertion(() =>
        {
            Assert.That(machines.IsDead(light), Is.False, "the light never came back after its psion was gone.");
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(light).PowerDisabled, Is.False, "the light's power stayed off.");
            entMan.DeleteEntity(light);
            entMan.DeleteEntity(laser);
            entMan.DeleteEntity(crowbar);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JamStopsEveryGunNearASpot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var jam = server.System<WGPsionicJamSystem>();
        var mob = EntityUid.Invalid;
        var laser = EntityUid.Invalid;
        var pistol = EntityUid.Invalid;
        var far = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var spot = new Vector2(-500f, 500f);
            mob = entMan.Spawn("MobHuman", new MapCoordinates(spot, map.MapId));
            laser = entMan.Spawn("WeaponLaserGun", new MapCoordinates(spot + new Vector2(5f, 0f), map.MapId));
            pistol = entMan.Spawn("WeaponPistolViper", new MapCoordinates(spot + new Vector2(5f, 1f), map.MapId));
            far = entMan.Spawn("WeaponPistolViper", new MapCoordinates(spot + new Vector2(5f, 9f), map.MapId));
            var ent = psionics.MakePsion(mob, 2, Discipline).Value;
            psionics.SetHolds(ent, 2);

            var empty = new EntityCoordinates(map.MapUid, spot + new Vector2(-6f, 0f));
            Assert.That(psionics.TryCast(ent, "WGPsionicJam", null, empty), Is.False, "Jam went through with no gun near.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "a refused Jam wasn't refunded.");

            var aim = new EntityCoordinates(map.MapUid, spot + new Vector2(5f, 0.5f));
            Assert.That(psionics.TryCast(ent, "WGPsionicJam", null, aim), "Jam failed with guns near the spot.");
            Assert.That(jam.IsJammed(laser) && jam.IsJammed(pistol), "a gun near the spot was missed.");
            Assert.That(jam.IsJammed(far), Is.False, "a gun nine tiles off was jammed.");

            var shot = new ShotAttemptedEvent { User = mob, Used = (pistol, entMan.GetComponent<GunComponent>(pistol)) };
            entMan.EventBus.RaiseLocalEvent(pistol, ref shot);
            Assert.That(shot.Cancelled, "a jammed gun still fired.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(jam.IsJammed(laser) || jam.IsJammed(pistol), Is.False, "the guns never cleared.");
            Assert.That(entMan.HasComponent<WGPsionicJammedComponent>(pistol), Is.False);
            var shot = new ShotAttemptedEvent { User = mob, Used = (pistol, entMan.GetComponent<GunComponent>(pistol)) };
            entMan.EventBus.RaiseLocalEvent(pistol, ref shot);
            Assert.That(shot.Cancelled, Is.False, "a cleared gun still refused.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(laser);
            entMan.DeleteEntity(pistol);
            entMan.DeleteEntity(far);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BlackoutKillsWhatIsNearAndSparesWhatIsNot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var machines = server.System<WGPsionicMachinesSystem>();
        var spawned = new List<EntityUid>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var spot = new Vector2(500f, -500f);
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(spot, map.MapId));
            var near = entMan.Spawn("Poweredlight", new MapCoordinates(spot + new Vector2(4f, 0f), map.MapId));
            var laser = entMan.Spawn("WeaponLaserGun", new MapCoordinates(spot + new Vector2(0f, 5f), map.MapId));
            var far = entMan.Spawn("Poweredlight", new MapCoordinates(spot + new Vector2(12f, 0f), map.MapId));
            spawned.AddRange(new[] { mob, near, laser, far });
            var ent = psionics.MakePsion(mob, 4, Discipline).Value;
            psionics.SetHolds(ent, 3);

            Assert.That(ent.Comp.Powers, Does.Contain((ProtoId<WGPsionicPowerPrototype>) "WGPsionicBlackout"));
            Assert.That(psionics.TryCast(ent, "WGPsionicBlackout", null, null), "Blackout failed with machines near.");
            Assert.That(machines.IsDead(near), "a light within seven tiles kept its power.");
            Assert.That(machines.IsDead(laser), "an energy weapon within seven tiles still fires.");
            Assert.That(machines.IsDead(far), Is.False, "a light twelve tiles off died.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 21f));
        await server.WaitAssertion(() =>
        {
            Assert.That(machines.IsDead(spawned[1]) || machines.IsDead(spawned[2]), Is.False, "Blackout never lifted.");
            foreach (var uid in spawned)
            {
                if (entMan.EntityExists(uid))
                    entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Augments go off and come back: a limb, what is fitted in flesh, and what a heart does besides beating. Nothing is hurt, and
    /// nobody gets an ability back sooner for it.
    /// </summary>
    [Test]
    public async Task BlackoutTurnsAugmentsOffAndLeavesTheHeartBeating()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var machines = server.System<WGPsionicMachinesSystem>();
        var actions = server.System<SharedActionsSystem>();
        var mobState = server.System<MobStateSystem>();
        EntityUid mob = default, dying = default, arm = default, hand = default;
        TimeSpan ready = default;
        var hurt = 0f;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, -560f), map.MapId));
            dying = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, -558f), map.MapId));
            Fit(mob, new()
            {
                [WGAugmentSlot.Heart] = new("WGAugmentShuntHeart", null),
                [WGAugmentSlot.LeftArm] = new("WGAugmentCyberLeftArm", null),
            });
            Fit(dying, new() { [WGAugmentSlot.Heart] = new("WGAugmentPDVHeart", null) });
            foreach (var kit in new[]
                     {
                         "WGAutosurgeonLeftArmLaser", "AutosurgeonDermalArmorPDV", "WGAutosurgeonPainEditor", "WGAutosurgeonHaloBurst",
                         "WGAutosurgeonRightFingerLighter", "WGAutosurgeonOpticalCamo",
                     })
            {
                Assert.That(server.ProtoMan.Index<EntityPrototype>(kit).TryComp<AutoSurgeonComponent>(out var surgeon, server.ResolveDependency<IComponentFactory>()));
                Assert.That(server.System<AutoSurgeonSystem>().WgApplyUpgrade(mob, surgeon), $"{kit} didn't fit.");
            }

            arm = server.System<SharedBodySystem>().GetBodyChildrenOfType(mob, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            hand = server.System<SharedBodySystem>().GetBodyChildrenOfType(mob, BodyPartType.Hand, symmetry: BodyPartSymmetry.Right).Single().Id;
            AssertOn(true);
            ready = server.Timing.CurTime + TimeSpan.FromSeconds(40);
            actions.SetCooldown(Action("ActionEnergyCyberneticsShuntTSF"), server.Timing.CurTime, ready);
            hurt = entMan.GetComponent<DamageableComponent>(mob).TotalDamage.Float();

            Assert.That(machines.KillAround(server.System<SharedTransformSystem>().GetMapCoordinates(mob), 4f, TimeSpan.FromSeconds(3), TimeSpan.Zero), Is.GreaterThan(0));
            AssertOn(false);
            Assert.That(entMan.HasComponent<WGHaloBurstComponent>(mob), "an augment that keeps count of its charges was taken out.");
            Assert.That(entMan.HasComponent<WGAugmentsOffComponent>(mob));
            Assert.That(entMan.HasComponent<WillToLiveComponent>(dying), "Blackout took what keeps somebody alive.");
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DamageableComponent>(mob).TotalDamage.Float(), Is.EqualTo(hurt).Within(0.01f), "Blackout hurt somebody with augments.");
            Assert.That(mobState.IsAlive(mob) && mobState.IsAlive(dying), "Blackout stopped a heart.");
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            AssertOn(true);
            Assert.That(entMan.HasComponent<WGAugmentsOffComponent>(mob), Is.False);
            Assert.That(actions.TryGetActionData(Action("ActionEnergyCyberneticsShuntTSF"), out var shunt));
            Assert.That(shunt.Cooldown?.End.TotalSeconds, Is.EqualTo(ready.TotalSeconds).Within(0.2), "an ability came back sooner for having been off.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(dying);
        });

        await pair.CleanReturnAsync();
        return;

        void Fit(EntityUid body, Dictionary<WGAugmentPlace, WGAugmentChoice> augments)
        {
            var ev = new WGApplyAugmentsEvent(HumanoidCharacterProfile.DefaultWithSpecies("Human").WithAugments(augments));
            entMan.EventBus.RaiseLocalEvent(body, ref ev);
        }

        EntityUid Action(string id) => actions.GetActions(mob).Single(action => entMan.GetComponent<MetaDataComponent>(action.Id).EntityPrototype?.ID == id).Id;

        void AssertOn(bool on)
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<BodyPartComponent>(arm).Enabled, Is.EqualTo(on), "the arm.");
                Assert.That(entMan.GetComponent<WGArmLaserComponent>(arm).ActionEntity.HasValue, Is.EqualTo(on), "the laser in the arm.");
                Assert.That(entMan.GetComponent<WGFingerLighterComponent>(hand).ActionEntity.HasValue, Is.EqualTo(on), "the lighter in a finger of flesh.");
                Assert.That(actions.TryGetActionData(entMan.GetComponent<WGOpticalCamoComponent>(mob).ActionEntity, out var camo));
                Assert.That(camo.Cooldown is { } wait && wait.End > server.Timing.CurTime, Is.Not.EqualTo(on), "the camouflage.");
                Assert.That(entMan.HasComponent<DashAbilityComponent>(mob), Is.EqualTo(on), "what the heart does.");
                Assert.That(entMan.HasComponent<DamageProtectionBuffComponent>(mob), Is.EqualTo(on), "the plates under the skin.");
                Assert.That(entMan.HasComponent<WGPainEditorComponent>(mob), Is.EqualTo(on), "the pain editor.");
            });
        }
    }

    [Test]
    public async Task DeadShipNeedsAQuietShipAndDeadCalmSparesEngines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var machines = server.System<WGPsionicMachinesSystem>();
        var ships = server.System<WGPsionicShipHooks>();
        var mapSystem = server.System<SharedMapSystem>();
        var spawned = new List<EntityUid>();

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var grid = mapSystem.CreateGridEntity(map.MapId);
            server.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, new Vector2(-500f, -500f));
            for (var x = 0; x < 6; x++)
            {
                for (var y = 0; y < 3; y++)
                    mapSystem.SetTile(grid, new Vector2i(x, y), map.Tile.Tile);
            }

            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 0.5f, 1.5f));
            var console = entMan.SpawnAttachedTo("Poweredlight", new EntityCoordinates(grid, 1.5f, 1.5f));
            var aft = entMan.SpawnAttachedTo("Poweredlight", new EntityCoordinates(grid, 5.5f, 0.5f));
            var offShip = entMan.Spawn("Poweredlight", new MapCoordinates(new Vector2(-480f, -500f), map.MapId));
            spawned.AddRange(new[] { mob, console, aft, offShip, grid.Owner });
            var ent = psionics.MakePsion(mob, 6, Discipline).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(ent.Comp.Powers, Does.Contain((ProtoId<WGPsionicPowerPrototype>) "WGPsionicDeadShip"));
            Assert.That(ent.Comp.Powers, Does.Not.Contain((ProtoId<WGPsionicPowerPrototype>) "WGPsionicDeadCalm"));

            entMan.RemoveComponent<ShuttleComponent>(grid);
            Assert.That(ships.IsShip(grid), Is.False);
            Assert.That(psionics.TryCast(ent, "WGPsionicDeadShip", console, null), Is.False, "Dead Ship went through on a grid that is no ship.");

            var shuttle = entMan.EnsureComponent<ShuttleComponent>(grid);
            Assert.That(ships.IsShip(grid), "a bare shuttle grid isn't a ship.");
            shuttle.ThrustDirections = DirectionFlag.North;
            Assert.That(ships.EnginesBurning(grid));
            Assert.That(psionics.TryCast(ent, "WGPsionicDeadShip", console, null), Is.False, "Dead Ship went through while the engines burned.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(6), "a refused Dead Ship wasn't refunded.");

            shuttle.ThrustDirections = DirectionFlag.None;
            Assert.That(psionics.TryCast(ent, "WGPsionicDeadShip", console, null), "Dead Ship failed on a quiet ship.");
            Assert.That(machines.IsDead(console) && machines.IsDead(aft), "a machine aboard kept its power.");
            Assert.That(machines.IsDead(offShip), Is.False, "a machine off the ship died.");

            server.CfgMan.SetCVar(WGPsionicsCVars.ShipScale, false);
            Assert.That(ent.Comp.Powers, Does.Contain((ProtoId<WGPsionicPowerPrototype>) "WGPsionicDeadCalm"));
            Assert.That(ent.Comp.Powers, Does.Not.Contain((ProtoId<WGPsionicPowerPrototype>) "WGPsionicDeadShip"));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 21f));
        await server.WaitAssertion(() =>
        {
            Assert.That(machines.IsDead(spawned[1]) || machines.IsDead(spawned[2]), Is.False, "the ship never came back.");

            var mob = spawned[0];
            var thruster = entMan.SpawnAttachedTo("Thruster", new EntityCoordinates(spawned[4], 3.5f, 1.5f));
            spawned.Add(thruster);
            var ent = new Entity<WGPsionComponent>(mob, entMan.GetComponent<WGPsionComponent>(mob));
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicDeadCalm", null, null), "Dead Calm failed with machines near.");
            Assert.That(machines.IsDead(spawned[1]), "Dead Calm spared a light.");
            Assert.That(machines.IsDead(thruster), Is.False, "Dead Calm killed a thruster.");
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(thruster).PowerDisabled, Is.False);

            server.CfgMan.SetCVar(WGPsionicsCVars.ShipScale, WGPsionicsCVars.ShipScale.DefaultValue);
            foreach (var uid in spawned)
            {
                if (entMan.EntityExists(uid))
                    entMan.DeleteEntity(uid);
            }
        });

        await pair.CleanReturnAsync();
    }
}

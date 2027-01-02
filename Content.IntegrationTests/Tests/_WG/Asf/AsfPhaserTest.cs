#nullable enable
using System;
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server.Power.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>Checks the ASF phasers: their settings, what each does to a person, and the Comet cell.</summary>
[TestFixture]
public sealed class AsfPhaserTest
{
    private const string Wisp = "WGAsfWeaponPhaserWisp";
    private const string Meridian = "WGAsfWeaponPhaserMeridian";
    private const string Voyager = "WGAsfWeaponPhaserVoyager";
    private const string Comet = "WGAsfCometCell";

    /// <summary>A full charge holds the listed shots, and switching back and forth never changes that.</summary>
    [TestCase(Wisp, 12, 8)]
    [TestCase(Meridian, 20, 15)]
    [TestCase(Voyager, 40, 25, 20)]
    public async Task SettingsKeepTheirShotCount(string id, params int[] shots)
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var gun = em.SpawnAttachedTo(id, map.GridCoords);
            var modes = em.GetComponent<BatteryWeaponFireModesComponent>(gun);
            Assert.That(modes.FireModes, Has.Count.EqualTo(shots.Length));
            Assert.That(modes.CurrentFireMode, Is.Zero, "A phaser starts on stun.");

            for (var round = 0; round < 3; round++)
            {
                for (var mode = 0; mode < shots.Length; mode++)
                {
                    Assert.That(em.System<BatteryWeaponFireModesSystem>().TrySetFireMode(gun, modes, mode), Is.True);
                    var ammo = new GetAmmoCountEvent();
                    em.EventBus.RaiseLocalEvent(gun, ref ammo);
                    Assert.That(ammo.Count, Is.EqualTo(shots[mode]), $"{id}, setting {mode}, round {round}");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Stun tires and barely burns, kill burns and doesn't tire.</summary>
    [TestCase(Wisp, 0, 28f, 2f)]
    [TestCase(Wisp, 1, 0f, 22f)]
    [TestCase(Meridian, 0, 38f, 2f)]
    [TestCase(Meridian, 1, 0f, 28f)]
    [TestCase(Voyager, 0, 38f, 2f)]
    [TestCase(Voyager, 1, 0f, 32f)]
    public async Task AShotDoesWhatItsSettingSays(string id, int mode, float stamina, float heat)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid user = default, target = default, gun = default;

        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 6, 3, gravity: true);
            user = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 1, 1));
            target = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 4, 1));
            gun = em.SpawnAttachedTo(id, NumobTestKit.Tile(map, 1, 1));
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(user, gun, checkActionBlocker: false), Is.True);
            if (em.TryGetComponent<WieldableComponent>(gun, out var wieldable))
                Assert.That(em.System<SharedWieldableSystem>().TryWield(gun, wieldable, user), Is.True);
            em.System<BatteryWeaponFireModesSystem>()
                .TrySetFireMode(gun, em.GetComponent<BatteryWeaponFireModesComponent>(gun), mode);
        });
        // Picking up and wielding put the gun on a short delay.
        await pair.RunSeconds(1.5f);

        float Heat() => em.GetComponent<DamageableComponent>(target).Damage.DamageDict.GetValueOrDefault("Heat").Float();
        var before = 0f;
        var worst = 0f;
        await server.WaitAssertion(() =>
        {
            before = Heat();
            var comp = em.GetComponent<GunComponent>(gun);
            em.System<SharedGunSystem>().AttemptShoot(user, gun, comp, NumobTestKit.Tile(map, 4, 1));
            Assert.That(comp.NextFire, Is.GreaterThan(server.Timing.CurTime), "Precondition: the trigger was pulled.");
        });
        for (var i = 0; i < 20; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() => worst = Math.Max(worst, em.GetComponent<StaminaComponent>(target).StaminaDamage));
        }

        await server.WaitAssertion(() =>
        {
            var damageable = em.System<DamageableSystem>();
            var scale = damageable.UniversalAllDamageModifier *
                        (stamina > 0 ? damageable.UniversalProjectileDamageModifier : damageable.UniversalHitscanDamageModifier);
            Assert.That(worst, Is.EqualTo(stamina).Within(1f), "stamina damage");
            Assert.That(Heat() - before, Is.EqualTo(heat * scale).Within(heat * 0.2f + 0.5f), "heat damage");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A Comet runs a phaser and charges in a gun recharger; a common cell doesn't fit.</summary>
    [Test]
    public async Task OnlyACometFits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            var slots = em.System<ItemSlotsSystem>();
            var gun = em.SpawnAttachedTo(Meridian, map.GridCoords);
            Assert.That(slots.TryGetSlot(gun, "gun_magazine", out var slot), Is.True);
            Assert.That(slots.TryEject(gun, slot!, null, out var cell), Is.True);
            var ammo = new GetAmmoCountEvent();
            em.EventBus.RaiseLocalEvent(gun, ref ammo);
            Assert.That(ammo.Count, Is.Zero, "A phaser without its cell is empty.");

            Assert.That(slots.CanInsert(gun, em.SpawnAttachedTo("PowerCellHigh", map.GridCoords), null, slot!), Is.False);
            em.System<BatterySystem>().SetCharge(cell!.Value, 750);
            Assert.That(slots.TryInsert(gun, slot!, cell.Value, null), Is.True);
            ammo = new GetAmmoCountEvent();
            em.EventBus.RaiseLocalEvent(gun, ref ammo);
            Assert.That(ammo.Count, Is.EqualTo(10), "Half a Comet is half the shots.");

            var recharger = em.SpawnAttachedTo("WeaponCapacitorRecharger", map.GridCoords);
            var comet = em.SpawnAttachedTo(Comet, map.GridCoords);
            Assert.That(slots.TryGetSlot(recharger, "charger_slot", out var charger), Is.True);
            Assert.That(slots.CanInsert(recharger, comet, null, charger!), Is.True, "A gun recharger takes a Comet.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A Comet runs what a common cell does, and sits between them: more charge than a high-capacity cell, less than a
    /// hyper one, and through an EMP it keeps more than either and less than a combat cell.
    /// </summary>
    [Test]
    public async Task ACometIsAWorkhorse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            // The strength most EMP grenades and implants share.
            const float pulse = 2_700_000f;
            (float Full, float Kept) Measure(string id)
            {
                var cell = em.SpawnAttachedTo(id, map.GridCoords);
                var battery = em.GetComponent<BatteryComponent>(cell);
                var full = battery.CurrentCharge;
                em.System<SharedEmpSystem>().TryEmpEffects(cell, pulse, TimeSpan.Zero);
                return (full, battery.CurrentCharge / full);
            }

            var comet = Measure(Comet);
            var high = Measure("PowerCellHigh");
            var hyper = Measure("PowerCellHyper");
            var combat = Measure("PowerCellCombat");
            Assert.That(comet.Full, Is.GreaterThan(high.Full).And.LessThan(hyper.Full), "charge");
            Assert.That(comet.Kept, Is.GreaterThan(0.5f).And.LessThan(combat.Kept), "charge kept through an EMP");
            Assert.That(high.Kept, Is.Zero, "Precondition: the pulse empties a common cell.");

            var slots = em.System<ItemSlotsSystem>();
            var spare = em.SpawnAttachedTo(Comet, map.GridCoords);
            foreach (var (holder, slotId) in new[] { ("PowerCellRecharger", "charger_slot"), ("FlashlightLantern", "cell_slot") })
            {
                var uid = em.SpawnAttachedTo(holder, map.GridCoords);
                Assert.That(slots.TryGetSlot(uid, slotId, out var slot), Is.True, holder);
                if (slot!.Item != null)
                    Assert.That(slots.TryEject(uid, slot, null, out _), Is.True, holder);
                Assert.That(slots.CanInsert(uid, spare, null, slot), Is.True, $"{holder} takes a Comet.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Everyone but the Wardens, who are issued a Meridian, can pick a sidearm or none.</summary>
    [Test]
    public async Task RolesOfferASidearm()
    {
        await using var pair = await PoolManager.GetServerClient();
        var prototypes = pair.Server.ProtoMan;

        await pair.Server.WaitAssertion(() =>
        {
            ProtoId<LoadoutGroupPrototype> sidearm = "WGAsfSidearm";
            Assert.That(prototypes.Index(sidearm).MinLimit, Is.Zero, "Nobody has to carry a gun.");
            foreach (var role in new[] { "WGAsfEnvoy", "WGAsfConcord", "WGAsfFieldResearcher", "WGAsfColonist", "WGAsfEnforcer" })
            {
                var groups = prototypes.Index<RoleLoadoutPrototype>("Job" + role).Groups;
                Assert.That(groups.Contains(sidearm), Is.EqualTo(role != "WGAsfEnforcer"), role);
            }
        });

        await pair.CleanReturnAsync();
    }
}

using System.Collections.Generic;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Damage;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>Guns that were given a new multiplier do to walls and doors what they did before it.</summary>
[TestFixture]
[TestOf(typeof(GunSystem))]
public sealed class GunStructuralTest
{
    /// <summary>A gun, what it shoots, and the multiplier it had before.</summary>
    [TestCase("UllmanWeaponPulsePistol", "UllmanPulse", 1f)]
    [TestCase("UllmanWeaponPulseRifle", "UllmanPulse", 1f)]
    [TestCase("WeaponShotgunDoubleBarreled", "Pellet12_gaugeSlug", 1.5f)]
    [TestCase("WeaponShotgunDoubleBarreledExpedition", "Pellet12_gaugeSlugRIP", 1.5f)]
    public async Task StructuralStaysAsItWas(string gunId, string shotId, float oldModifier)
    {
        var (usual, fired, modifier) = await Fire(gunId, shotId);
        Assert.That(modifier, Is.Not.EqualTo(oldModifier), $"{gunId} has its old multiplier again");
        Assert.Multiple(() =>
        {
            Assert.That(usual.DamageDict.ContainsKey("Structural"), $"{shotId} has no Structural damage to keep");
            foreach (var (type, amount) in usual.DamageDict)
            {
                var expected = amount.Float() * (type == "Structural" ? oldModifier : modifier);
                Assert.That(fired.DamageDict[type].Float(), Is.EqualTo(expected).Within(0.1f), $"{gunId}, {type}");
            }
        });
    }

    /// <summary>The others with a new multiplier fire nothing with Structural damage, so they need no multiplier for it.</summary>
    [TestCase("WeaponPulsePistol", "Pulse")]
    [TestCase("WeaponLaserSvalinn", "RedLightLaser")]
    [TestCase("WeaponRevolverPython", "Magnum45")]
    public async Task OthersHaveNoStructural(string gunId, string shotId)
    {
        var (_, fired, _) = await Fire(gunId, shotId);
        Assert.That(fired.DamageDict.ContainsKey("Structural"), Is.False);
    }

    /// <summary>Fires one round and returns its damage before and after the gun's multipliers.</summary>
    private static async Task<(DamageSpecifier Usual, DamageSpecifier Fired, float Modifier)> Fire(string gunId, string shotId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        DamageSpecifier usual = default!, fired = default!;
        var modifier = 0f;
        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var gunUid = entities.SpawnAttachedTo(gunId, map.GridCoords);
            var gun = entities.GetComponent<GunComponent>(gunUid);
            modifier = gun.DamageModifier;
            var shot = entities.SpawnAttachedTo(shotId, map.GridCoords);
            // A beam is gone once it is fired; its component still holds what it did.
            entities.TryGetComponent<HitscanBasicDamageComponent>(shot, out var beam);
            entities.TryGetComponent<ProjectileComponent>(shot, out var projectile);
            usual = new DamageSpecifier(beam?.Damage ?? projectile!.Damage);
            IShootable shootable = beam != null
                ? entities.GetComponent<HitscanAmmoComponent>(shot)
                : entities.EnsureComponent<AmmoComponent>(shot);

            server.System<GunSystem>().Shoot(gunUid, gun, new List<(EntityUid? Entity, IShootable Shootable)> { (shot, shootable) },
                map.GridCoords, map.GridCoords.Offset(new System.Numerics.Vector2(5f, 0f)), out _);
            fired = beam?.Damage ?? projectile!.Damage;
        });
        await pair.CleanReturnAsync();
        return (usual, fired, modifier);
    }
}

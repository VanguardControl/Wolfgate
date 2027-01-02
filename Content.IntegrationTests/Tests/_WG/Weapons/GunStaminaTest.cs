using System.Collections.Generic;
using Content.Shared._WG.Weapons.Ranged.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>A gun's stamina modifier reaches what it fires, and the musket and the flintlock take lead balls only.</summary>
[TestFixture]
[TestOf(typeof(WGGunStaminaComponent))]
public sealed class GunStaminaTest
{
    [TestCase("WeaponPistolMk58", "Bullet45_ACPRubber")]
    [TestCase("WeaponPistolMk58Nonlethal", "Bullet45_ACPRubber")]
    [TestCase("WeaponSubMachineGunDrozd", "Bullet45_ACPRubber")]
    [TestCase("WeaponRifleLecter", "Bullet68x52mmCaselessRubber")]
    [TestCase("WeaponRifleGestio", "Bullet762x39mmRubber")]
    [TestCase("WeaponRifleNovaliteC1", "Bullet556x45mmRubber")]
    [TestCase("WeaponRevolverArgenti", "Bullet556x45mmRubber")]
    [TestCase("WeaponEnergyGun", "BulletDisabler")]
    public async Task ModifierReachesTheRound(string gunId, string roundId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var gun = entities.SpawnAttachedTo(gunId, map.GridCoords);
            var round = entities.SpawnAttachedTo(roundId, map.GridCoords);
            var usual = entities.GetComponent<StaminaDamageOnCollideComponent>(round).Damage;
            var modifier = entities.GetComponent<WGGunStaminaComponent>(gun).Modifier;
            Assert.That(modifier, Is.InRange(0.4f, 0.99f), $"{gunId} doesn't soften its rounds");

            entities.EventBus.RaiseLocalEvent(gun, new AmmoShotEvent { FiredProjectiles = new List<EntityUid> { round } });
            Assert.That(entities.GetComponent<StaminaDamageOnCollideComponent>(round).Damage, Is.EqualTo(usual * modifier).Within(0.01f));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("Musket")]
    [TestCase("WeaponPistolFlintlock")]
    public async Task BlackPowderGunsTakeLeadBalls(string gunId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var whitelist = server.System<EntityWhitelistSystem>();
            var gun = entities.GetComponent<BallisticAmmoProviderComponent>(entities.SpawnAttachedTo(gunId, map.GridCoords));
            var ball = entities.SpawnAttachedTo("WGLeadBall", map.GridCoords);
            var antiMateriel = entities.SpawnAttachedTo("Cartridge145x114mm", map.GridCoords);
            var box = entities.GetComponent<BallisticAmmoProviderComponent>(entities.SpawnAttachedTo("WGAmmoBoxLeadBall", map.GridCoords));
            Assert.Multiple(() =>
            {
                Assert.That(gun.Proto?.Id, Is.EqualTo("WGLeadBall"), "it comes loaded with something else");
                Assert.That(whitelist.IsWhitelistPass(gun.Whitelist, ball), Is.True, "it refuses a lead ball");
                Assert.That(whitelist.IsWhitelistPass(gun.Whitelist, antiMateriel), Is.False, "it still takes the 14.5 mm round");
                Assert.That(box.Proto?.Id, Is.EqualTo("WGLeadBall"));
                Assert.That(box.Count, Is.EqualTo(10));
                Assert.That(box.MayTransfer, Is.True, "the box can't load a gun");
            });
        });
        await pair.CleanReturnAsync();
    }
}

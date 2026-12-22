#nullable enable
using Content.Client._WG.HoldToAttack;
using Content.Shared._WG.HoldToAttack;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.HoldToAttack;

/// <summary>What a held attack button repeats with the option on, and that nothing repeats with it off.</summary>
[TestFixture]
[TestOf(typeof(WGHoldToAttackSystem))]
public sealed class HoldToAttackTest
{
    [Test]
    public async Task OnlyOrdinaryWeaponsRepeat()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var hold = entMan.System<WGHoldToAttackSystem>();

            bool Shoots(string id)
            {
                var uid = entMan.Spawn(id, MapCoordinates.Nullspace);
                var gun = entMan.GetComponent<GunComponent>(uid);
                gun.SelectedMode = SelectiveFire.SemiAuto;
                gun.ShotCounter = 1;
                var repeats = hold.RepeatsShot((uid, gun));
                entMan.DeleteEntity(uid);
                return repeats;
            }

            bool Swings(string id)
            {
                var uid = entMan.Spawn(id, MapCoordinates.Nullspace);
                var melee = entMan.GetComponent<MeleeWeaponComponent>(uid);
                melee.Attacking = true;
                var repeats = hold.RepeatsSwing(uid, melee);
                entMan.DeleteEntity(uid);
                return repeats;
            }

            Assert.That(client.CfgMan.GetCVar(WGHoldToAttackCVars.Enabled), Is.False, "The option starts on.");
            Assert.That(Shoots("WeaponPistolMk58"), Is.False);
            Assert.That(Swings("Crowbar"), Is.False);

            client.CfgMan.SetCVar(WGHoldToAttackCVars.Enabled, true);
            try
            {
                Assert.Multiple(() =>
                {
                    Assert.That(Shoots("WeaponPistolMk58"), Is.True);
                    Assert.That(Shoots("WeaponShotgunKammerer"), Is.False, "A pump shotgun repeats.");
                    Assert.That(Shoots("WeaponLauncherChinaLake"), Is.False, "A grenade launcher repeats.");
                    Assert.That(Swings("Crowbar"), Is.True);
                    Assert.That(Swings("Flash"), Is.False, "A flash repeats.");
                });
            }
            finally
            {
                client.CfgMan.SetCVar(WGHoldToAttackCVars.Enabled, false);
            }
        });

        await pair.CleanReturnAsync();
    }
}

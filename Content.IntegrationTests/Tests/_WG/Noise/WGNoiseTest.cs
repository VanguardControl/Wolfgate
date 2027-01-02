using System.Numerics;
using Content.Server._WG.Noise;
using Content.Shared._WG.Noise;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Noise;

/// <summary>The noise ledger: what lands in it, how it falls off with distance and time, and that gunfire reaches it.</summary>
[TestFixture]
[TestOf(typeof(WGNoiseSystem))]
public sealed class WGNoiseTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGNoiseTestBullet
  parent: BaseBullet

- type: entity
  id: WGNoiseTestCartridge
  components:
  - type: CartridgeAmmo
    proto: WGNoiseTestBullet
    deleteOnSpawn: true

- type: entity
  id: WGNoiseTestGun
  components:
  - type: Gun
    minAngle: 0
    maxAngle: 0
    selectedMode: SemiAuto
    availableModes:
    - SemiAuto
  - type: BallisticAmmoProvider
    proto: WGNoiseTestCartridge
    capacity: 5

- type: entity
  id: WGNoiseTestSiren
  components:
  - type: WGNoiseSource
    strength: 0.8
    range: 6
";

    [Test]
    public async Task ANoiseFallsOffWithDistanceAndTime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var noise = server.System<WGNoiseSystem>();
        var linger = server.CfgMan.GetCVar(WGNoiseCVars.Linger);
        var at = new MapCoordinates(new Vector2(200f, 200f), map.MapId);

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGNoiseCVars.Linger, 0.5f);
            Assert.That(noise.LoudnessAt(at), Is.Zero, "the map was loud before anything happened.");
            noise.Make(at, 20f, WGNoiseKind.Device, 1f);
            var near = noise.LoudnessAt(at);
            var mid = noise.LoudnessAt(at.Offset(new Vector2(10f, 0f)));
            var far = noise.LoudnessAt(at.Offset(new Vector2(25f, 0f)));
            Assert.That(near, Is.EqualTo(1f).Within(0.05f));
            Assert.That(mid, Is.EqualTo(0.5f).Within(0.1f), "half-way to its range it should be about half as loud.");
            Assert.That(far, Is.Zero, "it carried past its range.");

            // A second noise in the same place builds on the first, up to the cap.
            noise.Make(at, 20f, WGNoiseKind.Device, 5f);
            Assert.That(noise.LoudnessAt(at), Is.EqualTo(server.CfgMan.GetCVar(WGNoiseCVars.Cap)).Within(0.01f));
        });

        await pair.RunTicksSync(240);
        await server.WaitAssertion(() =>
        {
            Assert.That(noise.LoudnessAt(at), Is.LessThan(0.01f), "the noise never faded.");
            server.CfgMan.SetCVar(WGNoiseCVars.Linger, linger);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GunfireAndRunningMachinesAreLoud()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var noise = server.System<WGNoiseSystem>();
        var transforms = entMan.System<SharedTransformSystem>();
        var gun = EntityUid.Invalid;
        var siren = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            gun = entMan.Spawn("WGNoiseTestGun", new MapCoordinates(new Vector2(-300f, 300f), map.MapId));
            var here = transforms.GetMapCoordinates(gun);
            Assert.That(noise.LoudnessAt(here), Is.Zero);
            entMan.System<SharedGunSystem>().AttemptShoot(gun, gun, entMan.GetComponent<GunComponent>(gun),
                new EntityCoordinates(map.MapUid, new Vector2(-280f, 300f)));
            Assert.That(noise.LoudnessAt(here), Is.GreaterThan(0.05f), "a gunshot never reached the ledger.");
            Assert.That(noise.Read(here).Steady, Is.Zero);

            siren = entMan.Spawn("WGNoiseTestSiren", new MapCoordinates(new Vector2(300f, -300f), map.MapId));
            var beside = transforms.GetMapCoordinates(siren);
            Assert.That(noise.Read(beside).Steady, Is.EqualTo(0.8f).Within(0.01f), "a running source wasn't counted.");
            Assert.That(noise.Read(beside.Offset(new Vector2(3f, 0f))).Steady, Is.EqualTo(0.4f).Within(0.05f));
            entMan.GetComponent<WGNoiseSourceComponent>(siren).Enabled = false;
            Assert.That(noise.Read(beside).Steady, Is.Zero, "a source that was switched off is still loud.");

            // The test map has no air, and a vacuum carries nothing to a listener standing in it.
            Assert.That(noise.InVacuum(gun), Is.True);
            Assert.That(noise.LoudnessFor(gun), Is.Zero);
            entMan.DeleteEntity(gun);
            entMan.DeleteEntity(siren);
        });

        await pair.CleanReturnAsync();
    }
}

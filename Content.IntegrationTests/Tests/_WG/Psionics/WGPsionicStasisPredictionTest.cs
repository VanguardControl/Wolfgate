#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.Psionics.Stasis;
using Content.Shared._RMC14.Weapons.Ranged.Prediction;
using Content.Shared._WG.Psionics.Stasis;
using Content.Shared.CombatMode;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using ClientGunSystem = Content.Client.Weapons.Ranged.Systems.GunSystem;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Stasis as the shooter sees it: their own copy of a round stops at the field and not at the body behind it.</summary>
[TestOf(typeof(WGPsionicStasisSystem))]
public sealed class WGPsionicStasisPredictionTest : InteractionTest
{
    private const float Distance = 6f;

    protected override string PlayerPrototype => "WGStasisTestShooter";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGStasisTestShooter
  parent: InteractionTestMob
  components:
  - type: CombatMode

- type: entity
  id: WGStasisTestCartridge
  components:
  - type: CartridgeAmmo
    proto: Bullet9x19mmFMJ
    deleteOnSpawn: true

- type: entity
  id: WGStasisTestGun
  components:
  - type: Item
  - type: Gun
    fireRate: 1
    minAngle: 0
    maxAngle: 0
    selectedMode: SemiAuto
    availableModes:
    - SemiAuto
  - type: BallisticAmmoProvider
    proto: WGStasisTestCartridge
    capacity: 10
";

    /// <summary>Puts a guarded body in front of the player, fires at it and follows the shooter's copy to its end.</summary>
    private async Task<(bool Caught, float Nearest, Vector2 Hung, EntityUid Body)> FireAt(Action<WGPsionicStasisSystem, EntityUid> guard)
    {
        EntityUid gun = default, body = default;
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
            gun = SEntMan.SpawnAttachedTo("WGStasisTestGun", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, gun), "gun not picked up");
        });
        // Picking a gun up puts it on a full fire-interval cooldown.
        await RunTicks(40);
        await Server.WaitPost(() =>
        {
            body = SEntMan.Spawn("MobHuman", SEntMan.System<SharedTransformSystem>().GetMapCoordinates(SPlayer).Offset(new Vector2(Distance, 0f)));
            guard(SEntMan.System<WGPsionicStasisSystem>(), body);
        });
        await RunTicks(10);

        var netGun = SEntMan.GetNetEntity(gun);
        var netBody = SEntMan.GetNetEntity(body);
        var aim = new NetCoordinates(Player, new Vector2(Distance, 0f));
        List<int>? slots = null;
        await Client.WaitPost(() =>
        {
            slots = CEntMan.System<ClientGunSystem>().ShootRequested(netGun, aim, null, null, ClientSession, true);
            CEntMan.EntityNetManager!.SendSystemNetworkMessage(new RequestShootEvent { Gun = netGun, Coordinates = aim, Shot = slots });
        });
        Assert.That(slots, Has.Count.EqualTo(1), "client predicted nothing");

        var copy = new EntityUid(slots![0]);
        var caught = false;
        var nearest = float.MaxValue;
        var hung = Vector2.Zero;
        for (var i = 0; i < 60; i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                if (!CEntMan.EntityExists(copy))
                    return;

                var xforms = CEntMan.System<SharedTransformSystem>();
                if (CEntMan.HasComponent<WGPsionicCaughtComponent>(copy))
                {
                    caught = true;
                    hung = xforms.GetWorldPosition(copy);
                }

                nearest = MathF.Min(nearest, (xforms.GetWorldPosition(copy) - xforms.GetWorldPosition(CEntMan.GetEntity(netBody))).Length());
            });
        }

        await Client.WaitAssertion(() => Assert.That(CEntMan.EntityExists(copy), Is.False, "the shooter's copy outlived the real round's answer."));
        return (caught, nearest, hung, body);
    }

    [Test]
    public async Task ADomeStopsTheShootersCopyThenShowsTheRealRound()
    {
        var (caught, nearest, hung, _) = await FireAt((stasis, body) =>
            stasis.RaiseStop(body, "WGPsionicStopField", TimeSpan.FromSeconds(30), 2f, Color.Cyan));

        Assert.That(caught, "the shooter's copy was never held.");
        Assert.That(nearest, Is.InRange(1.3f, 2.1f), "the shooter's copy didn't stop inside the dome's edge.");
        await Client.WaitAssertion(() =>
        {
            var query = CEntMan.EntityQueryEnumerator<WGPsionicCaughtComponent, SpriteComponent>();
            Assert.That(query.MoveNext(out var uid, out _, out var sprite), "no round hangs in the dome.");
            Assert.That(CEntMan.IsClientSide(uid), Is.False);
            Assert.That(CEntMan.HasComponent<PredictedProjectileServerComponent>(uid), Is.False);
            var gap = (CEntMan.System<SharedTransformSystem>().GetWorldPosition(uid) - hung).Length();
            Assert.That(gap, Is.LessThan(0.1f), "the real round didn't take the copy's place.");
            Assert.That(sprite!.Visible, "the shooter can't see the round the dome holds.");
        });
    }

    [Test]
    public async Task ABarrierStopsTheShootersCopyAtTheShell()
    {
        var (caught, nearest, _, body) = await FireAt((stasis, body) =>
            stasis.RaiseBarrier(body, Color.Cyan, TimeSpan.FromSeconds(30), 150f, 0.8f));

        Assert.That(caught, "the shooter's copy was never held.");
        Assert.That(nearest, Is.GreaterThan(0.7f), "the shooter's copy went through the shell.");
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<WGPsionicBarrierComponent>(body).Amount, Is.LessThan(150f), "the shell soaked nothing."));
    }
}

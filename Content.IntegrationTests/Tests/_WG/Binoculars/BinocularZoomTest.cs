using System.Numerics;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Binoculars;

/// <summary>Binoculars widen the wielded view and restore it afterward.</summary>
[TestFixture]
public sealed class BinocularZoomTest
{
    [Test]
    public async Task WieldAndDropRestoreView()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var wield = entMan.System<SharedWieldableSystem>();
        var eyes = entMan.System<SharedContentEyeSystem>();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var binoculars = entMan.SpawnEntity("Binoculars", map.GridCoords);
            var eye = entMan.GetComponent<ContentEyeComponent>(user);
            var engineEye = entMan.GetComponent<EyeComponent>(user);
            var wieldable = entMan.GetComponent<WieldableComponent>(binoculars);
            eyes.SetZoom(user, new Vector2(0.75f));
            var beforePvs = engineEye.PvsScale;

            Assert.That(hands.TryPickupAnyHand(user, binoculars), Is.True);
            Assert.That(wield.TryWield(binoculars, wieldable, user), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(eye.TargetZoom.X, Is.GreaterThan(1f));
                Assert.That(eye.MaxZoom.X, Is.GreaterThan(1f));
                Assert.That(engineEye.PvsScale, Is.GreaterThan(beforePvs + 0.5f));
            });

            Assert.That(wield.TryUnwield(binoculars, wieldable, user), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(eye.MaxZoom, Is.EqualTo(Vector2.One));
                Assert.That(eye.TargetZoom, Is.EqualTo(new Vector2(0.75f)));
                Assert.That(engineEye.PvsScale, Is.EqualTo(beforePvs).Within(0.001f));
            });

            var otherUser = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var otherBinoculars = entMan.SpawnEntity("Binoculars", map.GridCoords);
            var otherEye = entMan.GetComponent<ContentEyeComponent>(otherUser);
            var otherEngineEye = entMan.GetComponent<EyeComponent>(otherUser);
            var otherPvs = otherEngineEye.PvsScale;
            eyes.SetZoom(otherUser, new Vector2(0.75f));
            Assert.That(hands.TryPickupAnyHand(otherUser, otherBinoculars), Is.True);
            Assert.That(wield.TryWield(otherBinoculars, entMan.GetComponent<WieldableComponent>(otherBinoculars), otherUser), Is.True);
            Assert.That(hands.TryDrop(otherUser, otherBinoculars), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(otherEye.MaxZoom, Is.EqualTo(Vector2.One));
                Assert.That(otherEye.TargetZoom, Is.EqualTo(new Vector2(0.75f)));
                Assert.That(otherEngineEye.PvsScale, Is.EqualTo(otherPvs).Within(0.001f));
            });
        });

        await pair.CleanReturnAsync();
    }
}

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Augments;
using Content.Shared._WG.Augments;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Vehicle.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>The use key deploys the implant on the active hand's side, only while that hand is empty, and is off by default.</summary>
[TestFixture]
[TestOf(typeof(WGAugmentDeployKeySystem))]
public sealed class AugmentDeployKeyTest
{
    [Test]
    public async Task DeploysIntoTheEmptyActiveHand()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        var keys = server.System<WGAugmentDeployKeySystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Assert.That(WGAugmentCVars.UseKeyDeploys.DefaultValue, Is.False);

            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(mob, HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>())
                .WithAugmentImplants(new WGAugmentPick[] { "WGAugmentLeftGrapple" }));
            Hand HandAt(HandLocation side) => hands.EnumerateHands(mob).Single(h => h.Location == side);

            hands.TrySetActiveHand(mob, HandAt(HandLocation.Right).Name);
            Assert.That(keys.TryDeploy(mob), Is.False, "The other arm's implant answered.");

            hands.TrySetActiveHand(mob, HandAt(HandLocation.Left).Name);
            var wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords);
            Assert.That(hands.TryPickup(mob, wrench, HandAt(HandLocation.Left).Name, checkActionBlocker: false));
            Assert.That(keys.TryDeploy(mob), Is.False, "It deployed with an item in the hand.");
            Assert.That(HandAt(HandLocation.Left).HeldEntity, Is.EqualTo(wrench));
            Assert.That(hands.TryDrop(mob, wrench, checkActionBlocker: false));

            // The same key sounds a horn.
            entities.EnsureComponent<RiderComponent>(mob);
            Assert.That(keys.TryDeploy(mob), Is.False, "It deployed at the wheel.");
            entities.RemoveComponent<RiderComponent>(mob);

            Assert.That(keys.TryDeploy(mob));
            Assert.That(HandAt(HandLocation.Left).HeldEntity is { } held
                        && entities.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID == "WGAugmentGrapplingGun");
        });
        await pair.CleanReturnAsync();
    }
}

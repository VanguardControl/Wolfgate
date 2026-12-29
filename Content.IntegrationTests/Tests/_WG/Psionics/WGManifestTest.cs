using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Manifest;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Gags;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Manifest: a projection in each hand, no clock on either, and a buckler that blocks.</summary>
[TestFixture]
[TestOf(typeof(WGManifestSystem))]
public sealed class WGManifestTest
{
    private const string Manifest = "WGPsionicManifest";

    [Test]
    public async Task ArmsBothHandsUntilTheyAreDropped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var manifest = server.System<WGManifestSystem>();
        var hands = server.System<SharedHandsSystem>();
        var focus = server.System<WGPsionicFocusSystem>();
        var pos = new MapCoordinates(new Vector2(200f, 200f), map.MapId);
        EntityUid owner = default, sword = default, wrench = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            owner = entities.Spawn("MobHuman", pos);
            var other = entities.Spawn("MobHuman", pos);
            var psion = psionics.MakePsion(owner, 1, "WGPsionicKinesis").Value;
            psionics.SetHolds(psion, 2);

            // A real tool in the active hand: the projection goes in the other one.
            var real = entities.Spawn("Crowbar", pos);
            Assert.That(hands.TryPickup(owner, real), Is.True);
            Assert.That(psionics.TryCast(psion, Manifest, null, null), Is.True);
            Assert.That(hands.GetActiveItem(owner), Is.EqualTo(real));
            sword = Projections(entities, hands, owner).Single();
            Assert.That(entities.GetComponent<WGGagsComponent>(sword).Colors[0], Is.EqualTo(psion.Comp.Colour));

            // Nowhere to put a second one until the crowbar goes.
            Assert.That(psionics.TryCast(psion, Manifest, null, null), Is.False);
            Assert.That(psion.Comp.Holds, Is.EqualTo(1));
            entities.DeleteEntity(real);
            Assert.That(psionics.TryCast(psion, Manifest, null, null), Is.True);
            Assert.That(psion.Comp.Holds, Is.Zero);
            Assert.That(Projections(entities, hands, owner), Has.Length.EqualTo(2), "The second cast didn't arm the other hand.");
            Assert.That(focus.IsFocused(owner), Is.False, "A projection still takes the psion's Focus.");
            wrench = Projections(entities, hands, owner).Single(item => item != sword);

            // Deeper forms need depth, only the owner reshapes one, and the other hand is left alone.
            Assert.That(manifest.Reshape(other, wrench, "WGManifestSpanner"), Is.False);
            foreach (var deep in new[] { "WGManifestSabre", "WGManifestTwin", "WGManifestBuckler" })
                Assert.That(manifest.Reshape(owner, wrench, deep), Is.False, deep);
            Assert.That(manifest.Reshape(owner, wrench, "WGManifestSpanner"), Is.True);
            Assert.That(entities.EntityExists(wrench), Is.False);
            Assert.That(Projections(entities, hands, owner), Does.Contain(sword));
            wrench = Projections(entities, hands, owner).Single(item => item != sword);

            // Being hurt doesn't break it.
            server.System<DamageableSystem>().TryChangeDamage(owner, Blunt(15), origin: other);
            entities.DeleteEntity(other);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 60f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Projections(entities, hands, owner), Has.Length.EqualTo(2), "The projections didn't last a minute.");
            Assert.That(hands.TryDrop(owner, sword), Is.True);
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityExists(sword), Is.False, "A dropped projection was left on the floor.");
            Assert.That(entities.EntityExists(wrench), Is.True, "Dropping one took the other with it.");
            entities.DeleteEntity(owner);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheBucklerTakesBlowsAndStaysUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var manifest = server.System<WGManifestSystem>();
        var hands = server.System<SharedHandsSystem>();
        var combat = server.System<WGMeleeCombatSystem>();
        var damage = server.System<DamageableSystem>();
        EntityUid owner = default, foe = default, buckler = default, sabre = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            // Rotation 0 faces south, where the foe stands.
            owner = entities.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, 200f), map.MapId));
            foe = entities.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, 199f), map.MapId));
            server.System<SharedTransformSystem>().SetWorldRotation(owner, Angle.Zero);
            var psion = psionics.MakePsion(owner, 4, "WGPsionicKinesis").Value;
            psionics.SetHolds(psion, 3);
            Assert.That(psionics.TryCast(psion, Manifest, null, null) && psionics.TryCast(psion, Manifest, null, null));
            var made = Projections(entities, hands, owner);
            Assert.That(manifest.Reshape(owner, made[0], "WGManifestSabre"));
            Assert.That(manifest.Reshape(owner, made[1], "WGManifestBuckler"));
            foreach (var item in Projections(entities, hands, owner))
            {
                if (entities.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "WGManifestBuckler")
                    buckler = item;
                else
                    sabre = item;
            }

            Assert.That(combat.HeldShield(owner), Is.EqualTo(buckler), "The melee rules don't see the buckler as a shield.");
            server.System<SharedCombatModeSystem>().SetInCombatMode(owner, true);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            var fighter = entities.GetComponent<WGMeleeCombatantComponent>(owner);
            Assert.That(combat.TryRaiseGuard((owner, fighter)), "Sword and buckler can't guard.");
            var before = entities.GetComponent<DamageableComponent>(owner).TotalDamage;
            for (var i = 0; i < 3; i++)
                damage.TryChangeDamage(owner, Blunt(12), origin: foe);

            Assert.That(entities.GetComponent<DamageableComponent>(owner).TotalDamage, Is.EqualTo(before), "A raised buckler let a blow through.");
            Assert.That(entities.GetComponent<DamageableComponent>(buckler).TotalDamage, Is.GreaterThan(FixedPoint2.Zero));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(Projections(entities, hands, owner), Is.EquivalentTo(new[] { buckler, sabre }), "Blocking knocked a projection out of the hand.");
            // The sword takes part in attack modes and charged heavies like any other blade.
            combat.LowerGuard(owner);
            Assert.That(hands.IsHolding(owner, sabre, out var hand));
            hands.TrySetActiveHand(owner, hand!.Name);
            Assert.That(combat.GetModes(owner, sabre).Select(mode => mode.Id),
                Is.EqualTo(new[] { "WGMeleeModeSlash", "WGMeleeModeStab", "WGMeleeModeSunder" }));
            Assert.That(combat.TryStartWindup(owner, sabre), "The sabre can't charge a heavy attack.");
            entities.DeleteEntity(owner);
            entities.DeleteEntity(foe);
        });
        await pair.CleanReturnAsync();
    }

    private static EntityUid[] Projections(IEntityManager entities, SharedHandsSystem hands, EntityUid user)
    {
        return hands.EnumerateHeld(user).Where(item => entities.HasComponent<WGManifestFormComponent>(item)).ToArray();
    }

    private static DamageSpecifier Blunt(int amount)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict["Blunt"] = FixedPoint2.New(amount);
        return damage;
    }
}

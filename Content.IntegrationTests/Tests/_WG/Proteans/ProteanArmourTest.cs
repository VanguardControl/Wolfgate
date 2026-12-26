using System.Collections.Generic;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Armor;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean's armour covers only the part hit, as on a wound host; pieces don't multiply over every hit.</summary>
[TestFixture]
[TestOf(typeof(SharedArmorSystem))]
public sealed class ProteanArmourTest
{
    [Test]
    public async Task ArmourCoversOnlyThePartHitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var inventory = entities.System<InventorySystem>();
        var damageable = entities.System<DamageableSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo("MobWGProtean", map.GridCoords);

            // Half Blunt on the head, half on the torso.
            Wear(entities, inventory, mob, "ClothingHeadHatBeret", "head", BodyPartType.Head);
            Wear(entities, inventory, mob, "ClothingOuterCoatLab", "outerClothing", BodyPartType.Torso);

            // Blunt is 1.2 on a Protean, and Shitmed scales an aimed hit by part (head 0.5, torso 1, foot 0.7). One
            // half-armour piece per part gives 3, 6 and 8.4; both stacked on every hit would give 1.5, 3 and 2.1.
            Assert.That(Hit(entities, damageable, mob, TargetBodyPart.Head), Is.EqualTo(FixedPoint2.New(3)), "a head hit");
            Assert.That(Hit(entities, damageable, mob, TargetBodyPart.Torso), Is.EqualTo(FixedPoint2.New(6)), "a torso hit");
            Assert.That(Hit(entities, damageable, mob, TargetBodyPart.LeftFoot), Is.EqualTo(FixedPoint2.New(8.4)), "a foot hit");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Puts an item in the slot as armour that halves Blunt on one part only.</summary>
    private static void Wear(IEntityManager entities, InventorySystem inventory, EntityUid mob, string proto, string slot,
        BodyPartType covers)
    {
        var item = entities.SpawnAttachedTo(proto, entities.GetComponent<TransformComponent>(mob).Coordinates);
        var armor = entities.EnsureComponent<ArmorComponent>(item);
        armor.Modifiers = new DamageModifierSet { Coefficients = { ["Blunt"] = 0.5f } };
        armor.Coverage = new HashSet<BodyPartType> { covers };
        armor.CoverageSymmetry = null;
        armor.PartModifiers.Clear();
        Assert.That(inventory.TryEquip(mob, item, slot, silent: true, force: true), $"{proto} wouldn't go on");
    }

    /// <summary>Damage a 10 Blunt hit aimed at the part does.</summary>
    private static FixedPoint2 Hit(IEntityManager entities, DamageableSystem damageable, EntityUid mob, TargetBodyPart part)
    {
        var before = entities.GetComponent<DamageableComponent>(mob).TotalDamage;
        damageable.TryChangeDamage(mob, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, targetPart: part);
        return entities.GetComponent<DamageableComponent>(mob).TotalDamage - before;
    }
}

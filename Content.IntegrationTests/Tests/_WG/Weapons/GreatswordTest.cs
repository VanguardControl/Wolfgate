#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Spawners.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>The greatsword: it does twice as much in both hands, is drawn wherever it is held or worn, and is found where the claymore is.</summary>
public sealed class GreatswordTest : InteractionTest
{
    private static readonly EntProtoId Sword = "WGGreatsword";
    private static readonly EntProtoId Loot = "SpawnDungeonLootMeleeT3";

    /// <summary>On a spawned human, as the test player has one hand and can't wield.</summary>
    [Test]
    public async Task HeldWieldedAndWorn()
    {
        var human = ToServer(await SpawnTarget("MobHuman"));
        var sword = ToServer(await SpawnTarget(Sword));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(human, sword, checkActionBlocker: false, animate: false), "It can't be picked up."));
        await RunTicks(5);
        await Shows(human, "inhand-left", "inhand-right");
        var one = await Damage();

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(sword, SEntMan.GetComponent<WieldableComponent>(sword), human), "It can't be wielded."));
        await RunTicks(5);
        await Shows(human, "wielded-inhand-left", "wielded-inhand-right");
        Assert.That(await Damage(), Is.EqualTo(one * 2).Within(0.01f), "It does twice as much in both hands.");

        foreach (var (slot, state) in new[] { ("back", "equipped-BACKPACK"), ("suitstorage", "equipped-SUITSTORAGE") })
        {
            await Server.WaitAssertion(() =>
            {
                var inventory = SEntMan.System<InventorySystem>();
                inventory.TryUnequip(human, "back", force: true);
                Assert.That(inventory.TryEquip(human, sword, slot, force: true), $"It doesn't go in {slot}.");
            });
            await RunTicks(5);
            await Shows(human, state);
        }

        async Task<float> Damage()
        {
            var damage = 0f;
            await Server.WaitPost(() => damage = SEntMan.System<SharedMeleeWeaponSystem>().GetDamage(sword, human).GetTotal().Float());
            return damage;
        }
    }

    [Test]
    public async Task IsFoundWithTheClaymore()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(ProtoMan.Index(Loot).TryComp<RandomSpawnerComponent>(out var spawner, Factory), "The loot has no spawner.");
            Assert.That(spawner!.Prototypes, Does.Contain(Sword).And.Contain((EntProtoId) "Claymore"));
        });
    }

    /// <summary>One of the states is drawn on somebody.</summary>
    private async Task Shows(EntityUid holder, params string[] states)
    {
        await Client.WaitAssertion(() =>
        {
            var layer = CEntMan.GetComponent<SpriteComponent>(ToClient(holder)).AllLayers.OfType<SpriteComponent.Layer>()
                .FirstOrDefault(l => l.Visible && l.State.Name is { } name && states.Contains(name) && l.ActualRsi?.Path.ToString().Contains("greatsword") == true);
            Assert.That(layer, Is.Not.Null, $"No {string.Join(" or ", states)} is drawn.");
        });
    }
}

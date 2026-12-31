#nullable enable
using System.Linq;
using System.Numerics;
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

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task HeldWieldedAndWorn()
    {
        var sword = ToServer(await SpawnTarget(Sword));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, sword, checkActionBlocker: false, animate: false), "It can't be picked up."));
        await RunTicks(5);
        await Shows("inhand-left", "inhand-right");
        Assert.That(await Damage(), Is.EqualTo(22), "In one hand.");

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(sword, SEntMan.GetComponent<WieldableComponent>(sword), SPlayer), "It can't be wielded."));
        await RunTicks(5);
        await Shows("wielded-inhand-left", "wielded-inhand-right");
        Assert.That(await Damage(), Is.EqualTo(44), "In both hands.");

        foreach (var (slot, state) in new[] { ("back", "equipped-BACKPACK"), ("suitstorage", "equipped-SUITSTORAGE") })
        {
            await Server.WaitAssertion(() =>
            {
                var inventory = SEntMan.System<InventorySystem>();
                inventory.TryUnequip(SPlayer, "back", force: true);
                Assert.That(inventory.TryEquip(SPlayer, sword, slot, force: true), $"It doesn't go in {slot}.");
            });
            await RunTicks(5);
            await Shows(state);
        }

        async Task<float> Damage()
        {
            var damage = 0f;
            await Server.WaitPost(() => damage = SEntMan.System<SharedMeleeWeaponSystem>().GetDamage(sword, SPlayer).GetTotal().Float());
            return damage;
        }
    }

    [Test]
    public async Task IsFoundWithTheClaymore()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(ProtoMan.Index(Loot).TryGetComponent<RandomSpawnerComponent>(out var spawner, Factory), "The loot has no spawner.");
            Assert.That(spawner!.Prototypes, Does.Contain(Sword).And.Contain((EntProtoId) "Claymore"));
        });
    }

    /// <summary>One of the states is drawn on the player, and has a picture in every facing.</summary>
    private async Task Shows(params string[] states)
    {
        await Client.WaitAssertion(() =>
        {
            var layer = CEntMan.GetComponent<SpriteComponent>(CPlayer).AllLayers.OfType<SpriteComponent.Layer>()
                .FirstOrDefault(l => l.Visible && l.State.Name is { } name && states.Contains(name) && l.ActualRsi?.Path.ToString().Contains("greatsword") == true);
            Assert.That(layer, Is.Not.Null, $"No {string.Join(" or ", states)} is drawn.");
        });
    }
}

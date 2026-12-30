#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceOni.Weapons;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;
using ServerBodyRigSystem = Content.Server._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>What is held on a custom body goes by its kind, which changes as a weapon is taken in both hands.</summary>
[TestOf(typeof(ClientBodyRigSystem))]
public sealed class BodyRigItemFitHeldTest : InteractionTest
{
    private const int AnyTurn = 10;
    private const int LongTurn = 20;
    private const int WieldedTurn = 30;

    protected override string PlayerPrototype => "MobHuman";

    private EntityUid _item;

    /// <summary>A rifle, whose art changes too, a club that has no art of its own for it, and tools that are no long weapons.</summary>
    [Test]
    [TestCase("WeaponRifleAk", LongTurn, true)]
    [TestCase("WGOniClub", LongTurn, true)]
    [TestCase("Crowbar", AnyTurn, false)]
    [TestCase("ToolboxMechanicalFilled", AnyTurn, false)]
    public async Task HeldItemsGoByKind(string prototype, int turn, bool wields)
    {
        await AddGravity();
        await Wear();
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            // A human may wield it here.
            SEntMan.RemoveComponent<WGOniWeaponComponent>(_item);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Turned(turn, "In one hand.");
        if (!wields)
            return;

        await Wield(true);
        await Turned(WieldedTurn, "In both hands.");
        await Wield(false);
        await Turned(turn, "In one hand again.");
        await Wield(true);
        await Turned(WieldedTurn, "In both hands once more.");
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(SPlayer, _item, checkActionBlocker: false), Is.True, "It is dropped."));
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(keys => keys), Is.Empty, "Nothing is drawn."));
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held."));
        await RunTicks(20);
        await Turned(turn, "Picked up, it is in one hand.");
    }

    /// <summary>
    /// A weapon whose art has a gap where a human's hand is shows whole on a custom body, but for where the body's own hand
    /// is; in both hands and in one, and as drawn once the body is off. What isn't a weapon is as drawn.
    /// </summary>
    [Test]
    [TestCase("WeaponRifleAk", true)]
    [TestCase("ToolboxMechanicalFilled", false)]
    public async Task WeaponsAreWhole(string prototype, bool whole)
    {
        await AddGravity();
        await Wear();
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(SPlayer, _item, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Shows(whole);
        if (!whole)
            return;

        await Wield(true);
        await Shows(true);
        await Server.WaitPost(() => SEntMan.System<ServerBodyRigSystem>().TakeOff((SPlayer, SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer))));
        await RunTicks(20);
        await Shows(false);
    }

    /// <summary>
    /// The far hand can show an item whole from the near side, flipped and held by its grip, with the body over it; what can
    /// be a weapon isn't hidden there.
    /// </summary>
    [Test]
    [TestCase("BriefcaseBrown")]
    [TestCase("WeaponRifleAk")]
    public async Task TheFarHandShowsTheNearSide(string prototype)
    {
        const int west = 3;
        await AddGravity();
        await Wear((rig, anchor) =>
        {
            var hand = rig.Parts[anchor.Part];
            if (hand.Side != BodyRigSide.Right)
                return;

            Array.Clear(anchor.Turn);
            (anchor.View[west], anchor.Flips[west]) = (3, true);
            (anchor.Orders[west], anchor.Beside[west]) = (BodyRigOrder.Under, rig.Parts.FindIndex(part => part.Kind == BodyRigKind.Torso));
            anchor.Boxes[west] = new BodyRigBox(rig.FrameX + 8, rig.FrameY + 18, 2, 2, BodyRigHold.Grip);
        });
        await Server.WaitAssertion(() =>
        {
            _item = SEntMan.SpawnAttachedTo(prototype, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var right = hands.Hands.Values.First(hand => hand.Location == HandLocation.Right);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickup(SPlayer, _item, right, checkActionBlocker: false, animate: false), Is.True, "It is held.");
        });
        await RunTicks(20);
        await Client.WaitPost(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            (sprite.EnableDirectionOverride, sprite.DirectionOverride) = (true, Direction.West);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
            var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).Where(k => !k.EndsWith("-displacement")).ToList();
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            sprites.LayerMapTryGet(sprite, keys[0], out var index, false);
            var layer = (SpriteComponent.Layer) sprite.Comp![index];
            Assert.That(layer.DirOffset, Is.EqualTo(SpriteComponent.DirectionOffset.Flip), "It is seen from the east,");
            Assert.That(layer.Scale.X, Is.LessThan(0), "flipped.");
            Assert.That(sprites.LayerMapTryGet(sprite, $"{keys[0]}-displacement", out var mask, false), Is.True, "The body hides some of it.");
            Assert.That(((SpriteComponent.Layer) sprite.Comp[mask]).Texture?.Size, Is.EqualTo(layer.ActualRsi!.Size), "Its mask is as large as it.");
            sprite.Comp.EnableDirectionOverride = false;
        });
    }

    private async Task Shows(bool whole)
    {
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
            var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).ToList();
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            foreach (var key in keys.Where(key => !key.EndsWith("-displacement")))
            {
                Assert.That(sprites.LayerMapTryGet(sprite, key, out var index, false), Is.True, $"There is no layer {key}.");
                var layer = (SpriteComponent.Layer) sprite.Comp![index];
                Assert.That(layer.ActualRsi!.Path.ToString().StartsWith("/WGBodyRig/whole"), Is.EqualTo(whole), $"It shows {layer.ActualRsi.Path}.");
                Assert.That(keys.Contains($"{key}-displacement"), Is.EqualTo(whole), "Its mask is beside it, and goes with it.");
            }
        });
    }

    private async Task Wield(bool wield)
    {
        await RunTicks(60);
        await Server.WaitAssertion(() =>
        {
            var system = SEntMan.System<SharedWieldableSystem>();
            var wieldable = SEntMan.GetComponent<WieldableComponent>(_item);
            Assert.That(wield ? system.TryWield(_item, wieldable, SPlayer) : system.TryUnwield(_item, wieldable, SPlayer), Is.True, $"Wielding: {wield}.");
        });
        await RunTicks(20);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<WieldableComponent>(CEntMan.GetEntity(SEntMan.GetNetEntity(_item))).Wielded, Is.EqualTo(wield), "The client knows."));
    }

    private async Task Turned(int degrees, string why)
    {
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = new Entity<SpriteComponent?>(CPlayer, CEntMan.GetComponent<SpriteComponent>(CPlayer));
            var keys = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers.Values.SelectMany(k => k).Where(k => !k.EndsWith("-displacement")).ToList();
            Assert.That(keys, Is.Not.Empty, "It is drawn.");
            foreach (var key in keys)
            {
                Assert.That(sprites.LayerMapTryGet(sprite, key, out var index, false), Is.True, $"There is no layer {key}.");
                Assert.That(((SpriteComponent.Layer) sprite.Comp![index]).Rotation.Degrees, Is.EqualTo(-degrees).Within(0.01), $"{why} {key}");
            }
        });
    }

    /// <summary>Has the player wear a human body that turns each kind of held item another way.</summary>
    private async Task Wear(Action<BodyRigData, BodyRigAnchor>? change = null)
    {
        BodyRigData rig = default!;
        await Client.WaitPost(() => rig = CEntMan.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!.Clone());
        for (var i = 0; i < rig.Parts.Count; i++)
        {
            if (rig.Parts[i].Kind != BodyRigKind.Hand)
                continue;

            foreach (var (kind, turn) in new[] { (BodyRigItemKind.Any, AnyTurn), (BodyRigItemKind.LongWeapon, LongTurn), (BodyRigItemKind.WieldedWeapon, WieldedTurn) })
            {
                var anchor = new BodyRigAnchor { Slot = BodyRigAnchorSlot.Hand, Part = i, Kind = kind };
                Array.Fill(anchor.Turn, turn);
                rig.Anchors.Add(anchor);
                change?.Invoke(rig, anchor);
            }
        }

        Assert.That(BodyRigRules.Validate(rig, BodyRigRules.Limits.Default), Is.Null, "It is a good body.");
        var hash = ServerBodyRigSystem.Hash(rig);
        await Client.WaitPost(() => CEntMan.System<ClientBodyRigSystem>().Remember(hash, rig));
        await Server.WaitPost(() =>
        {
            var humanoid = SEntMan.GetComponent<HumanoidAppearanceComponent>(SPlayer);
            humanoid.BodyRig = hash;
            SEntMan.Dirty(SPlayer, humanoid);
            SEntMan.System<ServerBodyRigSystem>().FitLimbs(SPlayer, hash, rig);
        });
        await RunTicks(20);
        await Client.WaitAssertion(() => Assert.That(CEntMan.System<ClientBodyRigSystem>().IsWorn(CPlayer), Is.True, "The body is worn."));
    }
}

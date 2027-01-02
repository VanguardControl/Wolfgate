#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._Impstation.Thaven;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceThaven.OathStone;
using Content.Server._WG.RaceThaven.Stones;
using Content.Shared._Impstation.Thaven;
using Content.Shared._Impstation.Thaven.Components;
using Content.Shared._WG.RaceThaven.OathStone;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Destructible;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

#pragma warning disable RA0002 // reads what a stone says

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>An oath needs the other person's yes, is a Mood until it is settled, names people as they looked, and there are two at most.</summary>
[TestFixture]
[TestOf(typeof(WGOathStoneSystem))]
public sealed class OathStoneTest
{
    private const string Alert = "WGThavenOathOffer";
    private const string Carver = "WGThavenTestCarver";
    private const string Words = "I will bring your brother home [bold";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobThaven
  id: WGThavenTestCarver
  components:
  - type: WGOathCarver
    carveTime: 0.5
  - type: WGRockBreaker
    time: 0.5
";

    [Test]
    public async Task SwornBrokenAndRead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);
        var oaths = server.System<WGOathStoneSystem>();
        var moods = server.System<ThavenMoodsSystem>();
        var ask = server.System<WGPlayerAskSystem>();

        EntityUid thaven = default, human = default;
        var realName = string.Empty;
        await server.WaitAssertion(() =>
        {
            thaven = ThavenTestKit.Place(entMan, map, Carver, 1, 1);
            human = ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 2, 1);
            realName = entMan.GetComponent<MetaDataComponent>(human).EntityName;
            var mask = ThavenTestKit.Place(entMan, map, "ClothingMaskGas", 2, 1);
            Assert.That(server.System<InventorySystem>().TryEquip(human, mask, "mask", force: true), Is.True);
        });
        await pair.RunTicksSync(5);

        var stone = await Carve(pair, map, thaven, Words);
        await server.WaitAssertion(() =>
        {
            Assert.That(stone.Comp!.Words, Is.EqualTo(Words));
            Assert.That(entMan.HasComponent<PaperComponent>(stone.Owner), Is.False, "a pen can change it");
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Oath), Is.Empty, "it counts before the other mark");
            Assert.That(oaths.TrySettle(stone, thaven, true), Is.False, "settled before anyone swore");

            Assert.That(oaths.TryOffer(stone, Body(entMan, thaven), human), Is.True);
            Assert.That(stone.Comp!.State, Is.EqualTo(WGOathState.Carved), "marked without asking");
            Assert.That(ask.TryAccept(human, Alert), Is.True);
            Assert.That(stone.Comp!.State, Is.EqualTo(WGOathState.Sworn));
            Assert.That(stone.Comp!.Marker, Is.Not.Empty.And.Not.EqualTo(realName), "the stone sees through a mask");

            var mood = moods.GetMoods(thaven, ThavenMoodSource.Oath).Single();
            Assert.That(mood.GetLocDesc(), Does.Contain("home \\[bold"), "the words can break the window");

            var stranger = ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 1, 2);
            Assert.That(oaths.TrySettle(stone, stranger, true), Is.False, "a stranger settled it");
            Assert.That(oaths.TrySettle(stone, human, false), Is.True);
            Assert.That(stone.Comp!.State, Is.EqualTo(WGOathState.Broken));
            Assert.That(stone.Comp!.Settled, Is.Not.Empty);
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Oath), Is.Empty);
            Assert.That(oaths.TrySettle(stone, thaven, true), Is.False, "settled twice");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoAtMostAndSmashingEndsOne()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);
        var oaths = server.System<WGOathStoneSystem>();
        var moods = server.System<ThavenMoodsSystem>();
        var ask = server.System<WGPlayerAskSystem>();

        EntityUid thaven = default;
        var stones = new List<Entity<WGOathStoneComponent>>();
        await server.WaitPost(() => thaven = ThavenTestKit.Place(entMan, map, Carver, 1, 1));
        await pair.RunTicksSync(5);

        for (var i = 0; i < 2; i++)
        {
            var stone = await Carve(pair, map, thaven, "one oath");
            await server.WaitAssertion(() =>
            {
                var human = ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 2, 1);
                Assert.That(oaths.TryOffer(stone, Body(entMan, thaven), human), Is.True);
                Assert.That(ask.TryAccept(human, Alert), Is.True);
                Assert.That(server.System<SharedHandsSystem>().TryDrop(thaven, stone.Owner, checkActionBlocker: false), Is.True);
            });
            stones.Add(stone);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Oath), Has.Count.EqualTo(2));
            var rock = ThavenTestKit.Place(entMan, map, ThavenTestKit.Rock, 1, 1);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(thaven, rock), Is.True);
            Assert.That(oaths.TryCarve(Body(entMan, thaven), rock, "a third"), Is.False, "a third oath");

            var heat = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Heat"), 10);
            server.System<DamageableSystem>().TryChangeDamage(stones[0].Owner, heat);
            Assert.That(entMan.EntityExists(stones[0].Owner), Is.True, "a little fire ruined it");
            server.System<SharedDestructibleSystem>().DestroyEntity(stones[0].Owner);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Oath).Select(mood => mood.Id), Is.EqualTo(new[] { stones[1].Comp!.MoodId }));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FollowsTheMindAndEndsInCryo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);
        var oaths = server.System<WGOathStoneSystem>();
        var moods = server.System<ThavenMoodsSystem>();
        var minds = server.System<SharedMindSystem>();
        var hands = server.System<SharedHandsSystem>();

        EntityUid thaven = default, mind = default;
        ThavenMoodsBoundComponent scan = default!;
        await server.WaitPost(() =>
        {
            thaven = ThavenTestKit.Place(entMan, map, Carver, 1, 1);
            mind = minds.CreateMind(null, "Patience").Owner;
            minds.TransferTo(mind, thaven);
            scan = server.ResolveDependency<ISerializationManager>()
                .CreateCopy(entMan.GetComponent<ThavenMoodsBoundComponent>(thaven), notNullableOverride: true);
        });
        await pair.RunTicksSync(5);

        var stone = await Carve(pair, map, thaven, "one oath");
        await server.WaitAssertion(() =>
        {
            var human = ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 2, 1);
            Assert.That(oaths.TryOffer(stone, Body(entMan, thaven), human), Is.True);
            Assert.That(server.System<WGPlayerAskSystem>().TryAccept(human, Alert), Is.True);

            // A clone from a scan made before the oath.
            var clone = ThavenTestKit.Place(entMan, map, Carver, 1, 2);
            entMan.AddComponent(clone, scan, true);
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Oath), Is.Empty);
            minds.TransferTo(mind, clone);
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Oath).Select(mood => mood.Id), Is.EqualTo(new[] { stone.Comp!.MoodId }));
            minds.TransferTo(mind, null, createGhost: false);
            minds.TransferTo(mind, clone);
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Oath), Has.Count.EqualTo(1), "it came twice");

            Assert.That(hands.TryDrop(thaven, stone.Owner, checkActionBlocker: false), Is.True);
            Assert.That(hands.TryPickupAnyHand(human, stone.Owner, checkActionBlocker: false), Is.True);
            entMan.EventBus.RaiseLocalEvent(human, new CryosleepEnterEvent(human, null));
            Assert.That(moods.GetMoods(clone, ThavenMoodSource.Oath), Is.Empty, "the oath is stuck in cryosleep");
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Oath), Is.Empty);
            Assert.That(oaths.TrySettle(stone, clone, true), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RocksComeOffTheWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);

        EntityUid thaven = default, wall = default;
        await server.WaitAssertion(() =>
        {
            thaven = ThavenTestKit.Place(entMan, map, Carver, 1, 1);
            wall = ThavenTestKit.Place(entMan, map, "WallRock", 2, 1);
            Assert.That(server.System<WGRockBreakerSystem>().TryBreak((thaven, entMan.GetComponent<WGRockBreakerComponent>(thaven)), wall), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var held = server.System<SharedHandsSystem>().EnumerateHeld(thaven).ToList();
            Assert.That(held, Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<MetaDataComponent>(held[0]).EntityPrototype?.ID, Is.EqualTo(ThavenTestKit.Rock));
            Assert.That(entMan.EntityExists(wall), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    private static Entity<WGOathCarverComponent> Body(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGOathCarverComponent>(uid));
    }

    /// <summary>Has a Thaven carve a rock, and returns the stone, which is in their hand.</summary>
    private static async Task<Entity<WGOathStoneComponent>> Carve(TestPair pair, TestMapData map, EntityUid thaven, string words)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = server.System<SharedHandsSystem>();
        await server.WaitAssertion(() =>
        {
            var rock = ThavenTestKit.Place(entMan, map, ThavenTestKit.Rock, 1, 1);
            Assert.That(server.System<WGOathStoneSystem>().TryCarve(Body(entMan, thaven), rock, words), Is.False, "carved a rock on the floor");
            Assert.That(hands.TryPickupAnyHand(thaven, rock), Is.True);
            Assert.That(server.System<WGOathStoneSystem>().TryCarve(Body(entMan, thaven), rock, new string('x', 201)), Is.False, "carved a page");
            Assert.That(server.System<WGOathStoneSystem>().TryCarve(Body(entMan, thaven), rock, words), Is.True);
        });
        await pair.RunSeconds(1);

        Entity<WGOathStoneComponent> stone = default;
        await server.WaitAssertion(() =>
        {
            var held = hands.EnumerateHeld(thaven).Single();
            stone = (held, entMan.GetComponent<WGOathStoneComponent>(held));
        });
        return stone;
    }
}

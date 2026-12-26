#nullable enable
using System.Linq;
using Content.Server._Impstation.Thaven;
using Content.Server._WG.RaceThaven.Cairn;
using Content.Shared._Impstation.Thaven;
using Content.Shared._WG.RaceThaven.Cairn;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Rejuvenate;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

#pragma warning disable RA0002 // reads the names on the stones

namespace Content.IntegrationTests.Tests._WG.RaceThaven;

/// <summary>A cairn swaps one rolled Mood and nothing else, makes its player wait at every cairn, and takes one rock from each Thaven.</summary>
[TestFixture]
[TestOf(typeof(WGCairnSystem))]
public sealed class CairnTest
{
    private const string Cairn = "WGThavenCairn";
    private const string Sitter = "WGThavenTestSitter";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobThaven
  id: WGThavenTestSitter
  components:
  - type: WGCairnKeeper
    sitTime: 1
";

    [Test]
    public async Task SwapsOneRolledMood()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);
        var cairns = server.System<WGCairnSystem>();
        var moods = server.System<ThavenMoodsSystem>();

        EntityUid thaven = default, other = default;
        Entity<WGCairnComponent> first = default, second = default;
        int chosen = 0, rolled = 0;
        await server.WaitAssertion(() =>
        {
            thaven = ThavenTestKit.Place(entMan, map, Sitter, 2, 1);
            other = ThavenTestKit.Place(entMan, map, Sitter, 2, 3);
            server.PlayerMan.SetAttachedEntity(pair.Player!, thaven);
            first = NewCairn(entMan, map, 1, 1);
            second = NewCairn(entMan, map, 3, 1);

            moods.AddMood(thaven, moods.RollMood(server.ProtoMan.Index<ThavenMoodPrototype>("Haunted"), ThavenMoodSource.Chosen));
            moods.FillOwnMoods(thaven);
            chosen = moods.GetMoods(thaven, ThavenMoodSource.Chosen).Single().Id;
            rolled = moods.GetMoods(thaven, ThavenMoodSource.Rolled).Single().Id;

            Assert.That(cairns.TrySit(first, Keeper(entMan, thaven), chosen), Is.False, "a chosen Mood can be swapped");
            Assert.That(cairns.TrySit(first, Keeper(entMan, other), 0), Is.False, "a body without a player sat");
            Assert.That(cairns.TrySit(first, Keeper(entMan, thaven), rolled), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            var now = moods.GetMoods(thaven, ThavenMoodSource.Rolled).Single();
            Assert.That(now.Id, Is.Not.EqualTo(rolled), "the Mood stayed");
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Chosen).Single().Id, Is.EqualTo(chosen));
            Assert.That(cairns.TrySit(second, Keeper(entMan, thaven), 0), Is.False, "another cairn is a way round the wait");

            entMan.EventBus.RaiseLocalEvent(thaven, new RejuvenateEvent());
            Assert.That(cairns.TrySit(second, Keeper(entMan, thaven), 0), Is.True);
            rolled = now.Id;
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(moods.GetMoods(thaven, ThavenMoodSource.Rolled).Single().Id, Is.EqualTo(rolled), "looking back changed a Mood");
            Assert.That(cairns.TrySit(first, Keeper(entMan, thaven), 0), Is.False, "looking back has no wait");

            // The one let go never comes straight back, and the new one fits the rest.
            var many = ThavenTestKit.Place(entMan, map, Sitter, 4, 3);
            moods.FillOwnMoods(many);
            for (var i = 0; i < 30; i++)
            {
                var old = moods.GetMoods(many, ThavenMoodSource.Rolled)[0];
                Assert.That(moods.TrySwapRolled(many, old.Id), Is.True);
                var all = moods.GetMoods(many, ThavenMoodSource.Rolled);
                Assert.That(all, Has.Count.EqualTo(2));
                Assert.That(all[1].ProtoId, Is.Not.EqualTo(old.ProtoId));
                Assert.That(all[0].Conflicts, Does.Not.Contain(all[1].ProtoId.Id));
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EachLaysOneStone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ThavenTestKit.Deck(pair);
        var cairns = server.System<WGCairnSystem>();

        await server.WaitAssertion(() =>
        {
            var builder = ThavenTestKit.Place(entMan, map, Sitter, 2, 1);
            var cairn = NewCairn(entMan, map, 1, 1);
            cairns.SetBuilder(cairn, builder);
            Assert.That(cairn.Comp.Builder, Is.Not.Empty);
            Assert.That(Lay(cairn, builder), Is.False, "the builder laid a sixth");

            for (var i = 0; i < 7; i++)
            {
                var guest = ThavenTestKit.Place(entMan, map, Sitter, 2, 2);
                Assert.That(Lay(cairn, guest), Is.True);
                Assert.That(Lay(cairn, guest), Is.False, "two from one Thaven");
            }

            Assert.That(cairn.Comp.Added, Has.Count.EqualTo(7));
            Assert.That(Lay(cairn, ThavenTestKit.Place(entMan, map, Sitter, 2, 2)), Is.False, "it grows without end");

            var recipe = server.ProtoMan.Index<ConstructionPrototype>(Cairn);
            var whitelist = server.System<EntityWhitelistSystem>();
            Assert.That(whitelist.IsWhitelistPass(recipe.EntityWhitelist, builder), Is.True);
            Assert.That(whitelist.IsWhitelistPass(recipe.EntityWhitelist, ThavenTestKit.Place(entMan, map, ThavenTestKit.Human, 4, 1)), Is.False);
        });

        await pair.CleanReturnAsync();
        return;

        bool Lay(Entity<WGCairnComponent> cairn, EntityUid who)
        {
            return cairns.TryAddStone(cairn, who, ThavenTestKit.Place(entMan, map, ThavenTestKit.Rock, 1, 2));
        }
    }

    private static Entity<WGCairnComponent> NewCairn(IEntityManager entMan, TestMapData map, int x, int y)
    {
        var uid = ThavenTestKit.Place(entMan, map, Cairn, x, y);
        return (uid, entMan.GetComponent<WGCairnComponent>(uid));
    }

    private static Entity<WGCairnKeeperComponent> Keeper(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGCairnKeeperComponent>(uid));
    }
}

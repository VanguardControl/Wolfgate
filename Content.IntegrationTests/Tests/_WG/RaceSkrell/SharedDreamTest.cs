#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceSkrell.Dream;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.SSDIndicator;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>Sleepers walk a shared garden, whatever touches a body takes its player back, and nobody is left behind.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellDreamSystem))]
public sealed class SharedDreamTest
{
    [Test]
    public async Task GuestsComeLeaveAGiftAndGoBackWhenTheirBodyIsHurt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var dreams = entMan.System<WGSkrellDreamSystem>();
        var sleep = entMan.System<SleepingSystem>();
        var guest = await server.AddDummySession("guest");

        EntityUid skrell = default, human = default, awake = default;
        WGSkrellDreamHostComponent host = default!;
        await server.WaitAssertion(() =>
        {
            skrell = Player(entMan, map, pair.Player!, SkrellTestKit.Skrell, 1);
            human = Player(entMan, map, guest, "MobHuman", 3);
            awake = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 4, 2);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            host = entMan.GetComponent<WGSkrellDreamHostComponent>(skrell);

            Assert.That(sleep.TrySleeping(human), Is.True);
            Assert.That(dreams.TryOpen((skrell, host)), Is.True);
            Assert.That(entMan.HasComponent<SleepingComponent>(skrell), Is.True);
            Assert.That(SkrellTestKit.Water(entMan, skrell), Is.EqualTo(540f).Within(1f));
            Assert.That(entMan.HasComponent<WGSkrellDreamSelfComponent>(pair.Player!.AttachedEntity), Is.True, "the Skrell isn't in its dream");
            Assert.That(entMan.GetComponent<SSDIndicatorComponent>(skrell).IsSSD, Is.False, "the body looks like a player who left");
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGSkrellDreamInvitedComponent>(awake), Is.False, "someone awake was asked");
            var invite = entMan.GetComponent<WGSkrellDreamInvitedComponent>(human);
            Assert.That(dreams.TryJoin((human, invite)), Is.True);
            var self = guest.AttachedEntity!.Value;
            Assert.That(entMan.HasComponent<WGSkrellDreamSelfComponent>(self), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(self).MapUid, Is.EqualTo(host.Map));
            Assert.That(entMan.HasComponent<DamageableComponent>(self), Is.False, "someone can be hurt in a dream");
            Assert.That(host.Garden, Has.Count.EqualTo(1), "the guest left nothing");

            // Anything that hurts the body takes the player back to it at once.
            entMan.RemoveComponent<GodmodeComponent>(human);
            entMan.System<DamageableSystem>().TryChangeDamage(human, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, true);
            Assert.That(guest.AttachedEntity, Is.EqualTo(human), "the player learns nothing of the blow");
            Assert.That(entMan.HasComponent<WGSkrellDreamerComponent>(human), Is.False);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var garden = host.Map;
            Assert.That(sleep.TryWaking(skrell, force: true), Is.True);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(skrell));
            Assert.That(host.Map, Is.Null);
            Assert.That(host.Garden, Has.Count.EqualTo(1), "the garden forgot the gift");
            Assert.That(entMan.IsQueuedForDeletion(garden!.Value), Is.True, "the garden stays");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NobodyIsLeftInADreamWhoseBodiesAreGone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);
        var dreams = entMan.System<WGSkrellDreamSystem>();
        var sleep = entMan.System<SleepingSystem>();
        var first = await server.AddDummySession("first");
        var second = await server.AddDummySession("second");

        EntityUid skrell = default, one = default, two = default;
        await server.WaitAssertion(() =>
        {
            skrell = Player(entMan, map, pair.Player!, SkrellTestKit.Skrell, 1);
            one = Player(entMan, map, first, "MobHuman", 2);
            two = Player(entMan, map, second, "MobHuman", 3);
            SkrellTestKit.SetWater(entMan, skrell, 600f);
            Assert.That(sleep.TrySleeping(one), Is.True);
            Assert.That(sleep.TrySleeping(two), Is.True);
            Assert.That(dreams.TryOpen((skrell, entMan.GetComponent<WGSkrellDreamHostComponent>(skrell))), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            foreach (var guest in new[] { one, two })
            {
                Assert.That(dreams.TryJoin((guest, entMan.GetComponent<WGSkrellDreamInvitedComponent>(guest))), Is.True);
            }

            entMan.DeleteEntity(one);
            Assert.That(entMan.HasComponent<WGSkrellDreamSelfComponent>(first.AttachedEntity), Is.False, "a player whose body is gone stays in the figure");

            entMan.DeleteEntity(skrell);
            Assert.That(second.AttachedEntity, Is.EqualTo(two), "a guest stays when the dreamer is gone");
            Assert.That(entMan.HasComponent<WGSkrellDreamerComponent>(two), Is.False);
        });
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Count<WGSkrellDreamSelfComponent>(), Is.Zero, "a figure is left");
        });
        await pair.CleanReturnAsync();
    }

    private static EntityUid Player(IEntityManager entMan, TestMapData map, ICommonSession session, string prototype, int x)
    {
        var minds = entMan.System<SharedMindSystem>();
        minds.WipeMind(session.ContentData()?.Mind);
        var body = SkrellTestKit.PlaceSafe(entMan, map, prototype, x, 1);
        minds.TransferTo(minds.CreateMind(session.UserId).Owner, body);
        Assert.That(session.AttachedEntity, Is.EqualTo(body));
        return body;
    }
}

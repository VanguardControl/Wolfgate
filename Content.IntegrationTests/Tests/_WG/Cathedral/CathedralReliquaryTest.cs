#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client.Clickable;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Reliquary: what lies in its cases can't be had until one is unlocked or broken, and the key is on the Precentor's belt.</summary>
[TestFixture]
[TestOf(typeof(WGReliquarySystem))]
public sealed class CathedralReliquaryTest
{
    [Test]
    public async Task LockedUntilOpened()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var hands = em.System<SharedHandsSystem>();
        var interact = em.System<SharedInteractionSystem>();
        var verbs = em.System<SharedVerbSystem>();
        var text = server.ResolveDependency<ILocalizationManager>();
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(15.5f, 28f));
        bool InCase(EntityUid item) => em.HasComponent<WGCathedralReliquaryComponent>(em.GetComponent<TransformComponent>(item).ParentUid);
        bool Seen(EntityUid item, bool clickable) => pair.Client.EntMan.EntityExists(pair.ToClientUid(item)) && pair.Client.EntMan.HasComponent<ClickableComponent>(pair.ToClientUid(item)) == clickable;
        void Beside(EntityUid what) => watch.Transform.SetCoordinates(viewer, em.GetComponent<TransformComponent>(what).Coordinates.Offset(new Vector2(0f, -1f)));

        List<Entity<WGCathedralReliquaryComponent>> cases = new();
        EntityUid relic = default;
        await server.WaitAssertion(() =>
        {
            cases = em.AllEntities<WGCathedralReliquaryComponent>().OrderBy(one => watch.At(one).X).ToList();
            Assert.That(cases, Has.Count.EqualTo(5));
            Assert.That(em.AllEntities<WGRelicComponent>().Count(one => InCase(one)), Is.EqualTo(2), "The relics lie about.");
            Assert.That(em.AllEntities<WGSultanIconComponent>().All(one => InCase(one)), Is.True, "The icon lies about.");
            relic = em.AllEntities<WGRelicComponent>().Select(one => one.Owner).First(one => em.GetComponent<TransformComponent>(one).ParentUid == cases[0].Owner);

            Beside(cases[0]);
            em.EventBus.RaiseLocalEvent(cases[0], new InteractHandEvent(viewer, cases[0]));
            Assert.That(cases[0].Comp.Open, Is.False, "It opens to anybody.");
            Assert.That(interact.InRangeAndAccessible(viewer, relic), Is.False, "It can be had through the glass.");
            Assert.That(em.System<ExamineSystemShared>().GetExamineText(cases[0], viewer).ToString(), Does.Contain(em.GetComponent<MetaDataComponent>(relic).EntityName), "Nobody can tell what is in it.");
        });

        // What lies in a case is drawn over it. A click there has to be one at the case, or nothing comes of it.
        Assert.That(await watch.Until(() => Seen(relic, false), 5), Is.True, "It takes the clicks meant for the case.");
        await server.WaitAssertion(() =>
        {
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            em.System<DamageableSystem>().TryChangeDamage(cases[0], new DamageSpecifier(blunt, 40), origin: viewer);
            Assert.That(cases[0].Comp.Broken, Is.True, "The glass holds.");
            Assert.That(InCase(relic), Is.False);
            Assert.That(interact.InRangeAndAccessible(viewer, relic), Is.True, "It still can't be had.");
        });
        Assert.That(await watch.Until(() => Seen(relic, true), 5), Is.True, "It can't be clicked once it is out.");

        // The key: off the belt of whoever leads the choir, and then it isn't there any more.
        Entity<WGPrecentorComponent> precentor = default;
        InteractionVerb? Take() => verbs.GetLocalVerbs(precentor, viewer, typeof(InteractionVerb)).OfType<InteractionVerb>().FirstOrDefault(verb => verb.Text == text.GetString("wg-cathedral-precentor-take-key"));
        await server.WaitAssertion(() =>
        {
            precentor = em.AllEntities<WGPrecentorComponent>().Single();
            Beside(precentor);
            var take = Take();
            Assert.That(take, Is.Not.Null, "There is no key to be seen.");
            verbs.ExecuteVerb(take!, viewer, precentor);
        });
        Assert.That(await watch.Until(() => precentor.Comp!.KeyTaken, 8), Is.True, "It can't be had.");
        EntityUid key = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(Take(), Is.Null, "It has another.");
            key = hands.EnumerateHeld(viewer).FirstOrDefault(em.HasComponent<WGReliquaryKeyComponent>);
            Assert.That(key.IsValid(), Is.True, "Nobody has the key.");
            Beside(cases[4]);
            em.EventBus.RaiseLocalEvent(cases[4], new InteractUsingEvent(viewer, key, cases[4], em.GetComponent<TransformComponent>(cases[4]).Coordinates));
        });
        Assert.That(await watch.Until(() => cases[4].Comp.Open, 6), Is.True, "The key doesn't fit.");

        // Nobody has touched what lies there. Once the world is under it is behind glass again.
        await server.WaitAssertion(() =>
        {
            Assert.That(cases[4].Comp.Broken, Is.False);
            Assert.That(em.AllEntities<WGRelicComponent>().Count(one => InCase(one)), Is.Zero);
            em.System<WGReliquarySystem>().Shut();
            Assert.That(cases.Any(one => one.Comp.Open), Is.False);
            Assert.That(em.AllEntities<WGRelicComponent>().Count(one => InCase(one)), Is.EqualTo(2), "They were left lying on it.");
        });
        await pair.CleanReturnAsync();
    }
}

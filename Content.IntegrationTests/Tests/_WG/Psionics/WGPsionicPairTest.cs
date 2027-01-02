#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Pair;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Pair;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Pair: one thing in two places, real wherever it is taken first, and never two of it.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicPairSystem))]
public sealed class WGPsionicPairTest : WolfmedGameTest
{
    private const string Item = "Crowbar";

    [Test]
    public async Task TheFirstOneTakenIsTheRealOne()
    {
        var map = await CreateTestMap();
        EntityUid mob = default, friend = default, bar = default, echo = default;

        await Server.WaitAssertion(() =>
        {
            mob = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            friend = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4f, 0f)));
            bar = SEntMan.SpawnAttachedTo(Item, map.GridCoords);
            var psionics = SEntMan.System<WGPsionicsSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var psion = psionics.MakePsion(mob, 2, "WGPsionicHush")!.Value;
            psionics.SetHolds(psion, 6);

            // A held thing is over there as well, and a friend takes it from there.
            Assert.That(hands.TryPickupAnyHand(mob, bar));
            // Pointed at bare floor, as a click there does it: at nobody, which isn't null.
            var click = new WGPsionicEntityWorldActionEvent
            {
                Power = "WGPsionicPair", Entity = EntityUid.Invalid, Coords = map.GridCoords.Offset(new Vector2(3f, 0f)),
            };
            SEntMan.EventBus.RaiseLocalEvent(mob, (object) click);
            Assert.That(click.Handled, "it can't be put on bare floor.");
            echo = SEntMan.GetComponent<WGPsionicPairedComponent>(bar).Other!.Value;
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(echo).EntityName, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(bar).EntityName));
            Assert.That(hands.IsHolding(mob, bar), "it left their hand before anybody took it.");
            Take(friend, echo);
            Assert.That(hands.IsHolding(friend, bar), "the friend has nothing.");
            Assert.That(hands.IsHolding(mob, bar), Is.False, "there are two of it.");
            Assert.That(SEntMan.HasComponent<WGPsionicPairedComponent>(bar), Is.False);
            Assert.That(Gone(echo), "the look of it stayed.");

            // Lying about, it is beside itself. Picked up, that is the one.
            Assert.That(hands.TryDrop(friend, bar));
            Assert.That(psionics.TryCast(psion, "WGPsionicPair", bar, null));
            echo = SEntMan.GetComponent<WGPsionicPairedComponent>(bar).Other!.Value;
            Assert.That(hands.TryPickupAnyHand(friend, bar));
        });

        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gone(echo), "one was taken and the other stayed.");
            Assert.That(SEntMan.HasComponent<WGPsionicPairedComponent>(bar), Is.False);
        });
    }

    [Test]
    public async Task ItComesToAnEndAndNothingLivingIsPaired()
    {
        var map = await CreateTestMap();
        EntityUid bar = default, second = default, first = default;
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var mouse = SEntMan.SpawnAttachedTo("MobMouse", map.GridCoords.Offset(new Vector2(1f, 0f)));
            bar = SEntMan.SpawnAttachedTo(Item, map.GridCoords.Offset(new Vector2(1f, 0f)));
            second = SEntMan.SpawnAttachedTo(Item, map.GridCoords.Offset(new Vector2(2f, 0f)));
            var psionics = SEntMan.System<WGPsionicsSystem>();
            var psion = psionics.MakePsion(mob, 2, "WGPsionicHush")!.Value;
            psionics.SetHolds(psion, 6);
            var before = psion.Comp.Holds;
            Assert.That(psionics.TryCast(psion, "WGPsionicPair", mouse, null), Is.False, "a mouse was in two places.");
            Assert.That(psionics.TryCast(psion, "WGPsionicPair", null, map.GridCoords), Is.False, "nothing at all was in two places.");
            Assert.That(psion.Comp.Holds, Is.EqualTo(before));

            Assert.That(psionics.TryCast(psion, "WGPsionicPair", bar, null));
            first = SEntMan.GetComponent<WGPsionicPairedComponent>(bar).Other!.Value;
            Assert.That(psionics.TryCast(psion, "WGPsionicPair", second, null));
            Assert.That(SEntMan.HasComponent<WGPsionicPairedComponent>(bar), Is.False, "they hold two things in two places.");
            Assert.That(Gone(first));
            SEntMan.GetComponent<WGPsionicPairedComponent>(second).Until = TimeSpan.Zero;
        });

        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGPsionicPairedComponent>(second), Is.False, "it never ended.");
            Assert.That(SEntMan.EntityExists(second), "the thing itself went with it.");
            Assert.That(SEntMan.Count<WGPsionicPairedComponent>(), Is.Zero, "the look of it stayed.");
        });
    }

    private void Take(EntityUid user, EntityUid what) =>
        SEntMan.EventBus.RaiseLocalEvent(what, new InteractHandEvent(user, what), true);

    private bool Gone(EntityUid uid) => !SEntMan.EntityExists(uid) || SEntMan.IsQueuedForDeletion(uid);
}

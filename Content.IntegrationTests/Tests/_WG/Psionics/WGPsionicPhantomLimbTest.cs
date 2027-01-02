using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Phantom Hand: a lost arm is a hand again and lost legs carry the body, for as long as a psion holds them.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicPhantomLimbSystem))]
public sealed class WGPsionicPhantomLimbTest
{
    private const string Kinesis = "WGPsionicKinesis";

    private static EntityUid Part(IEntityManager entMan, EntityUid body, BodyPartType type, BodyPartSymmetry side)
    {
        return entMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, type, symmetry: side).Single().Id;
    }

    [Test]
    public async Task ALostArmIsAHandAgainUntilItIsLetGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var hands = server.System<SharedHandsSystem>();
        EntityUid mob = default, friend = default, bar = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 1000f), map.MapId));
            friend = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(503f, 1000f), map.MapId));
            bar = entMan.Spawn("Crowbar", new MapCoordinates(new Vector2(503f, 1000f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Kinesis).Value;
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicPhantomHand", friend, null), Is.False, "a whole body was given another limb.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "a refused Phantom Hand wasn't refunded.");

            Assert.That(server.System<WolfmedBodySystem>().TryDetachPart(Part(entMan, friend, BodyPartType.Arm, BodyPartSymmetry.Left)));
            Assert.That(entMan.GetComponent<HandsComponent>(friend).Hands, Has.Count.EqualTo(1), "the hand didn't go with the arm.");
            Assert.That(psionics.TryCast(ent, "WGPsionicPhantomHand", friend, null), "Phantom Hand failed on somebody with an arm off.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));

            var phantom = entMan.GetComponent<WGPsionicPhantomLimbComponent>(friend);
            Assert.That((phantom.Limb, phantom.Right), Is.EqualTo((BodyPartType.Arm, false)));
            var hand = entMan.GetComponent<HandsComponent>(friend).Hands[phantom.Hand!];
            Assert.That(hands.TryPickup(friend, bar, hand, checkActionBlocker: false), "the phantom hand can't hold anything.");
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicPhantomLimbComponent>(friend), "it let go by itself.");
            server.System<Content.Server._WG.Psionics.Focus.WGPsionicFocusSystem>().End(mob);
            Assert.That(entMan.HasComponent<WGPsionicPhantomLimbComponent>(friend), Is.False);
            Assert.That(entMan.GetComponent<HandsComponent>(friend).Hands, Has.Count.EqualTo(1), "the phantom hand stayed.");
            Assert.That(hands.IsHolding(friend, bar), Is.False, "they are holding something with no hand.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(friend);
            entMan.DeleteEntity(bar);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ALostLegCarriesThemWhileItIsHeld()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var standing = server.System<StandingStateSystem>();
        EntityUid mob = default, friend = default;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(500f, 1100f), map.MapId));
            friend = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(503f, 1100f), map.MapId));
            psionics.MakePsion(mob, 1, Kinesis);
            var graph = server.System<WolfmedBodySystem>();
            Assert.That(graph.TryDetachPart(Part(entMan, friend, BodyPartType.Leg, BodyPartSymmetry.Left)));
            Assert.That(graph.TryDetachPart(Part(entMan, friend, BodyPartType.Leg, BodyPartSymmetry.Right)));

            // Long healed: nothing but the missing legs keeps them down.
            server.System<WoundSystem>().ClearBodyWounds(friend);
            var pain = server.System<PainSystem>();
            pain.SetPain(friend, 0);
            foreach (var (part, _) in server.System<SharedBodySystem>().GetBodyChildren(friend))
            {
                pain.SetPain(part, 0);
            }

            server.System<StatusEffectsSystem>().TryRemoveAllStatusEffects(friend);
            server.System<WolfmedConsciousnessSystem>().Refresh(friend);
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<BodyComponent>(friend).LegEntities, Is.Empty);
            Assert.That(standing.IsDown(friend), "somebody with no legs is on their feet.");
            var ent = (mob, entMan.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(mob));
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicPhantomHand", friend, null), "Phantom Hand failed on somebody with no legs.");
            Assert.That(entMan.GetComponent<WGPsionicPhantomLimbComponent>(friend).Limb, Is.EqualTo(BodyPartType.Leg), "it held an arm that was there.");
            Assert.That(entMan.GetComponent<BodyComponent>(friend).LegEntities, Has.Count.EqualTo(1));
        });

        // Nobody gets up in the first two seconds after going down, whatever put them there.
        await pair.RunTicksSync((int) server.Timing.TickRate * 3);
        await server.WaitAssertion(() =>
        {
            var why = entMan.GetComponent<WolfmedConsciousnessComponent>(friend);
            Assert.That(standing.Stand(friend), $"the leg is there and they still can't stand: {why.State}, {why.Cause}, {why.DownLevel}.");
            entMan.DeleteEntity(mob);
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicPhantomLimbComponent>(friend), Is.False, "the leg outlived its psion.");
            Assert.That(entMan.GetComponent<BodyComponent>(friend).LegEntities, Is.Empty);
            Assert.That(standing.IsDown(friend), "they went on standing on nothing.");
            entMan.DeleteEntity(friend);
        });

        await pair.CleanReturnAsync();
    }
}

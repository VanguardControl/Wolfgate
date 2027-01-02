using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Afloat;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Stunnable;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Afloat: what goes up, how much of it, how it comes down again and who else can have it.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicAfloatSystem))]
public sealed class WGPsionicAfloatTest
{
    private const string Echo = "WGPsionicEcho";
    private const string Kinesis = "WGPsionicKinesis";
    private static readonly ProtoId<WGPsionicPowerPrototype> Afloat = "WGPsionicAfloat";

    [Test]
    public async Task AnItemGoesUpAndComesBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var afloat = server.System<WGPsionicAfloatSystem>();
        var hands = server.System<SharedHandsSystem>();
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var ent = psionics.MakePsion(entMan.Spawn("MobHuman", map.MapCoords), 6, Kinesis).Value;
            Assert.That(ent.Comp.Powers, Does.Contain(Afloat));
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, Afloat, null, null), Is.False, "An empty hand raised something.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(6), "A refusal cost Focus.");

            var items = new List<EntityUid>();
            foreach (var id in new[] { "Crowbar", "Medkit", "Wrench", "FlashlightLantern" })
            {
                var item = Give(ent, id);
                items.Add(item);
                Assert.That(psionics.TryCast(ent, Afloat, null, null), $"{id} didn't go up.");
                Assert.That(entMan.GetComponent<TransformComponent>(item).ParentUid, Is.EqualTo(ent.Owner), "It isn't with them.");
                Assert.That(hands.EnumerateHeld(ent), Does.Not.Contain(item));
                Assert.That(entMan.GetComponent<PhysicsComponent>(item).CanCollide, Is.False);
            }

            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "One Focus each.");
            Assert.That(afloat.Floating(ent), Is.EqualTo(items));
            Assert.That(items.Select(item => entMan.GetComponent<WGPsionicFloatingComponent>(item).Slot), Is.EqualTo(new[] { 0, 1, 2, 3 }));

            var fifth = Give(ent, "Screwdriver");
            Assert.That(psionics.TryCast(ent, Afloat, null, null), Is.False, "A fifth went up.");
            Assert.That(hands.EnumerateHeld(ent), Does.Contain(fifth), "What was refused left their hand.");
            entMan.DeleteEntity(fifth);

            // The last up is the first back, and it is free. Its place is the next one's.
            Use(ent);
            Assert.That(hands.EnumerateHeld(ent), Does.Contain(items[3]), "It didn't come back.");
            Assert.That(entMan.HasComponent<WGPsionicFloatingComponent>(items[3]), Is.False);
            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "Taking one back cost Focus.");
            hands.TryDrop(ent, items[3]);
            Assert.That(entMan.GetComponent<PhysicsComponent>(items[3]).CanCollide, "It was left without a body.");

            // Anyone can take one, with a plain click.
            var thief = entMan.Spawn("MobHuman", map.MapCoords);
            server.System<SharedInteractionSystem>().InteractHand(thief, items[0]);
            Assert.That(hands.EnumerateHeld(thief), Does.Contain(items[0]), "Nobody else could take it.");
            Assert.That(afloat.Floating(ent), Is.EqualTo(new[] { items[1], items[2] }));
            var again = Give(ent, "Wirecutter");
            Assert.That(psionics.TryCast(ent, Afloat, null, null));
            Assert.That(entMan.GetComponent<WGPsionicFloatingComponent>(again).Slot, Is.Zero, "The empty place wasn't filled first.");
            foreach (var uid in items.Append(again).Append(thief).Append(ent.Owner))
                entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
        return;

        EntityUid Give(EntityUid to, string id)
        {
            var item = entMan.Spawn(id, map.MapCoords);
            var hand = entMan.GetComponent<HandsComponent>(to).ActiveHand!;
            Assert.That(hands.TryPickup(to, item, hand, checkActionBlocker: false), $"{id} wouldn't go in their hand.");
            return item;
        }

        void Use(Entity<WGPsionComponent> ent)
        {
            entMan.EventBus.RaiseLocalEvent(ent.Owner, new WGPsionicInstantActionEvent { Power = Afloat, Performer = ent.Owner });
        }
    }

    [Test]
    public async Task SomeThingsStayDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var hands = server.System<SharedHandsSystem>();
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());

            // One size at a time: what a low level can't keep up, a higher one or Kinesis can.
            Try(1, Echo, "Crowbar", true);
            Try(3, Echo, "MopItem", false);
            Try(4, Echo, "MopItem", true);
            Try(1, Kinesis, "MopItem", true);
            Try(6, Echo, "ClothingBackpack", false);
            Try(4, Kinesis, "ClothingBackpack", true);
            Try(5, Kinesis, "ToolboxMechanicalFilled", false);
            Try(6, Kinesis, "ToolboxMechanicalFilled", true);
            Try(6, Kinesis, "MobMouse", false);
        });
        await pair.CleanReturnAsync();
        return;

        void Try(int rank, string discipline, string id, bool goes)
        {
            var ent = psionics.MakePsion(entMan.Spawn("MobHuman", map.MapCoords), rank, discipline)!.Value;
            psionics.SetHolds(ent, 1);
            var item = entMan.Spawn(id, map.MapCoords);
            var hand = entMan.GetComponent<HandsComponent>(ent).ActiveHand!;
            Assert.That(hands.TryPickup(ent, item, hand, checkActionBlocker: false), $"{id} wouldn't go in their hand.");
            Assert.That(psionics.TryCast(ent, Afloat, null, null), Is.EqualTo(goes), $"{id} at level {rank} with {discipline}.");
            entMan.DeleteEntity(ent);
            if (entMan.EntityExists(item))
                entMan.DeleteEntity(item);
        }
    }

    /// <summary>
    /// Hand and air share a parent, so the engine doesn't notice by itself that an item is out of the hand's cover, or back in it.
    /// </summary>
    [Test]
    public async Task ItIsSeenInTheAirAndNotInTheHand()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var hands = server.System<SharedHandsSystem>();
        EntityUid esper = default, item = default;
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            esper = psionics.MakePsion(entMan.Spawn("MobHuman", map.MapCoords), 4, Echo)!.Value.Owner;
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.Sessions.First(), esper);
            item = entMan.Spawn("Crowbar", map.MapCoords);
            Assert.That(hands.TryPickup(esper, item, entMan.GetComponent<HandsComponent>(esper).ActiveHand!, checkActionBlocker: false));
        });
        await pair.RunTicksSync(15);
        await Hidden(true, "in the hand");

        await server.WaitAssertion(() =>
        {
            var ent = (esper, entMan.GetComponent<WGPsionComponent>(esper));
            psionics.SetHolds(ent, 1);
            Assert.That(psionics.TryCast(ent, Afloat, null, null), "It didn't go up.");
        });
        await pair.RunTicksSync(15);
        await Hidden(false, "in the air");

        await server.WaitPost(() => entMan.EventBus.RaiseLocalEvent(esper, new WGPsionicInstantActionEvent { Power = Afloat, Performer = esper }));
        await pair.RunTicksSync(15);
        await Hidden(true, "back in the hand");

        // The floating hands come for the asking, and close while nothing could be kept up.
        try
        {
            await client.WaitPost(() => client.CfgMan.SetCVar(WGPsionicsCVars.FloatingHands, true));
            await Hands(true);
            await server.WaitPost(() => server.System<SharedStunSystem>().TryKnockdown(esper, System.TimeSpan.FromSeconds(1), true));
            await Hands(false);
        }
        finally
        {
            await client.WaitPost(() => client.CfgMan.SetCVar(WGPsionicsCVars.FloatingHands, false));
        }

        await pair.CleanReturnAsync();
        return;

        async Task Hands(bool on)
        {
            // The client asks and the server answers, so both have to run.
            for (var i = 0; i < 60; i++)
            {
                await pair.RunTicksSync(5);
                var now = false;
                await server.WaitPost(() => now = entMan.TryGetComponent(esper, out WGPsionicFloatingHandsComponent look) && look.On == on);
                if (now)
                    return;
            }

            Assert.Fail($"The floating hands never went {(on ? "on" : "off")}.");
        }

        async Task Hidden(bool hidden, string where)
        {
            await client.WaitAssertion(() =>
            {
                var uid = client.EntMan.GetEntity(entMan.GetNetEntity(item));
                Assert.That(client.EntMan.GetComponent<SpriteComponent>(uid).ContainerOccluded, Is.EqualTo(hidden), where);
            });
        }
    }

    /// <summary>Whoever is knocked down, or gone, leaves it all on the floor and none of it in the void.</summary>
    [Test]
    public async Task ItFallsWithThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var hands = server.System<SharedHandsSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid esper = default, item = default;
        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            esper = psionics.MakePsion(entMan.Spawn("MobHuman", map.MapCoords), 4, Echo)!.Value.Owner;
        });

        await Raise();
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGPsionicFloatingComponent>(item), "It didn't stay up.");

            // It goes where they go.
            transform.SetWorldPosition(esper, transform.GetWorldPosition(esper) + new Vector2(0.4f, 0f));
            Assert.That((transform.GetWorldPosition(item) - transform.GetWorldPosition(esper)).Length(), Is.LessThan(0.01f));
            server.System<SharedStunSystem>().TryKnockdown(esper, System.TimeSpan.FromSeconds(1), true);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => OnFloor("They were knocked down."));

        // Something else that moves it has taken it out of the air.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await Raise();
        await server.WaitPost(() => transform.SetLocalPosition(item, new Vector2(0.6f, 0f)));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => OnFloor("Something pushed it."));

        await Raise();
        await server.WaitAssertion(() =>
        {
            entMan.DeleteEntity(esper);
            Assert.That(entMan.EntityExists(item), "It went with them.");
            OnFloor("They were gone.");
            entMan.DeleteEntity(item);
        });
        await pair.CleanReturnAsync();
        return;

        async Task Raise()
        {
            await server.WaitAssertion(() =>
            {
                if (item.IsValid())
                    entMan.DeleteEntity(item);
                item = entMan.Spawn("Crowbar", map.MapCoords);
                Assert.That(hands.TryPickup(esper, item, entMan.GetComponent<HandsComponent>(esper).ActiveHand!, checkActionBlocker: false));
                var ent = (esper, entMan.GetComponent<WGPsionComponent>(esper));
                psionics.SetHolds(ent, 1);
                Assert.That(psionics.TryCast(ent, Afloat, null, null), "It didn't go up.");
            });
        }

        void OnFloor(string why)
        {
            Assert.That(entMan.HasComponent<WGPsionicFloatingComponent>(item), Is.False, why);
            Assert.That(entMan.GetComponent<TransformComponent>(item).ParentUid, Is.EqualTo(map.Grid.Owner).Or.EqualTo(map.MapUid), why);
            Assert.That(entMan.GetComponent<PhysicsComponent>(item).CanCollide, why);
        }
    }
}

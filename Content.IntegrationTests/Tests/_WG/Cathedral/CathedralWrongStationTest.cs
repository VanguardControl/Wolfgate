using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Strangers;
using Content.Server.Access.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Station.Components;
using Content.Shared.Access.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

[TestFixture]
[TestOf(typeof(WGWrongStationSystem))]
public sealed class CathedralWrongStationTest
{
    /// <summary>Seven people play the crew: the shop trades a name for a relic, the clerk stamps, the bar is dry and the captain salutes.</summary>
    [Test]
    public async Task TheyPlayTheCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var transform = ent.System<SharedTransformSystem>();
        var hands = ent.System<SharedHandsSystem>();
        var station = ent.System<WGWrongStationSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 5, radius: 200,
            alter: land => land.Places[WGCathedralSiteKind.Village].RemoveAll(id => id != "WGCathedralVillage4"));
        var land = ent.GetComponent<WGCathedralLandComponent>(ground);
        var crew = new Dictionary<WGStationRole, Entity<WGStationHandComponent>>();
        Entity<WGRelicComponent> goods = default;
        await server.WaitAssertion(() =>
        {
            var all = ent.AllEntities<WGStationHandComponent>().ToList();
            Assert.That(all.Select(one => one.Comp.Number), Is.EquivalentTo(Enumerable.Range(1, 7)));
            foreach (var one in all)
            {
                crew[one.Comp.Role] = one;
                Assert.That(land.Posts.Any(post => post.Kind == WGCathedralPostKind.Player && post.Number == one.Comp.Number
                    && (post.Tile + new Vector2(0.5f, 0.5f) - transform.GetWorldPosition(one)).Length() < 0.6f), Is.True, $"{one.Comp.Role} isn't at their place.");
                Assert.That(ent.GetComponent<BuckleComponent>(one).Buckled, Is.EqualTo(one.Comp.Role == WGStationRole.Waiting), one.Comp.Role.ToString());
                Assert.That(ent.System<InventorySystem>().TryGetSlotEntity(one, "head", out var hat) && (one.Comp.Hat is not { } worn || ent.GetComponent<MetaDataComponent>(hat!.Value).EntityPrototype!.ID == worn), Is.True);
            }

            var counter = land.Posts.Single(post => post.Kind == WGCathedralPostKind.Goods);
            goods = ent.System<WGRelicSystem>().Lying().Single(relic => transform.GetWorldPosition(relic).Floored() == counter.Tile);
            var shop = crew[WGStationRole.Shopkeeper];
            var looks = transform.GetWorldRotation(shop).ToWorldVec();
            Assert.That(Vector2.Dot(looks, Vector2.Normalize(transform.GetWorldPosition(goods) - transform.GetWorldPosition(shop))), Is.GreaterThan(0.8f), "They stand with their back to the counter.");
        });

        var viewer = await PlanetFixture.AttachViewer(pair, ground, transform.GetWorldPosition(crew[WGStationRole.Captain]) - new Vector2(0f, 1f));
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(crew[WGStationRole.Captain].Comp.Saluted, Does.ContainKey(viewer), "The captain didn't salute.");
            var name = ent.GetComponent<MetaDataComponent>(viewer).EntityName;
            var shop = crew[WGStationRole.Shopkeeper];
            transform.SetCoordinates(viewer, ent.GetComponent<TransformComponent>(shop).Coordinates);
            Tell(shop, "sold");
            Assert.That(goods.Comp.Taken, Is.False, "They took nothing for it.");

            var card = ent.SpawnAttachedTo("PassengerIDCard", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            var cards = ent.System<IdCardSystem>();
            cards.TryChangeFullName(card, "Somebody Else", ent.GetComponent<IdCardComponent>(card));
            Assert.That(hands.TryPickupAnyHand(viewer, card), Is.True);
            Tell(shop, "sold");
            Assert.That(goods.Comp.Taken, Is.False, "They took somebody else's name for it.");

            cards.TryChangeFullName(card, name, ent.GetComponent<IdCardComponent>(card));
            Assert.That(Tell(shop, "sold"), Does.Contain(name));
            Assert.That(hands.EnumerateHeld(viewer), Is.EquivalentTo(new[] { goods.Owner }));
            Assert.That(ent.GetComponent<TransformComponent>(card).ParentUid, Is.EqualTo(shop.Owner));
            Assert.That(ent.GetComponent<MetaDataComponent>(shop).EntityName, Is.EqualTo(name));
            Assert.That(station.IsNameless(viewer), Is.True);

            var faces = ent.System<WGCathedralFacesSystem>();
            faces.Count(viewer, 1000f);
            Assert.That(faces.Worst(), Does.Not.Contain(name), "They know who it was.");
            transform.SetCoordinates(card, new EntityCoordinates(viewer, default));
            Assert.That(station.IsNameless(viewer), Is.False, "They have their name back, and nobody knows it.");
            Tell(shop, "sold");
            Assert.That(hands.EnumerateHeld(viewer).Count(), Is.EqualTo(1), "There was another.");
            ent.DeleteEntity(goods);

            Tell(crew[WGStationRole.Barkeeper], "serves");
            Tell(crew[WGStationRole.Barkeeper], "serves");
            Assert.That(hands.EnumerateHeld(viewer).Count(), Is.EqualTo(1), "One cup to each.");
            ent.DeleteEntity(hands.EnumerateHeld(viewer).Single());

            Tell(crew[WGStationRole.Clerk], "sells");
            var receipt = hands.EnumerateHeld(viewer).Single();
            Assert.That(ent.GetComponent<PaperComponent>(receipt).StampedBy, Has.Count.EqualTo(1));
            var paper = ent.SpawnAttachedTo("Paper", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            var clerk = crew[WGStationRole.Clerk];
            ent.EventBus.RaiseLocalEvent(clerk, new InteractUsingEvent(viewer, paper, clerk, ent.GetComponent<TransformComponent>(clerk).Coordinates));
            Assert.That(ent.GetComponent<PaperComponent>(paper).StampedBy, Has.Count.EqualTo(1), "The clerk didn't stamp it.");
        });

        // Its doors open on its own rooms. All that the One Room has for a village that isn't there lead out to it.
        var room = ent.GetComponent<WGOneRoomComponent>(ground);
        var way = room.Ways[0];
        await server.WaitAssertion(() =>
        {
            Assert.That(room.Ways, Has.Count.EqualTo(3 * WGOneRoomSystem.Each));
            Assert.That(room.Ways.Select(one => one.OnlyOut), Is.All.True);
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, way.OutsideAt + way.HouseWard * 0.4f));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<TransformComponent>(viewer).MapUid, Is.EqualTo(ground), "They wanted one of its rooms and are in the One Room.");
            transform.SetCoordinates(viewer, new EntityCoordinates(room.Level, way.InsideAt - way.RoomWard * 0.2f));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<TransformComponent>(viewer).MapUid, Is.EqualTo(ground), "It leads nowhere.");
            Assert.That((transform.GetWorldPosition(viewer) - way.OutsideAt).Length(), Is.LessThan(1.8f));
        });

        // What is said aboard a station comes back here.
        await server.WaitAssertion(() =>
        {
            var rites = ent.System<WGCathedralSystem>();
            Assert.That(rites.SaidAboard(), Is.Null);
            ent.System<SharedMapSystem>().CreateMap(out var map);
            var grid = ent.System<SharedMapSystem>().CreateGridEntity(map);
            ent.System<SharedMapSystem>().SetTile(grid, Vector2i.Zero, new Tile(1));
            ent.AddComponent<BecomesStationComponent>(grid);
            transform.SetCoordinates(viewer, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            ent.System<ChatSystem>().TrySendInGameICMessage(viewer, "Has anyone seen my boots?", InGameICChatType.Speak, false);
            Assert.That(rites.SaidAboard(), Does.Contain("my boots"));
        });
        await pair.CleanReturnAsync();

        string Tell(EntityUid who, string node)
        {
            var told = new WGStrangerNodeEvent(viewer, node, "-");
            ent.EventBus.RaiseLocalEvent(who, ref told);
            Assert.That(told.Line, Is.Not.Empty.And.Not.Contains("wg-cathedral"), node);
            return told.Line;
        }
    }
}

#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Gravity;
using Content.Server.NPC.HTN;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.ShipPa;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>Where crew shove what is in their way.</summary>
[TestOf(typeof(WGCrewSystem))]
public sealed class WGCrewShoveTest : InteractionTest
{
    private const int Size = 9;

    /// <summary>A crate isn't shoved onto somebody in a seat, which would knock them off it, but to the other side.</summary>
    [Test]
    public async Task CrewShoveNoCrateOntoAnybody()
    {
        EntityUid crew = default, crate = default, sitter = default;
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var deck = maps.CreateGridEntity(MapData.MapId);
            var plating = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < Size; x++)
            for (var y = 0; y < Size; y++)
                tiles.Add((new Vector2i(x, y), plating));
            maps.SetTiles(deck.Owner, deck.Comp, tiles);
            Server.System<SharedTransformSystem>().SetCoordinates(deck, new EntityCoordinates(MapData.MapUid, new Vector2(6f, 0f)));
            Server.System<GravitySystem>().EnableGravity(deck);

            // A wall with one gap, and the crate in it.
            for (var y = 0; y < Size; y++)
            {
                if (y != 4)
                    SEntMan.SpawnAtPosition("WallSolid", new EntityCoordinates(deck, new Vector2(4.5f, y + 0.5f)));
            }

            var crews = Server.System<WGCrewSystem>();
            crate = SEntMan.SpawnAtPosition("CrateGenericSteel", new EntityCoordinates(deck, new Vector2(4.5f, 4.5f)));
            var seat = SEntMan.SpawnAtPosition("Chair", new EntityCoordinates(deck, new Vector2(5.5f, 5.5f)));
            sitter = crews.SpawnCrewman(WGCrewRoles.Deckhand, new EntityCoordinates(deck, new Vector2(5.5f, 5.5f)), "shove")!.Value;
            SEntMan.RemoveComponent<HTNComponent>(sitter);
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(sitter, sitter, seat), Is.True);

            crew = crews.SpawnCrewman(WGCrewRoles.Deckhand, new EntityCoordinates(deck, new Vector2(2.5f, 4.5f)), "shove")!.Value;
            SEntMan.GetComponent<WGCrewComponent>(crew).PostRange = 0.25f;
            // With a jetpack they would fly round the wall.
            if (Server.System<InventorySystem>().TryGetSlotEntity(crew, "suitstorage", out var pack))
                SEntMan.DeleteEntity(pack.Value);
            SEntMan.EnsureComponent<ShipAlertComponent>(deck).GeneralQuarters = true;
            crews.SetPost(crew, new EntityCoordinates(deck, new Vector2(6.5f, 4.5f)));
            // After the post, which puts the crew's defaults on the blackboard.
            var htn = SEntMan.GetComponent<HTNComponent>(crew);
            htn.Blackboard.SetValue("NavShove", true);
            htn.Blackboard.SetValue("IdleRange", 0.1f);
        });

        Vector2 At(EntityUid uid) => SEntMan.GetComponent<TransformComponent>(uid).LocalPosition;
        for (var waited = 0; waited < 900 && At(crew).X <= 5.2f; waited += 10)
        {
            await RunTicks(10);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(At(crew).X, Is.GreaterThan(5.2f), $"They don't get past the crate: they are at {At(crew)}, and it is at {At(crate)}.");
            Assert.That(At(crate).Y, Is.LessThan(4f), "The crate went to the empty side.");
            Assert.That(SEntMan.GetComponent<BuckleComponent>(sitter).Buckled, Is.True, "Whoever sat there still does.");
        });
    }
}

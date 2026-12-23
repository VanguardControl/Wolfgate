#nullable enable
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.Server._WG.ShipSmite;
using Content.Server._WG.TradeGoods.Components;
using Content.Shared._Mono.Ships.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.ShipSmite;

/// <summary>The ship smite throws what is loose on a ship, leaves what is anchored, and refuses anything but a ship.</summary>
[TestFixture]
[TestOf(typeof(WGShipSmiteSystem))]
public sealed class ShipSmiteTest
{
    private const int Deck = 25;

    [Test]
    public async Task ThrowsLooseItemsOnShipsOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var smites = server.System<WGShipSmiteSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var middle = new Vector2(Deck / 2f, Deck / 2f);
        var beside = middle + new Vector2(0f, 3f);
        EntityUid item = default, chair = default;

        await server.WaitPost(() =>
        {
            NumobTestKit.Floor(pair, map, Deck, Deck, gravity: true);
            item = entMan.SpawnAttachedTo("Crowbar", new EntityCoordinates(grid, middle));
            chair = entMan.SpawnAttachedTo("Chair", new EntityCoordinates(grid, beside));
        });
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(chair).Anchored, "Precondition: the chair is anchored.");
            Assert.That(smites.TryShake(grid, out var refusal), Is.False, "A grid nothing marks as a ship was shaken.");
            Assert.That(refusal, Is.Not.Null);

            entMan.EnsureComponent<VesselComponent>(grid);
            entMan.EnsureComponent<WGTradeStationComponent>(grid);
            Assert.That(smites.TryShake(grid, out _), Is.False, "A station was shaken.");
            Assert.That(entMan.HasComponent<WGShipSmiteComponent>(grid), Is.False);
            entMan.RemoveComponent<WGTradeStationComponent>(grid);

            Assert.That(smites.TryShake(grid, out _), "A ship was refused.");
            Assert.That(smites.TryShake(grid, out _), Is.False, "A second smite stacked on the first.");
        });

        // Part-way into the first pulse: a later one may bring the item back.
        await pair.RunSeconds(0.4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Vector2.Distance(Position(item), middle), Is.GreaterThan(0.5f), "The loose item wasn't thrown.");
            Assert.That(Vector2.Distance(Position(chair), beside), Is.LessThan(0.01f), "The anchored chair moved.");
        });

        await pair.RunSeconds(8f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGShipSmiteComponent>(grid), Is.False, "The smite never ended.");
            Assert.That(entMan.GetComponent<TransformComponent>(item).GridUid, Is.EqualTo(grid), "The item was thrown off the ship.");
            Assert.That(Vector2.Distance(Position(chair), beside), Is.LessThan(0.01f), "The anchored chair moved.");
        });

        await pair.CleanReturnAsync();

        Vector2 Position(EntityUid uid) => entMan.GetComponent<TransformComponent>(uid).LocalPosition;
    }
}

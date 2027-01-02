#nullable enable
using System.Linq;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>An Esper's certificate is carried like a driving licence: it goes in every wallet, and the holder's own game expects it to.</summary>
[TestFixture]
public sealed class WGEsperCertificateWalletTest
{
    private static readonly EntProtoId Certificate = "WGEsperCertificate";

    [Test]
    public async Task ACertificateGoesInEveryWallet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        var wallets = server.ProtoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(proto => proto.HasComp<StorageComponent>(server.EntMan.ComponentFactory) &&
                            proto.TryComp<ClothingComponent>(out var clothing, server.EntMan.ComponentFactory) &&
                            clothing.Slots.HasFlag(SlotFlags.WALLET) && !pair.IsTestPrototype(proto))
            .Select(proto => proto.ID)
            .ToArray();
        Assert.That(wallets, Is.Not.Empty);

        await server.WaitAssertion(() =>
        {
            var storage = server.System<SharedStorageSystem>();
            foreach (var id in wallets)
            {
                var wallet = server.EntMan.SpawnAttachedTo(id, map.GridCoords);
                var card = server.EntMan.SpawnAttachedTo(Certificate, map.GridCoords);
                Assert.That(storage.Insert(wallet, card, out _, playSound: false), $"{id} turned a certificate away.");
            }
        });

        await client.WaitAssertion(() =>
        {
            var storage = client.System<SharedStorageSystem>();
            foreach (var id in wallets)
            {
                var wallet = client.EntMan.Spawn(id);
                var card = client.EntMan.Spawn(Certificate);
                Assert.That(storage.CanInsert(wallet, card, out _), $"The client expects {id} to turn a certificate away.");
                client.EntMan.DeleteEntity(card);
                client.EntMan.DeleteEntity(wallet);
            }
        });

        await pair.CleanReturnAsync();
    }
}

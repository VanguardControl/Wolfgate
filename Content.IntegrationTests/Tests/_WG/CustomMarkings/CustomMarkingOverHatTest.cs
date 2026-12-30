#nullable enable
using System.Collections.Generic;
using Content.Client._WG.CustomMarkings;
using Content.Client.Humanoid;
using Content.Client.Inventory;
using Content.Shared._WG.CustomMarkings;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.IntegrationTests.Tests._WG.CustomMarkings;

/// <summary>
/// Art on top of clothing draws over the hat, on preview dolls as on bodies. Dolls, harpies and IPCs draw the helmet
/// cover's layer below the hat, and the art used to go under that layer.
/// </summary>
[TestFixture]
[TestOf(typeof(CustomMarkingSystem))]
public sealed class CustomMarkingOverHatTest
{
    private const string Hat = "ClothingHeadHatGreysoft";
    private static readonly string Hash = new('6', CustomMarkingRules.HashLength);

    [TestCase("Human")]
    [TestCase("Harpy")]
    [TestCase("IPC")]
    public async Task DrawnOverTheHatTest(string species)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species)
            .WithCustomMarkings(new List<CustomMarking> { new(Hash, CustomMarkingPlacement.Front) });

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;

            // Covers every facing, so some of it lies on any body.
            var art = new CustomMarkingArt();
            for (var facing = 0; facing < CustomMarkingRules.Facings; facing++)
            {
                for (var y = 0; y < CustomMarkingRules.FrameSize; y++)
                {
                    for (var x = 0; x < CustomMarkingRules.FrameSize; x++)
                    {
                        art.SetPixel(0, facing, x, y, new Rgba32(255, 0, 0, 255));
                    }
                }
            }

            CustomMarkingResources.For(client.ResolveDependency<IResourceCache>()).Store(Hash, art.ToPng());

            var doll = entMan.Spawn(
                client.ResolveDependency<IPrototypeManager>().Index<SpeciesPrototype>(species).DollPrototype,
                MapCoordinates.Nullspace);
            var humanoids = entMan.System<HumanoidAppearanceSystem>();
            humanoids.LoadProfile(doll, profile);

            // The hat put on after the art was added, then the art rebuilt under a hat already worn.
            var hat = entMan.Spawn(Hat, MapCoordinates.Nullspace);
            Assert.That(entMan.System<InventorySystem>().TryEquip(doll, hat, "head", true, true), Is.True);
            AssertOverHat(entMan, doll, "the doll");
            humanoids.LoadProfile(doll, profile);
            AssertOverHat(entMan, doll, "the doll, drawn again");
            entMan.DeleteEntity(doll);
        });

        // A body in the game.
        EntityUid body = default;
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var prototype = server.ProtoMan.Index<SpeciesPrototype>(species).Prototype;
            body = entMan.SpawnAtPosition(prototype, map.GridCoords);
            entMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(body, profile);
            var hat = entMan.SpawnAtPosition(Hat, map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(body, hat, "head", true, true), Is.True);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() => AssertOverHat(client.EntMan, pair.ToClientUid(body), "the body"));
        await pair.CleanReturnAsync();
    }

    private static void AssertOverHat(IEntityManager entMan, EntityUid uid, string who)
    {
        var sprites = entMan.System<SpriteSystem>();
        var sprite = new Entity<SpriteComponent?>(uid, entMan.GetComponent<SpriteComponent>(uid));
        Assert.That(sprites.LayerMapTryGet(sprite, CustomMarkingSystem.LayerKey(0), out var marking, false), Is.True,
            $"{who} shows the marking");
        Assert.That(entMan.GetComponent<InventorySlotsComponent>(uid).VisualLayerKeys.TryGetValue("head", out var keys)
            && keys.Count > 0, Is.True, $"{who} shows the hat");

        foreach (var key in keys!)
        {
            Assert.That(sprites.LayerMapTryGet(sprite, key, out var hat, false), Is.True, key);
            Assert.That(marking, Is.GreaterThan(hat), $"{who} draws the hat over the marking");
        }
    }
}

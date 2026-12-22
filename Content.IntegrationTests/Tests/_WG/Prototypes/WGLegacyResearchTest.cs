using Content.Shared.Research.Components;
using Content.Shared.Research.TechnologyDisk.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Prototypes;

/// <summary>Research saved with a technology or recipe that was since removed loads with the ones that took its place.</summary>
[TestFixture]
public sealed class WGLegacyResearchTest
{
    private const string Saved = "WGLegacyResearchTestDummy";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Saved}
  components:
  - type: TechnologyDatabase
    unlockedTechnologies:
    - UniversalMaterialResearchT1
    - UniversalMaterialResearchT2
    - UniversalPlastitaniumCore
    unlockedRecipes:
    - Magazine556x45mmPlasteelAP
    - AmmoBox556x45mmUranium
  - type: TechnologyDisk
    recipes:
    - AmmoBox9x19mmPlasteelAP
";

    [Test]
    public async Task RemovedIdsAreResolved()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var saved = entMan.SpawnAttachedTo(Saved, map.GridCoords);
            var database = entMan.GetComponent<TechnologyDatabaseComponent>(saved);
            var disk = entMan.GetComponent<TechnologyDiskComponent>(saved);

            Assert.Multiple(() =>
            {
                Assert.That(database.UnlockedTechnologies, Is.EqualTo(new[] { "UniversalMaterialResearchT1", "UniversalMaterialResearchT2" }));
                Assert.That(database.UnlockedRecipes, Is.EqualTo(new[] { "Magazine556x45mmFMJ", "AmmoBox556x45mmUranium" }));
                Assert.That(disk.Recipes, Has.Count.EqualTo(1));
                Assert.That(disk.Recipes![0].Id, Is.EqualTo("AmmoBox9x19mmFMJ"));
            });
        });

        await pair.CleanReturnAsync();
    }
}

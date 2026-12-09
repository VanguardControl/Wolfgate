#nullable enable
using Content.Shared._WG.Performance;
using Content.Shared.Teleportation.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>The stale-reference sweep drops networked references to deleted entities.</summary>
[TestFixture]
[TestOf(typeof(WGStaleRefSweepSystem))]
public sealed class WGStaleRefSweepTest
{
    [Test]
    public async Task DeletedReferencesAreCleared()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var holder = entMan.SpawnEntity("Crowbar", map.GridCoords);
            var kept = entMan.SpawnEntity("Crowbar", map.GridCoords);
            var gone = entMan.SpawnEntity("Crowbar", map.GridCoords);

            var link = entMan.EnsureComponent<LinkedEntityComponent>(holder);
            link.LinkedEntities.Add(kept);
            link.LinkedEntities.Add(gone);
            entMan.EnsureComponent<PortalTimeoutComponent>(holder).EnteredPortal = gone;

            entMan.DeleteEntity(gone);
            entMan.System<WGStaleRefSweepSystem>().SweepNow();

            Assert.That(link.LinkedEntities, Is.EquivalentTo(new[] { kept }), "A deleted link is dropped, a live one kept.");
            Assert.That(entMan.GetComponent<PortalTimeoutComponent>(holder).EnteredPortal, Is.Null, "A deleted portal is forgotten.");

            entMan.DeleteEntity(holder);
            if (entMan.EntityExists(kept))
                entMan.DeleteEntity(kept);
        });

        await pair.CleanReturnAsync();
    }
}

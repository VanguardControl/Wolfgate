#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>
/// The ASF's pillar contracts that run in space, posted from a real Lantern Post station: the wrecks hold what the
/// briefing says, bringing it home finishes the job, and an envoy's ship is bound for another flag's station. The
/// planetside three run through ContractPlanetTest with every other template.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class AsfPillarContractsTest
{
    [Test]
    public async Task PillarJobsRunInSpace()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid central = default, lantern = default, halcyon = default, board = default, mob = default;
        await server.WaitPost(() =>
        {
            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            // Offers are only posted while a sector board stands.
            entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            lantern = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "WGAsfLantern");
            halcyon = ContractFlowTest.Station(server, map, new Vector2(0f, 4000f), "TSFMCHalcyon");
            var grid = ContractFlowTest.Largest(server, lantern);
            board = entMan.SpawnAttachedTo("WGContractBoardASF", new EntityCoordinates(grid, 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Pathfinder").Owner, mob);
        });

        foreach (var (id, item) in new[]
                 {
                     ("WGContractAsfSleepers", "WGContractStasisBag"),
                     ("WGContractAsfLastCopies", "WGContractRecordCase"),
                 })
        {
            WGContract contract = default!;
            await server.WaitAssertion(() =>
            {
                contract = contracts.PostOffer(id)!;
                Assert.That(contract, Is.Not.Null, $"{id} could not be posted.");
                Assert.That(contracts.ForceAccept(mob, contract.Id, board), Is.True, $"{id} could not start.");
                Assert.That(contract.Items, Has.Count.EqualTo(contract.Count));
                foreach (var find in contract.Items)
                {
                    Assert.That(entMan.GetComponent<MetaDataComponent>(find).EntityPrototype!.ID, Is.EqualTo(item));
                    Assert.That(entMan.GetComponent<TransformComponent>(find).GridUid, Is.EqualTo(contract.WreckGrid),
                        $"{id} left a find outside its wreck.");
                    xforms.SetCoordinates(find, new EntityCoordinates(ContractFlowTest.Largest(server, lantern), 1.5f, 1.5f));
                }
            });

            await PoolManager.WaitUntil(server, () => contract.Status == WGContractStatus.Completed, 600);
        }

        await server.WaitAssertion(() =>
        {
            var envoy = contracts.PostOffer("WGContractAsfEnvoyPassage")!;
            Assert.That(envoy, Is.Not.Null, "The envoy's passage could not be posted.");
            // Caelestinus Central flies another flag too, and either may be drawn.
            Assert.That(envoy.Destination, Is.EqualTo(halcyon).Or.EqualTo(central), "The envoy was not bound for another flag's station.");
        });

        await pair.CleanReturnAsync();
    }
}

#nullable enable
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._WG.Augments;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.StepTrigger.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>Species that can't buy the sole sensors avoid floor traps by nature (report 2588).</summary>
[TestFixture]
[TestOf(typeof(TrapAvoiderSystem))]
public sealed class NaturalTrapAvoiderTest
{
    [Test]
    public async Task SpeciesBarredFromTheSolesDontTripMines()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var mine = entities.Spawn("LandMineExplosive", MapCoordinates.Nullspace);
            Assert.That(Trips("MobHuman"), Is.True);

            foreach (var sole in new[] { "WGAugmentLeftThreatSole", "WGAugmentRightThreatSole" })
            {
                var barred = prototypes.Index<WGAugmentPrototype>(sole).SpeciesBlacklist;
                Assert.That(barred, Is.Not.Null.And.Not.Empty);
                Assert.That(barred, Does.Contain(new ProtoId<SpeciesPrototype>("Tajaran")));
                foreach (var species in barred!)
                    Assert.That(Trips(prototypes.Index(species).Prototype), Is.False, $"{species} can't buy {sole} and sets off mines.");
            }

            entities.DeleteEntity(mine);

            bool Trips(string id)
            {
                var body = entities.Spawn(id, MapCoordinates.Nullspace);
                var ev = new StepTriggerAttemptEvent { Source = mine, Tripper = body };
                entities.EventBus.RaiseLocalEvent(mine, ref ev);
                entities.DeleteEntity(body);
                return !ev.Cancelled;
            }
        });

        await pair.CleanReturnAsync();
    }
}

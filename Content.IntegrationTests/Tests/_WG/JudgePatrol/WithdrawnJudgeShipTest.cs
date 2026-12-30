#nullable enable
using System.Linq;
using Content.Shared._WG.Encounters;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.JudgePatrol;

/// <summary>The Judge Roswell was withdrawn: no patrol or responder flies it.</summary>
[TestFixture]
public sealed class WithdrawnJudgeShipTest
{
    private const string Roswell = "WGRoswell";

    [Test]
    public async Task NoEncounterFliesTheRoswell()
    {
        await using var pair = await PoolManager.GetServerClient();
        var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();

        await pair.Server.WaitAssertion(() =>
        {
            foreach (var encounter in prototypes.EnumeratePrototypes<WGEncounterPrototype>())
            {
                foreach (var ship in encounter.Ships)
                {
                    Assert.That(ship.Vessels.Select(vessel => vessel.Id), Has.None.EqualTo(Roswell), encounter.ID);
                    Assert.That(ship.Vessel?.Id, Is.Not.EqualTo(Roswell), encounter.ID);
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}

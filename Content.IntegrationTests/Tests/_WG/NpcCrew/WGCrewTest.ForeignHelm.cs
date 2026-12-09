#nullable enable
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>A crewman posted to one hull takes no helm on another, nor any once his own hull is gone (report 1890).</summary>
    [Test]
    public async Task CrewNeverWorksAnotherHullsConsoles()
    {
        var home = await CreateDeck(new Vector2(820, 700), 7, true);
        var other = await CreateDeck(new Vector2(880, 700), 7, true);
        EntityUid mob = default, helm = default;
        await Server.WaitPost(() =>
        {
            helm = SEntMan.SpawnAtPosition(TestHelm, new EntityCoordinates(other, new Vector2(3.5f)));
            mob = SEntMan.SpawnAtPosition("MobHuman", new EntityCoordinates(other, new Vector2(2.5f, 3.5f)));
            SEntMan.EnsureComponent<WGCrewComponent>(mob);
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var pilots = Server.System<WGPilotDutySystem>();
            var crewSys = Server.System<WGCrewSystem>();
            var crew = SEntMan.GetComponent<WGCrewComponent>(mob);

            Assert.That(pilots.TryFindHelm(mob, out var found) && found == helm, Is.True,
                "Crew with no post take the helm where they stand.");

            crew.Post = new EntityCoordinates(home, new Vector2(2.5f, 2.5f));
            Assert.That(crewSys.MayCrewGrid(mob, home), Is.True, "Crew serve their own hull.");
            Assert.That(pilots.TryFindHelm(mob, out _), Is.False, "Crew don't take a stranger's helm.");

            SEntMan.DeleteEntity(home);
            Assert.That(pilots.TryFindHelm(mob, out _), Is.False, "Crew whose hull is lost don't take a stranger's helm.");
            SEntMan.DeleteEntity(mob);
        });
    }
}

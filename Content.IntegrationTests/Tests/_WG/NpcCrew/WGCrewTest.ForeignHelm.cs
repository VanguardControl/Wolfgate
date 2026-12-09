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
    /// <summary>A crewman posted to one hull works no console on another, nor any once his own hull is gone.</summary>
    [Test]
    public async Task CrewNeverWorksAnotherHullsConsoles()
    {
        var home = await CreateDeck(new Vector2(820, 700), 7, true);
        var other = await CreateDeck(new Vector2(880, 700), 7, true);
        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            var crewSys = Server.System<WGCrewSystem>();
            mob = SEntMan.SpawnAtPosition("MobHuman", new EntityCoordinates(other, new Vector2(2.5f, 2.5f)));
            Assert.That(crewSys.MayCrewGrid(mob, other), Is.True, "One who is not crew is not held back.");

            var crew = SEntMan.EnsureComponent<WGCrewComponent>(mob);
            Assert.That(crewSys.MayCrewGrid(mob, other), Is.True, "Crew with no post serve where they stand.");

            crew.Post = new EntityCoordinates(home, new Vector2(2.5f, 2.5f));
            Assert.That(crewSys.MayCrewGrid(mob, home), Is.True, "Crew serve their own hull.");
            Assert.That(crewSys.MayCrewGrid(mob, other), Is.False, "Crew don't take a stranger's helm.");

            SEntMan.DeleteEntity(home);
            Assert.That(crewSys.MayCrewGrid(mob, other), Is.False, "Crew whose hull is lost don't take a stranger's helm.");
            Assert.That(Server.System<WGPilotDutySystem>().TryFindHelm(mob, out _), Is.False);
            SEntMan.DeleteEntity(mob);
        });
    }
}

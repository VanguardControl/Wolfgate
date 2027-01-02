#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Surgery;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Surgery;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Interaction;
using Content.Server.Research.Systems;
using Content.Shared.Research.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Surgery;

/// <summary>The operating computer tracks the operating table's patient, and research unlocks operations.</summary>
[TestFixture]
[TestOf(typeof(OperatingComputerSystem))]
public sealed class OperatingComputerTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task ComputerTracksTablePatient()
    {
        var map = await CreateTestMap();
        EntityUid computer = default;
        EntityUid table = default;
        EntityUid patient = default;

        await Server.WaitAssertion(() =>
        {
            table = SEntMan.SpawnAttachedTo("OperatingTable", map.GridCoords);
            var computerCoords = map.GridCoords.Offset(new System.Numerics.Vector2(1, 0));
            computer = SEntMan.SpawnAttachedTo("WGOperatingComputer", computerCoords);
            patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(patient, null, table), Is.True,
                "The test patient should buckle to the operating table.");

            var scalpel = SEntMan.SpawnAttachedTo("Scalpel", map.GridCoords);
            var used = new InteractUsingEvent(patient, scalpel, computer,
                SEntMan.GetComponent<TransformComponent>(computer).Coordinates);
            SEntMan.EventBus.RaiseLocalEvent(computer, used);
        });

        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            var component = SEntMan.GetComponent<OperatingComputerComponent>(computer);
            Assert.That(component.Table, Is.EqualTo(table), "The computer should find the adjacent table.");
            Assert.That(component.Patient, Is.EqualTo(patient), "The computer should track the table's occupant.");
        });
    }

    [Test]
    public async Task OperatingComputerUpgradeLockFollowsPatientResearch()
    {
        var map = await CreateTestMap();
        EntityUid patient = default;
        EntityUid server = default;
        EntityUid computer = default;

        await Server.WaitAssertion(() =>
        {
            var coords = map.GridCoords;
            patient = SEntMan.SpawnAttachedTo("MobHuman", coords);
            server = SEntMan.SpawnAttachedTo("ResearchAndDevelopmentServer",
                coords.Offset(new System.Numerics.Vector2(2, 0)));
            computer = SEntMan.SpawnAttachedTo("WGOperatingComputer",
                coords.Offset(new System.Numerics.Vector2(1, 0)));

            var research = SEntMan.System<ResearchSystem>();
            Assert.That(SEntMan.TryGetComponent<ResearchClientComponent>(computer, out var client), Is.True);
            Assert.That(SEntMan.TryGetComponent<ResearchServerComponent>(server, out var serverComp), Is.True);

            var surgery = SEntMan.System<SurgicalOperationSystem>();
            var operation = SProtoMan.Index<SurgicalOperationPrototype>("WGAdvancedTendWoundsBrute");
            Assert.That(surgery.IsOperationLocked(operation, patient), Is.True,
                "an unresearched operating-computer upgrade should start locked.");

            research.RegisterClient(computer, server, client, serverComp);
            Assert.That(surgery.IsOperationLocked(operation, patient), Is.True,
                "a linked computer without the technology should stay locked.");

            research.AddTechnology(server, "WGAdvancedSurgery");
            Assert.That(surgery.IsOperationLocked(operation, patient), Is.False,
                "patient-specific research should unlock the operation in the catalog.");

            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(patient, coords.Offset(new System.Numerics.Vector2(10f, 0f)));
            Assert.That(surgery.IsOperationLocked(operation, patient), Is.True,
                "moving the patient out of the computer's range should lock it again.");
        });
    }

    [Test]
    public async Task ResearchUnlocksOperation()
    {
        var map = await CreateTestMap();
        EntityUid database = default;

        await Server.WaitAssertion(() =>
        {
            database = SEntMan.SpawnAttachedTo("Wrench", map.GridCoords);
            SEntMan.EnsureComponent<TechnologyDatabaseComponent>(database);
            SEntMan.System<ResearchSystem>().AddTechnology(database, "WGAdvancedSurgery");
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SurgicalOperationSystem>().IsUnlocked("WGImplantRemoval"), Is.True,
                "Researching WGAdvancedSurgery should unlock implant removal.");
            Assert.That(SEntMan.System<SurgicalOperationSystem>().IsUnlocked("WGMendSkin"), Is.True,
                "An operation without a research lock stays available.");
        });
    }
}

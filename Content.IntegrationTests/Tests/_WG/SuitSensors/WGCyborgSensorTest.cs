#nullable enable
using System.Linq;
using Content.Server.Emp;
using Content.Server.Medical.CrewMonitoring;
using Content.Server.Medical.SuitSensors;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Emp;
using Content.Shared.Medical.SuitSensor;
using Content.Shared.Mind;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.SuitSensors;

/// <summary>A cyborg can put itself on the crew monitor, and only the cyborg can.</summary>
[TestFixture]
[TestOf(typeof(SuitSensorSystem))]
public sealed class WGCyborgSensorTest
{
    /// <summary>One chassis with a robotics console transponder, which has a frequency of its own, and one without.</summary>
    [TestCase("BorgChassisEngineer")]
    [TestCase("BorgChassisSyndicateAssault")]
    public async Task CyborgReportsItsCoordinates(string chassis)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid borg = default, monitor = default;
        uint? frequency = null;

        await server.WaitAssertion(() =>
        {
            var minds = entMan.System<SharedMindSystem>();
            monitor = entMan.SpawnAtPosition("CrewMonitoringServer", map.GridCoords);
            borg = entMan.SpawnAtPosition(chassis, map.GridCoords);
            var other = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(borg, "Test Cyborg");
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, borg);
            frequency = entMan.GetComponent<DeviceNetworkComponent>(borg).TransmitFrequency;

            Assert.That(entMan.TryGetComponent<SuitSensorComponent>(borg, out var sensor), Is.True, "a cyborg has no sensors.");
            Assert.That(sensor!.Mode, Is.EqualTo(SuitSensorMode.SensorOff), "a cyborg reports before it chose to.");
            Assert.That(FindVerb(other), Is.Null, "someone else can switch a cyborg's sensors.");

            var verb = FindVerb(borg);
            Assert.That(verb, Is.Not.Null, "a cyborg can't switch its own sensors.");
            server.System<SharedVerbSystem>().ExecuteVerb(verb!, borg, borg);
            Assert.That(sensor.Mode, Is.EqualTo(SuitSensorMode.SensorCords));
        });

        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            var listed = entMan.GetComponent<CrewMonitoringServerComponent>(monitor).SensorStatus.Values
                .Where(status => status.SuitSensorUid == entMan.GetNetEntity(borg)).ToList();
            Assert.That(listed, Has.Count.EqualTo(1), "the crew monitor doesn't list the cyborg.");
            Assert.Multiple(() =>
            {
                Assert.That(listed[0].Name, Is.EqualTo("Test Cyborg"));
                Assert.That(listed[0].Job, Is.EqualTo(Loc.GetString("job-name-borg")));
                Assert.That(listed[0].IsAlive, Is.True);
                Assert.That(listed[0].Coordinates, Is.Not.Null, "it reports no coordinates.");
                Assert.That(entMan.GetComponent<DeviceNetworkComponent>(borg).TransmitFrequency, Is.EqualTo(frequency),
                    "the sensors changed what the chassis talks to the robotics console on.");
            });

            entMan.System<EmpSystem>().DoEmpEffects(borg, 0, TimeSpan.FromSeconds(5));
            Assert.That(entMan.HasComponent<EmpDisabledComponent>(borg), Is.False, "the sensors let an EMP disable the whole cyborg.");
        });

        await pair.CleanReturnAsync();

        Verb? FindVerb(EntityUid user)
        {
            var text = Loc.GetString("suit-sensor-mode-cords");
            return server.System<SharedVerbSystem>().GetLocalVerbs(borg, user, typeof(Verb))
                .FirstOrDefault(verb => verb.Category == VerbCategory.SetSensor && verb.Text == text);
        }
    }
}

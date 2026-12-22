#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Synthetics;
using Content.Server.Station.Systems;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Organ;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Synthetics;

/// <summary>The surge pump: a burst that ends by itself, doesn't stack with overclocking and needs a synthetic chassis.</summary>
[TestFixture]
public sealed class WGServoSurgeTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    [Test]
    public async Task BurstDoesNotStackAndEndsTest()
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        var rated = 0f;

        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBiotype(WGBiotype.Synthetic);
            body = SEntMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
            rated = Speed(body);
            var surge = SEntMan.AddComponent<WGServoSurgeComponent>(body);
            Assert.That(Fire(body), "the surge was refused on a charged, cool chassis.");

            var surged = Speed(body);
            Assert.That(surged, Is.GreaterThan(rated), "the surge did not speed the chassis up.");
            Assert.That(surge.EndsAt, Is.Not.Null);

            Assert.That(SEntMan.System<WGChassisPanelSystem>().SetOverclock(body, true, body), "overclock refused.");
            Assert.That(Speed(body), Is.LessThanOrEqualTo(MathF.Max(surged, surge.Speed) + 0.01f), "overclocking stacked with the surge.");
            SEntMan.System<WGChassisPanelSystem>().SetOverclock(body, false, body);
        });

        await RunSeconds(8f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<WGServoSurgeComponent>(body).EndsAt, Is.Null, "the surge never ended.");
            Assert.That(Speed(body), Is.LessThanOrEqualTo(rated + 0.01f), "the surge's speed outlived it.");
        });
    }

    [Test]
    public async Task OnlyAChassisSurgesTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            SEntMan.AddComponent<WGServoSurgeComponent>(human);
            Assert.That(Fire(human), Is.False, "a flesh body surged.");

            foreach (var id in new[] { "WGOrganSurgePump", "WGOrganSurgeSynthHeart" })
            {
                var pump = SEntMan.SpawnAttachedTo(id, map.GridCoords);
                Assert.That(SEntMan.GetComponent<OrganComponent>(pump).OnAdd?.ContainsKey("WGServoSurge"), Is.True, $"{id} gives no surge.");
            }
        });
    }

    /// <summary>A surge replaces a boost, keeps a slowdown and never slows a faster body.</summary>
    [TestCase(1f, 4.5f, 1.5f)]
    [TestCase(1.25f, 4.5f, 1.5f)]
    [TestCase(2f, 4.5f, 2f)]
    [TestCase(0.5f, 4.5f, 0.75f)]
    [TestCase(1f, 6.75f, 1f)]
    public void SurgeModifierTest(float modifier, float baseSpeed, float expected)
    {
        Assert.That(WGServoSurgeSpeedSystem.Surge(modifier, baseSpeed, 4.5f, 1.5f), Is.EqualTo(expected).Within(0.001f));
    }

    private float Speed(EntityUid body)
    {
        return SEntMan.GetComponent<MovementSpeedModifierComponent>(body).SprintSpeedModifier;
    }

    private bool Fire(EntityUid body)
    {
        var ev = new WGServoSurgeActionEvent { Performer = body };
        SEntMan.EventBus.RaiseLocalEvent(body, ev);
        return ev.Handled;
    }
}

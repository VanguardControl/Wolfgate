using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Drowsiness;
using Content.Shared.StatusEffect;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.WolfChem.DrowsyNaps;

/// <summary>#2976: a drowsy nap ends by itself. Sleep that somebody already had, or that a drug forces, does not.</summary>
[TestFixture]
public sealed class DrowsyNapTest
{
    [Test]
    public async Task OnlyTheNapsOwnSleepEnds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid napper = default;
        EntityUid sleeper = default;
        EntityUid gassed = default;

        // One drowsy incident of two seconds, now, and no second one while the test runs.
        void MakeDrowsy(EntityUid body)
        {
            var drowsy = em.EnsureComponent<DrowsinessComponent>(body);
            drowsy.DurationOfIncident = new Vector2(2f, 2f);
            drowsy.TimeBetweenIncidents = new Vector2(600f, 600f);
            drowsy.NextIncidentTime = TimeSpan.Zero;
        }

        await server.WaitPost(() =>
        {
            var mix = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            mix.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            mix.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, mix);

            napper = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            sleeper = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            gassed = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<SleepingSystem>().TrySleeping(sleeper);
            MakeDrowsy(napper);
            MakeDrowsy(sleeper);
            MakeDrowsy(gassed);
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<SleepingComponent>(napper), Is.True, "No nap started.");
            // As N2O does on top of a nap.
            server.System<StatusEffectsSystem>().TryAddStatusEffect<ForcedSleepingComponent>(gassed, "ForcedSleep",
                TimeSpan.FromSeconds(1), false);
        });

        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<SleepingComponent>(napper), Is.False, "The nap didn't end.");
                Assert.That(em.HasComponent<SleepingComponent>(sleeper), Is.True, "A nap woke somebody already asleep.");
                Assert.That(em.HasComponent<SleepingComponent>(gassed), Is.True, "A nap woke somebody gas put under.");
            });
        });

        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }
}

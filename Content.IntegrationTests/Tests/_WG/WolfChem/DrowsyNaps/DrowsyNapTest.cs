using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Carrying;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Drowsiness;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.WolfChem.DrowsyNaps;

/// <summary>
/// #2976: a drowsy nap ends by itself. Sleep that somebody already had, or that a drug forces, does not, and waking
/// never cuts a knockout, a stun or a carry short.
/// </summary>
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

        await server.WaitPost(() =>
        {
            FillWithAir(server.System<AtmosphereSystem>(), map.MapUid);
            napper = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            sleeper = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            gassed = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<SleepingSystem>().TrySleeping(sleeper);
            MakeDrowsy(em, napper);
            MakeDrowsy(em, sleeper);
            MakeDrowsy(em, gassed);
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

    [Test]
    public async Task WakingCutsNothingShort()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid knocked = default;
        EntityUid stunned = default;
        EntityUid carried = default;

        await server.WaitPost(() =>
        {
            FillWithAir(server.System<AtmosphereSystem>(), map.MapUid);
            knocked = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            stunned = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            carried = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            MakeDrowsy(em, knocked);
            MakeDrowsy(em, stunned);
            MakeDrowsy(em, carried);
        });

        await pair.RunTicksSync(5);

        // All three land inside the two-second nap and outlast it.
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<SleepingComponent>(knocked), Is.True, "No nap started.");
            Assert.That(server.System<RMCSizeStunSystem>().TryKnockOut(knocked, TimeSpan.FromSeconds(8)), Is.True);
            Assert.That(server.System<SharedStunSystem>().TryStun(stunned, TimeSpan.FromSeconds(8), true), Is.True);
            em.EnsureComponent<BeingCarriedComponent>(carried);
        });

        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<SleepingComponent>(knocked), Is.True, "Woke while knocked out.");
                Assert.That(em.HasComponent<StunnedComponent>(knocked), Is.True, "The nap's end freed a knocked out body.");
                Assert.That(em.HasComponent<StunnedComponent>(stunned), Is.True, "The nap's end took a stun off.");
                Assert.That(em.HasComponent<SleepingComponent>(carried), Is.True, "Woke while carried.");
            });
            em.RemoveComponent<BeingCarriedComponent>(carried);
        });

        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<SleepingComponent>(knocked), Is.False, "Didn't wake once the knockout was over.");
                Assert.That(em.HasComponent<SleepingComponent>(stunned), Is.False, "Didn't wake once the stun was over.");
                Assert.That(em.HasComponent<SleepingComponent>(carried), Is.False, "Didn't wake once set down.");
            });
        });

        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    private static void FillWithAir(AtmosphereSystem atmos, EntityUid mapUid)
    {
        var mix = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        mix.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        mix.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        atmos.SetMapAtmosphere(mapUid, false, mix);
    }

    /// <summary>One drowsy incident of two seconds, now, and no second one while the test runs.</summary>
    private static void MakeDrowsy(IEntityManager em, EntityUid body)
    {
        var drowsy = em.EnsureComponent<DrowsinessComponent>(body);
        drowsy.DurationOfIncident = new Vector2(2f, 2f);
        drowsy.TimeBetweenIncidents = new Vector2(600f, 600f);
        drowsy.NextIncidentTime = TimeSpan.Zero;
    }
}

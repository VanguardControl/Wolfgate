#nullable enable
using Content.Server._WG.AdsIncursion.Components;
using Content.Server._WG.AdsIncursion.Systems;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Shared._WG.Encounters;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.AdsIncursion;

/// <summary>Which of the incursion's ships fly on with nobody near them, and which encounters are kept though they sleep.</summary>
[TestFixture]
[TestOf(typeof(WGAdsCampaignSystem))]
public sealed class WGAdsFarShipsTest
{
    /// <summary>Everything of the incursion's is kept. What is on its way somewhere flies on until its encounter is over.</summary>
    [Test]
    public async Task ShipsOnTheirWayFlyOnAndAllAreKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Ask<WGAdsDeploymentComponent>(), Is.EqualTo((true, true)), "A deployment on its way to found a node");
                Assert.That(Ask<WGAdsSweepComponent>(), Is.EqualTo((true, true)), "A sweep");
                Assert.That(Ask<WGAdsNodeComponent>(), Is.EqualTo((true, false)), "A node");
                Assert.That(Ask<WGAdsPicketComponent>(), Is.EqualTo((true, false)), "A picket");
                Assert.That(Ask<WGAdsInterdictorComponent>(), Is.EqualTo((true, true)), "An interdictor on its way");
                Assert.That(Ask<WGAdsInterdictorComponent>(interdictor => interdictor.Arrived = true), Is.EqualTo((true, false)), "An interdictor at its post");
                Assert.That(Sentinel(WGAdsSentinelPhase.Inbound), Is.EqualTo((true, true)), "A sentinel flying in");
                Assert.That(Sentinel(WGAdsSentinelPhase.Circling), Is.EqualTo((true, false)), "A sentinel on its rounds");
                Assert.That(Sentinel(WGAdsSentinelPhase.Attacking), Is.EqualTo((true, true)), "A sentinel out to attack");
                Assert.That(Ask<WGAdsDreadnoughtComponent>(), Is.EqualTo((true, false)), "A dreadnought with nothing to go for");
                Assert.That(Ask<WGAdsDreadnoughtComponent>(dreadnought => dreadnought.Target = EntityUid.FirstUid), Is.EqualTo((true, true)),
                    "A dreadnought on its way to a target");
                Assert.That(Ask<WGAdsSweepComponent>(over: true), Is.EqualTo((true, false)), "A sweep that is over");
            });
        });

        await pair.CleanReturnAsync();
        return;

        (bool Stays, bool FliesOn) Sentinel(WGAdsSentinelPhase phase)
        {
            return Ask<WGAdsSentinelComponent>(sentinel => sentinel.Phase = phase);
        }

        (bool Stays, bool FliesOn) Ask<T>(Action<T>? set = null, bool over = false) where T : IComponent, new()
        {
            var uid = entMan.Spawn(null, MapCoordinates.Nullspace);
            entMan.AddComponent<WGEncounterComponent>(uid).Resolution = over ? WGEncounterResolution.Expired : null;
            var campaign = entMan.AddComponent<T>(uid);
            set?.Invoke(campaign);
            var ev = new WGEncounterLeftAloneEvent(uid);
            entMan.EventBus.RaiseLocalEvent(uid, ref ev, true);
            entMan.DeleteEntity(uid);
            return (ev.Stays, ev.FliesOn);
        }
    }
}

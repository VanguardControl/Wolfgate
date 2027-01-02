#nullable enable
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.ReaverCampaign.Components;
using Content.Server._WG.ReaverCampaign.Systems;
using Content.Shared._WG.Encounters;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.ReaverCampaign;

/// <summary>Which of the campaign's ships fly on with nobody near them, and which encounters are kept though they sleep.</summary>
[TestFixture]
[TestOf(typeof(WGReaverCampaignSystem))]
public sealed class WGReaverFarShipsTest
{
    /// <summary>Everything of the campaign's is kept. What is on its way somewhere flies on until its encounter is over.</summary>
    [Test]
    public async Task ShipsOnTheirWayFlyOnAndAllAreKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Ask<WGReaverConvoyComponent>(), Is.EqualTo((true, true)), "A convoy on its way to found a stronghold");
                Assert.That(Ask<WGReaverPatrolComponent>(), Is.EqualTo((true, true)), "A patrol");
                Assert.That(Ask<WGReaverRaidComponent>(), Is.EqualTo((true, true)), "A raid");
                Assert.That(Ask<WGReaverResponseComponent>(), Is.EqualTo((true, true)), "A response to an attack");
                Assert.That(Ask<WGReaverStrongholdComponent>(), Is.EqualTo((true, false)), "A stronghold");
                Assert.That(Reinforcement(WGReaverReinforcementPhase.Inbound), Is.EqualTo((true, true)), "A reinforcement flying in");
                Assert.That(Reinforcement(WGReaverReinforcementPhase.Docked), Is.EqualTo((true, false)), "A reinforcement docked to its stronghold");
                Assert.That(Reinforcement(WGReaverReinforcementPhase.Holding), Is.EqualTo((true, false)), "A reinforcement holding beside its stronghold");
                Assert.That(Reinforcement(WGReaverReinforcementPhase.Sortie), Is.EqualTo((true, true)), "A reinforcement out to attack");
                Assert.That(Ask<WGReaverRaidComponent>(over: true), Is.EqualTo((true, false)), "A raid that is over");
            });
        });

        await pair.CleanReturnAsync();
        return;

        (bool Stays, bool FliesOn) Reinforcement(WGReaverReinforcementPhase phase)
        {
            return Ask<WGReaverReinforcementComponent>(reinforcement => reinforcement.Phase = phase);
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

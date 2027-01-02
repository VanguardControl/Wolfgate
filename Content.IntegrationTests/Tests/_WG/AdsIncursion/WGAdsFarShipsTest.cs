#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.AdsIncursion.Components;
using Content.Server._WG.AdsIncursion.Systems;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.AdsIncursion;

/// <summary>Which of the incursion's ships fly on with nobody near them, and which encounters are kept though they sleep.</summary>
[TestFixture]
[TestOf(typeof(WGAdsCampaignSystem))]
public sealed class WGAdsFarShipsTest
{
    /// <summary>
    /// Everything of the incursion's is kept. What is on its way somewhere flies on until it is there or its encounter
    /// is over.
    /// </summary>
    [Test]
    public async Task ShipsOnTheirWayFlyOnAndAllAreKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var objectives = pair.Server.System<WGCrewObjectiveSystem>();
        var map = await pair.CreateTestMap();
        var lead = new WGEncounterShipState { Grid = map.Grid, Group = "incursion" };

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
                Assert.That(Dreadnought(), Is.EqualTo((true, false)), "A dreadnought with nothing to go for");
                Assert.That(Dreadnought(EntityUid.FirstUid), Is.EqualTo((true, true)), "A dreadnought on its way to a target");
                Assert.That(Ask<WGAdsSweepComponent>(over: true), Is.EqualTo((true, false)), "A sweep that is over");
            });

            Assert.That(objectives.SetQueue(lead.Grid, lead.Group, new List<WGCrewObjective>
            {
                new() { Kind = WGCrewObjectiveKind.GoTo, Position = new Vector2(20000f, 0f), Range = 500f },
                new() { Kind = WGCrewObjectiveKind.Hold },
            }), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(Sentinel(WGAdsSentinelPhase.Circling), Is.EqualTo((true, true)), "A sentinel on its way back to its rounds");
                Assert.That(Dreadnought(), Is.EqualTo((true, true)), "A dreadnought on its way to its node");
            });

            objectives.Control(lead.Grid, lead.Group, WGCrewSetupAction.Skip);
            Assert.Multiple(() =>
            {
                Assert.That(Sentinel(WGAdsSentinelPhase.Circling), Is.EqualTo((true, false)), "A sentinel back on its rounds");
                Assert.That(Dreadnought(), Is.EqualTo((true, false)), "A dreadnought at its node");
            });
            objectives.Cancel(lead.Grid, lead.Group);
        });

        await pair.CleanReturnAsync();
        return;

        (bool Stays, bool FliesOn) Sentinel(WGAdsSentinelPhase phase)
        {
            return Ask<WGAdsSentinelComponent>(sentinel =>
            {
                sentinel.Lead = "lead";
                sentinel.Phase = phase;
            });
        }

        (bool Stays, bool FliesOn) Dreadnought(EntityUid? target = null)
        {
            return Ask<WGAdsDreadnoughtComponent>(dreadnought =>
            {
                dreadnought.Lead = "lead";
                dreadnought.Target = target;
            });
        }

        (bool Stays, bool FliesOn) Ask<T>(Action<T>? set = null, bool over = false) where T : IComponent, new()
        {
            var uid = entMan.Spawn(null, MapCoordinates.Nullspace);
            var encounter = entMan.AddComponent<WGEncounterComponent>(uid);
            encounter.Resolution = over ? WGEncounterResolution.Expired : null;
            encounter.Ships["lead"] = lead;
            var campaign = entMan.AddComponent<T>(uid);
            set?.Invoke(campaign);
            var ev = new WGEncounterLeftAloneEvent(uid);
            entMan.EventBus.RaiseLocalEvent(uid, ref ev, true);
            entMan.DeleteEntity(uid);
            return (ev.Stays, ev.FliesOn);
        }
    }
}

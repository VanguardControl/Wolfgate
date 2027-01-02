using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Noise;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Hush;
using Content.Server._WG.Psionics.Response;
using Content.Server._WG.Psionics.Anomaly;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Response;
using Content.Shared._WG.Psionics.Anomaly;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The core loop: a psion draws while still, loses Holds to noise, can borrow at a price, and staff can trigger a response.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicsSystem))]
public sealed class WGPsionicsCoreTest
{
    private const string Hush = "WGPsionicHush";

    [Test]
    public async Task PublicCastMarksRespectThePowerCatalogue()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            var prototypes = pair.Server.ProtoMan;
            foreach (var (id, shape) in new[]
                     {
                         ("WGPsionicHush", WGShimmerShape.Hush), ("WGPsionicSnuff", WGShimmerShape.Null),
                         ("WGPsionicDeadCalm", WGShimmerShape.Null), ("WGPsionicReturn", WGShimmerShape.Stasis),
                         ("WGPsionicRecall", WGShimmerShape.Fold), ("WGPsionicDread", WGShimmerShape.Echo),
                         ("WGPsionicResonance", WGShimmerShape.Hex),
                     })
            {
                var power = prototypes.Index<WGPsionicPowerPrototype>(id);
                Assert.That(power.Shimmer, Is.True, id);
                Assert.That(power.Tell, Is.Not.EqualTo(WGPsionicTell.None), id);
                Assert.That(WGPsionicsSystem.ShimmerShape(power), Is.EqualTo(shape), id);
            }
            foreach (var id in new[] { "WGPsionicUnobserved", "WGPsionicEntangle", "WGPsionicReach", "WGPsionicLook" })
                Assert.That(prototypes.Index<WGPsionicPowerPrototype>(id).Tell, Is.EqualTo(WGPsionicTell.None), id);
            Assert.That(prototypes.Index<WGPsionicPowerPrototype>("WGPsionicGrip").Shimmer, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APsionDrawsWhileStillAndLosesHoldsToNoise()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var noise = server.System<WGNoiseSystem>();
        var alerts = server.System<AlertsSystem>();
        var transforms = server.System<SharedTransformSystem>();
        var mob = EntityUid.Invalid;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, 400f), map.MapId));
            var ent = psionics.MakePsion(mob, 2, Hush).Value;
            psion = ent.Comp;
            Assert.That(psion.PrimaryDepth, Is.EqualTo(2));
            Assert.That(psionics.Capacity(psion), Is.EqualTo(3));
            Assert.That(psion.Powers, Does.Contain((Robust.Shared.Prototypes.ProtoId<WGPsionicPowerPrototype>) WGPsionics.BeStill));
            Assert.That(psion.Actions.ContainsKey(WGPsionics.BeStill), "the power has no action behind it.");
            Assert.That(alerts.IsShowingAlert(mob, "WGPsionicHolds3"), "the gauge isn't showing.");
            Assert.That(noise.InVacuum(mob), Is.False, "the test needs air to carry noise.");
            Assert.That(psionics.BeginStill(ent), "a psion in a quiet room couldn't go still.");
        });

        // Three Holds at four seconds each in true quiet.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 14f));
        await server.WaitAssertion(() =>
        {
            Assert.That(psion.Holds, Is.EqualTo(3), "a still psion in silence should have filled their hex.");
            Assert.That(entMan.HasComponent<WGPsionicDrawingComponent>(mob), Is.False, "a full psion is still marked as drawing.");
            server.CfgMan.SetCVar(Content.Shared._WG.Noise.WGNoiseCVars.Linger, 60f);
            noise.Make(transforms.GetMapCoordinates(mob), 20f, WGNoiseKind.Device, 1.5f);
        });

        // Loudness 1.5 strips an edge about every seven seconds.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 12f));
        await server.WaitAssertion(() =>
        {
            Assert.That(psion.Holds, Is.LessThan(3), "noise never took a Hold.");
            Assert.That(psion.Quiet, Is.EqualTo(WGPsionicQuiet.Loud));
            var before = psion.Holds;
            psionics.EndStill((mob, psion));
            Assert.That(psionics.BeginStill((mob, psion)), "going still is allowed anywhere; only drawing needs quiet.");
            Assert.That(psion.Holds, Is.EqualTo(before));
            server.CfgMan.SetCVar(Content.Shared._WG.Noise.WGNoiseCVars.Linger, Content.Shared._WG.Noise.WGNoiseCVars.Linger.DefaultValue);
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ResponsesRequireAnAdminByDefault()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var responses = server.System<WGFieldResponseSystem>();
        var hush = server.System<WGPsionicHushSystem>();
        var blocker = server.System<ActionBlockerSystem>();
        var mob = EntityUid.Invalid;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(-400f, 400f), map.MapId));
            var ent = psionics.MakePsion(mob, 6, Hush).Value;
            psion = ent.Comp;
            psionics.SetHolds(ent, 6);
            Assert.That(psion.Holds, Is.EqualTo(6));
            Assert.That(blocker.CanSpeak(mob), "a fresh psion can't speak.");

            // High attention alone must not turn a medical event into an intervention.
            Assert.That(server.CfgMan.GetCVar(WGPsionicsCVars.AutomaticResponses), Is.False);
            Assert.That(server.CfgMan.GetCVar(WGPsionicsCVars.AutomaticOffers), Is.False);
            responses.SetAttention(ent, 90f, answer: true);
        });

        await pair.RunTicksSync(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(psion.Rung, Is.Zero, "A response fired without an admin.");
            responses.Answer((mob, psion), WGFieldResponseSystem.EyesRung);
            Assert.That(psion.Holds, Is.EqualTo(6), "the vision alone should take nothing.");

            responses.BeSilent(mob);
            Assert.That(psion.Holds, Is.Zero, "the order to be silent left them their Holds.");
            Assert.That(hush.IsHushed(mob), "the order to be silent left them their voice.");
            Assert.That(blocker.CanSpeak(mob), Is.False);
            Assert.That(entMan.HasComponent<StunnedComponent>(mob), "the order to be silent didn't hold them still.");

            responses.Still((mob, psion), System.TimeSpan.FromMinutes(1));
            Assert.That(WGPsionicsSystem.Stilled(psion, server.Timing.CurTime));
            Assert.That(psionics.BeginStill((mob, psion)), Is.False, "a stilled psion could still draw.");

            responses.Release((mob, psion));
            Assert.That(WGPsionicsSystem.Stilled(psion, server.Timing.CurTime), Is.False);
            Assert.That(hush.IsHushed(mob), Is.False, "release left them voiceless.");
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CorePowersGoThroughTheGate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var mob = EntityUid.Invalid;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, -400f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, Hush).Value;
            var psion = ent.Comp;

            // Arming and disarming is itself a power, and free.
            Assert.That(psionics.TryCast(ent, WGPsionics.Overdraw, null, null));
            Assert.That(psion.OverdrawArmed);
            Assert.That(psion.Holds, Is.Zero);
            Assert.That(psionics.TryCast(ent, WGPsionics.Overdraw, null, null));
            Assert.That(psion.OverdrawArmed, Is.False);

            // A power the psion hasn't earned is refused outright.
            Assert.That(psionics.TryCast(ent, "WGPsionicNoSuchPower", null, null), Is.False);
            entMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(0, 1f, false)]
    [TestCase(3, 0f, false)]
    [TestCase(3, 1f, true)]
    public async Task AFirstBorrowWarnsBeforeTheBrainCanBeHurt(int strain, float chance, bool hurt)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        await server.WaitAssertion(() =>
        {
            var usual = server.CfgMan.GetCVar(WGPsionicsCVars.OverdrawBrainChance);
            server.CfgMan.SetCVar(WGPsionicsCVars.OverdrawBrainChance, chance);
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(450f, -400f), map.MapId));
            var ent = psionics.MakePsion(mob, 1, "WGPsionicKinesis").Value;
            var brain = server.System<WolfmedLifeSystem>().GetBrainOrgan(mob)!.Value;
            var before = brain.Comp.Health;
            ent.Comp.Strain = strain;
            psionics.SetHolds(ent, 0);
            ent.Comp.OverdrawArmed = true;
            Assert.That(psionics.TryCast(ent, "WGPsionicManifest", null, null), "Overdraw wouldn't borrow one Hold.");
            Assert.That(ent.Comp.Debt, Is.EqualTo(1));
            Assert.That((before - brain.Comp.Health).Float(), Is.EqualTo((hurt ? 1f : 0f) * server.CfgMan.GetCVar(WGPsionicsCVars.OverdrawBrain)).Within(0.01f));
            Assert.That(ent.Comp.Strain, Is.EqualTo(Math.Min(3, strain + 1)));
            Assert.That(ent.Comp.UsableCapacity, Is.GreaterThanOrEqualTo(1));
            server.CfgMan.SetCVar(WGPsionicsCVars.OverdrawBrainChance, usual);
            entMan.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task QuietRestLiftsOneGradeEvenAtFullFocus()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        Entity<WGPsionComponent> ent = default;
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            ent = psionics.MakePsion(entities.Spawn("MobHuman", new MapCoordinates(new Vector2(400f, 400f), map.MapId)), 6, Hush).Value;
            ent.Comp.Strain = 3;
            ent.Comp.RestSeconds = 59.5f;
            psionics.SetHolds(ent, 6);
            Assert.That(ent.Comp.Holds, Is.EqualTo(4));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.Comp.Strain, Is.EqualTo(3), "Just waiting cleared a burn.");
            Assert.That(psionics.BeginStill(ent));
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.Comp.Strain, Is.EqualTo(2));
            Assert.That(ent.Comp.UsableCapacity, Is.EqualTo(5));
            Assert.That(ent.Comp.Holds, Is.EqualTo(4));
            Assert.That(ent.Comp.DrawRate, Is.EqualTo(0.2f).Within(0.01f));
            entities.DeleteEntity(ent.Owner);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoOverdrawBlackoutsLockDrawingButLeaveGrowthAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var spot = new Vector2(350f, 300f);
        var aim = new EntityCoordinates(map.MapUid, spot + new Vector2(0.5f, 0f));
        Entity<WGPsionComponent> ent = default;
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            ent = psionics.MakePsion(entities.Spawn("MobHuman", new MapCoordinates(spot, map.MapId)), 6, Hush).Value;
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicStillwater", null, aim));
            Assert.That(ent.Comp.Strain, Is.Zero, "A paid cast caused strain.");
            Assert.That(psionics.TryCast(ent, "WGPsionicStillwater", null, aim), Is.False);
            Assert.That(ent.Comp.Strain, Is.Zero, "A refusal caused strain.");
            ent.Comp.OverdrawArmed = true;
            Assert.That(psionics.TryCast(ent, "WGPsionicStillwater", null, aim));
            Assert.That(ent.Comp.Strain, Is.EqualTo(2));
            Assert.That(ent.Comp.UsableCapacity, Is.EqualTo(5));
            Assert.That(ent.Comp.BurnoutRemaining, Is.Zero);
            Assert.That(ent.Comp.BlackoutWindow, Is.GreaterThan(server.Timing.CurTime));
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 16f));
        await server.WaitAssertion(() =>
        {
            psionics.SetHolds(ent, 0);
            ent.Comp.OverdrawArmed = true;
            Assert.That(psionics.TryCast(ent, "WGPsionicStillwater", null, aim));
            Assert.That(ent.Comp.BurnoutRemaining, Is.EqualTo(360f));
            Assert.That(ent.Comp.Holds, Is.Zero);
            Assert.That(ent.Comp.UsableCapacity, Is.Zero);
            Assert.That(psionics.BeginStill(ent), Is.False);
            Assert.That(psionics.TryCast(ent, WGPsionics.Overdraw, null, null), Is.False);
            server.System<WGFieldResponseSystem>().Release(ent);
            Assert.That(ent.Comp.BurnoutRemaining, Is.EqualTo(360f), "A storyteller's release cured a burn.");
            ent.Comp.BurnoutRemaining = 0.4f;
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.Comp.Strain, Is.Zero);
            Assert.That(ent.Comp.BurnoutRemaining, Is.Zero);
            Assert.That(ent.Comp.Rank, Is.EqualTo(6));
            Assert.That(ent.Comp.UsableCapacity, Is.EqualTo(6));
            entities.DeleteEntity(ent.Owner);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AStorytellerHoldsTheAnomalyFromThePanel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var responses = server.System<WGFieldResponseSystem>();
        var anomalies = server.System<WGFieldAnomalySystem>();
        var player = pair.Player!;

        await server.WaitAssertion(() =>
        {
            var mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, -200f), map.MapId));
            server.PlayerMan.SetAttachedEntity(player, mob);
            Assert.That(anomalies.Find(map.MapId), Is.Null);
            Assert.That(responses.HandlePanel(player, new WGFieldResponseAnomalyMessage(WGFieldResponseAnomalyOrder.Release)).Error, "releasing an anomaly that isn't there went through.");

            Assert.That(responses.HandlePanel(player, new WGFieldResponseAnomalyMessage(WGFieldResponseAnomalyOrder.Summon)).Error, Is.False);
            var anomaly = anomalies.Find(map.MapId);
            Assert.That(anomaly, Is.Not.Null, "the panel summoned no anomaly.");
            var comp = entMan.GetComponent<WGFieldAnomalyComponent>(anomaly!.Value);
            Assert.That(comp.Held, "an anomaly brought from the panel isn't held where it was put.");
            var at = server.System<SharedTransformSystem>().GetWorldPosition(anomaly.Value);
            Assert.That((at - new Vector2(300f, -200f)).Length(), Is.LessThan(1f));
            Assert.That(responses.PanelState(null, false, player).Anomaly, Is.Not.Empty);

            Assert.That(responses.HandlePanel(player, new WGFieldResponseAnomalyMessage(WGFieldResponseAnomalyOrder.Release)).Error, Is.False);
            Assert.That(comp.Held, Is.False);

            Assert.That(responses.HandlePanel(player, new WGFieldResponseAnomalyMessage(WGFieldResponseAnomalyOrder.Dismiss)).Error, Is.False);
            Assert.That(anomalies.Find(map.MapId), Is.Null, "the panel didn't send the anomaly away.");
        });

        await pair.CleanReturnAsync();
    }
}

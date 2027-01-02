using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Progression;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Anomaly;
using Content.Server._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Anomaly;
using Content.Shared.Gravity;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// A shrine takes a ready psion deeper, asks what they are and turns away a wrong answer. Every psion knows the way to the
/// nearest, nobody else is told it is there, it holds up only whoever looks for it, and the anomaly may go by underneath.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPsionicShrineSystem))]
public sealed class WGPsionicShrineTest
{
    private const string Hush = "WGPsionicHush";
    private const string Kinesis = "WGPsionicKinesis";

    [Test]
    public async Task ATrialTakesAPsionDeeperAndThenAsksWhatTheyAre()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var shrines = server.System<WGPsionicShrineSystem>();
        var progression = server.System<WGPsionicProgressionSystem>();
        EntityUid mob = default;
        EntityUid shrine = default;
        NetEntity net = default;

        await server.WaitAssertion(() =>
        {
            // Without it every client is sent everything.
            server.CfgMan.SetCVar(CVars.NetPVS, true);
            shrine = entMan.SpawnAttachedTo(WGPsionicShrineSystem.RelicShrine, map.GridCoords);
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, new Vector2(1.5f, 0.5f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            var comp = entMan.GetComponent<WGPsionicShrineComponent>(shrine);

            Assert.That(shrines.Approach((shrine, comp), mob), Is.False, "a shrine answered someone who is no psion.");
            net = entMan.GetNetEntity(shrine);
        });

        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Sent(), Is.False, "someone who is no psion was sent a shrine."));
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WGPsionicShrineComponent>(shrine);
            var ent = psionics.MakePsion(mob).Value;
            Assert.That(shrines.CallingOf(ent.Comp), Is.EqualTo(WGPsionicShrineSystem.Calling.Nothing));
            Assert.That(shrines.Approach((shrine, comp), mob), Is.False, "a shrine answered a psion with nothing behind them.");

            progression.Grant(ent, 100000f);
            Assert.That(ent.Comp.TrialReady, "enough experience opened no trial.");
            Assert.That(shrines.CallingOf(ent.Comp), Is.EqualTo(WGPsionicShrineSystem.Calling.Trial));
            Assert.That(shrines.Approach((shrine, comp), mob), Is.False, "a shrine answered a psion who wasn't looking for it.");
            Assert.That(server.System<WGPsionicUndertowSystem>().ToggleLook(mob));
        });

        // The light on their radar, then the hand they lay on it with their eyes shut.
        await pair.RunTicksSync(pair.SecondsToTicks(5f));
        await client.WaitAssertion(() =>
        {
            Assert.That(Sent(), "a psion was never sent the shrine beside them.");
            var map = client.EntMan.GetComponent<TransformComponent>(client.AttachedEntity!.Value).MapUid!.Value;
            Assert.That(client.System<WGPsionicLanternSystem>().TryGetLight(map, out var light, out _), "somebody with Sense on has no light to steer by.");
            Assert.That((light - client.System<SharedTransformSystem>().GetWorldPosition(client.EntMan.GetEntity(net))).Length(), Is.LessThan(0.1f), "the light is not where the shrine is.");
            client.EntMan.EntityNetManager!.SendSystemNetworkMessage(new WGPsionicShrineTouchEvent(net));
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(Windows<WGPsionicRelicWindow>(client), Is.EqualTo(1), "the relic never opened on the client.");
        });

        await server.WaitAssertion(() =>
        {
            var psion = entMan.GetComponent<WGPsionComponent>(mob);
            Assert.That(shrines.Approach((shrine, entMan.GetComponent<WGPsionicShrineComponent>(shrine)), mob), Is.False, "a second trial opened over the first.");
            shrines.Passed(mob, shrine);
            Assert.That(psion.Rank, Is.EqualTo(1), "passing the trial took the psion no deeper.");
            Assert.That(psion.TrialReady, Is.False);
            Assert.That(psion.Experience, Is.EqualTo(0f));
            Assert.That(psion.PrimaryDepth, Is.EqualTo(0), "a discipline nobody chose has depth.");
            Assert.That(shrines.CallingOf(psion), Is.EqualTo(WGPsionicShrineSystem.Calling.Primary));
        });

        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(Windows<WGPsionicRelicWindow>(client), Is.EqualTo(0), "the relic stayed open after it was passed.");
            Assert.That(Windows<WGPsionicChoiceWindow>(client), Is.EqualTo(1), "the choice of a discipline never opened.");
        });

        await server.WaitAssertion(() =>
        {
            var psion = entMan.GetComponent<WGPsionComponent>(mob);
            Assert.That(shrines.Chosen(mob, Kinesis, true), Is.False, "a second discipline was taken before the first.");
            Assert.That(shrines.Chosen(mob, "WGPsionicNothing", false), Is.False);
            Assert.That(shrines.Chosen(mob, Hush, false), "the choice was refused.");
            Assert.That(psion.Primary?.Id, Is.EqualTo(Hush));
            Assert.That(psion.PrimaryDepth, Is.EqualTo(1));
            Assert.That(psionics.Capacity(psion), Is.EqualTo(2));
            Assert.That(shrines.Chosen(mob, Kinesis, false), Is.False, "a discipline was chosen twice.");
            Assert.That(shrines.CallingOf(psion), Is.EqualTo(WGPsionicShrineSystem.Calling.Nothing));

            // Two more ranks: the third has room for a second discipline, which can't be the first again.
            shrines.RankUp((mob, psion));
            shrines.RankUp((mob, psion));
            Assert.That(psion.Rank, Is.EqualTo(3));
            Assert.That(shrines.CallingOf(psion), Is.EqualTo(WGPsionicShrineSystem.Calling.Secondary));
            Assert.That(shrines.Chosen(mob, Hush, true), Is.False, "one discipline was taken twice.");
            Assert.That(shrines.Chosen(mob, Kinesis, true));
            Assert.That(psion.Secondary?.Id, Is.EqualTo(Kinesis));
            Assert.That(psion.SecondaryDepth, Is.EqualTo(1));

            entMan.DeleteEntity(shrine);
        });

        await pair.CleanReturnAsync();

        bool Sent() => client.EntMan.TryGetEntity(net, out _);
    }

    [Test]
    public async Task TheWaterHoldsOnlyWhoeverIsLookingForIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var undertow = server.System<WGPsionicUndertowSystem>();
        var gravity = server.System<SharedGravitySystem>();
        EntityUid looking = default;
        EntityUid other = default;
        await server.WaitAssertion(() =>
        {
            entMan.Spawn(WGPsionicShrineSystem.RelicShrine, new MapCoordinates(new Vector2(700f, 700f), map.MapId));
            looking = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(702.5f, 700f), map.MapId));
            other = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(697.5f, 700f), map.MapId));
            psionics.MakePsion(looking);
            psionics.MakePsion(other);
            Assert.That(undertow.ToggleLook(looking));
        });

        await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(gravity.IsWeightless(looking), Is.False, "the water let somebody through who can see it.");
            Assert.That(gravity.IsWeightless(other), "the water held somebody who can't see it.");
            Assert.That(undertow.ToggleLook(looking));
        });

        await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(gravity.IsWeightless(looking), "the water still held somebody who had stopped looking.");
            Assert.That(entMan.HasComponent<WGPsionicAfloatComponent>(looking), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AWrongAnswerTurnsAPsionAwayAndEveryPsionKnowsTheWay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var shrines = server.System<WGPsionicShrineSystem>();
        var xforms = server.System<SharedTransformSystem>();
        EntityUid mob = default;
        EntityUid idle = default;
        EntityUid near = default;
        EntityUid far = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(600f, 600f), map.MapId));
            near = entMan.Spawn(WGPsionicShrineSystem.PhantomShrine, new MapCoordinates(new Vector2(602f, 600f), map.MapId));
            far = entMan.Spawn(WGPsionicShrineSystem.RelicShrine, new MapCoordinates(new Vector2(600f, 1400f), map.MapId));
            idle = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(600f, 610f), map.MapId));
            psionics.MakePsion(idle);
            var ent = psionics.MakePsion(mob).Value;
            Assert.That(ent.Comp.Pulled, Is.False);

            server.System<WGPsionicProgressionSystem>().Grant(ent, 100000f);
            Assert.That(shrines.InReach(mob, near));
            Assert.That(shrines.InReach(mob, far), Is.False);

            shrines.Failed(mob, near);
            var comp = entMan.GetComponent<WGPsionicShrineComponent>(near);
            Assert.That(comp.TurnedAway.TryGetValue(mob, out var until) && until > server.Timing.CurTime, "a wrong answer cost nothing.");
            Assert.That(ent.Comp.TrialReady, "a wrong answer took the trial away for good.");
        });

        await pair.RunTicksSync(pair.SecondsToTicks(5f));
        await server.WaitAssertion(() =>
        {
            var psion = entMan.GetComponent<WGPsionComponent>(mob);
            Assert.That(psion.Pulled, "nothing waited at a shrine for a psion with a trial.");
            Assert.That(psion.ShrineAt, Is.EqualTo(xforms.GetWorldPosition(near)), "a psion was not told of the nearest shrine.");

            var other = entMan.GetComponent<WGPsionComponent>(idle);
            Assert.That(other.Pulled, Is.False, "something waited at a shrine for a psion with nothing behind them.");
            Assert.That(other.ShrineAt, Is.EqualTo(xforms.GetWorldPosition(near)), "a psion with nothing waiting was not told the way.");
            entMan.DeleteEntity(near);
        });

        await pair.RunTicksSync(pair.SecondsToTicks(5f));
        await server.WaitAssertion(() =>
        {
            var psion = entMan.GetComponent<WGPsionComponent>(mob);
            Assert.That(psion.Pulled);
            Assert.That(psion.ShrineAt, Is.EqualTo(xforms.GetWorldPosition(far)), "the way did not lead on to the next shrine.");
            entMan.DeleteEntity(far);
        });

        await pair.RunTicksSync(pair.SecondsToTicks(5f));
        await server.WaitAssertion(() =>
        {
            var psion = entMan.GetComponent<WGPsionComponent>(mob);
            Assert.That(psion.Pulled, Is.False, "the pull outlasted the last shrine.");
            Assert.That(psion.ShrineAt, Is.Null, "the way led to a shrine that is gone.");
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(idle);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheAnomalyGoesByUnderneathForSomebodyWhoIsLooking()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var undertow = server.System<WGPsionicUndertowSystem>();
        var anomalies = server.System<WGFieldAnomalySystem>();
        EntityUid mob = default;
        EntityUid anomaly = default;
        var auto = false;

        await server.WaitAssertion(() =>
        {
            auto = server.CfgMan.GetCVar(WGFieldAnomalyCVars.Auto);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, false);
            server.CfgMan.SetCVar(WGPsionicsCVars.ShrineAnomalyChance, 0f);
            entMan.Spawn(WGPsionicShrineSystem.RelicShrine, new MapCoordinates(new Vector2(900f, 900f), map.MapId));
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(902.5f, 900f), map.MapId));
            psionics.MakePsion(mob);
            anomaly = anomalies.Summon(new MapCoordinates(new Vector2(3000f, 3000f), map.MapId));
            Assert.That(undertow.ToggleLook(mob));
        });

        await pair.RunTicksSync(pair.SecondsToTicks(17f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGFieldAnomalyComponent>(anomaly).Passing, Is.False, "the anomaly came with no chance of it.");

            // They leave, and another comes, with every chance of it.
            entMan.DeleteEntity(mob);
            server.CfgMan.SetCVar(WGPsionicsCVars.ShrineAnomalyChance, 1f);
            mob = entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(902.5f, 900f), map.MapId));
            psionics.MakePsion(mob);
        });

        await pair.RunTicksSync(pair.SecondsToTicks(17f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGFieldAnomalyComponent>(anomaly).Passing, Is.False, "the anomaly came for somebody who wasn't looking.");
            Assert.That(undertow.ToggleLook(mob));
        });

        await pair.RunTicksSync(pair.SecondsToTicks(17f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGFieldAnomalyComponent>(anomaly).Passing, "the anomaly never came.");
            entMan.DeleteEntity(mob);
            anomalies.Dismiss(map.MapId);
            server.CfgMan.SetCVar(WGPsionicsCVars.ShrineAnomalyChance, WGPsionicsCVars.ShrineAnomalyChance.DefaultValue);
            server.CfgMan.SetCVar(WGFieldAnomalyCVars.Auto, auto);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShrinesAreSetAdriftClearOfEverything()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var shrines = server.System<WGPsionicShrineSystem>();
        var xforms = server.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            var centre = new MapCoordinates(new Vector2(5000f, 5000f), map.MapId);
            Assert.That(shrines.Seed(centre, 3), Is.EqualTo(3), "three shrines found no room in empty space.");

            var found = new List<(EntityUid Shrine, WGPsionicTrial Trial)>();
            var query = entMan.EntityQueryEnumerator<WGPsionicShrineComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.MapID == map.MapId)
                    found.Add((uid, comp.Trial));
            }

            Assert.That(found, Has.Count.EqualTo(3));
            Assert.That(found.Select(f => f.Trial).Distinct().Count(), Is.EqualTo(2), "only one kind of trial was set adrift.");
            foreach (var (shrine, _) in found)
            {
                var xform = entMan.GetComponent<TransformComponent>(shrine);
                Assert.That(xform.GridUid, Is.Null, "a shrine stands on something a ship could find.");
                Assert.That(entMan.GetComponent<VisibilityComponent>(shrine).Layer, Is.EqualTo((ushort) WGPsionics.UndertowLayer), "a shrine is there for everyone.");
                var away = (xforms.GetWorldPosition(shrine) - centre.Position).Length();
                Assert.That(away, Is.InRange(899f, 2601f), "a shrine drifted outside its band.");
                entMan.DeleteEntity(shrine);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static int Windows<T>(Robust.UnitTesting.RobustIntegrationTest.ClientIntegrationInstance client) where T : Control
    {
        return client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<T>().Count();
    }
}

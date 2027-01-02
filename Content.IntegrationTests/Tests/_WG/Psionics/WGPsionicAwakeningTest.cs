#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Awakening;
using Content.Client._WG.Psionics.Mind;
using Content.Client._WG.Warmth;
using Content.Client.UserInterface.Screens;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.SideServer;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>An Esper is asked who they are once, picks a path behind closed eyes, and can let it go again for a price.</summary>
[TestFixture]
[TestOf(typeof(WGAwakeningSystem))]
public sealed class WGPsionicAwakeningTest
{
    private const string Hush = "WGPsionicHush";
    private const string Kinesis = "WGPsionicKinesis";

    /// <summary>The lines the scene and its plain window ask for by name.</summary>
    private static readonly string[] Lines =
    [
        "room", "close", "fall-1", "fall-2", "fall-3", "sky", "sky-unasked", "sky-again", "sky-second", "leaning", "yours", "choose", "star-plain",
        "sure", "sure-plain", "sure-yes", "sure-no", "done", "done-second", "done-power", "open", "back", "own", "own-choose", "own-back", "release", "release-plain",
        "release-yes", "release-no", "kept", "released", "released-later", "price-rank", "price-growth", "price-handler", "hurt", "hurt-plain",
        "chat-first", "chat-second", "chat-released", "window", "window-question", "window-pick", "window-close",
    ];

    [Test]
    public async Task EveryQuestionPathAndStarHasItsWords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var client = pair.Client;
        var words = client.ResolveDependency<ILocalizationManager>();
        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var line in Lines)
                {
                    Written($"wg-awakening-{line}");
                }

                foreach (var question in client.ProtoMan.EnumeratePrototypes<WGPsionicQuestionPrototype>())
                {
                    Written(question.Question);
                    Assert.That(question.Answers, Has.Count.InRange(2, WGPsionicQuestionPrototype.MostAnswers), question.ID);
                    question.Answers.ForEach(answer => Written(answer.Text));
                }

                foreach (var discipline in client.ProtoMan.EnumeratePrototypes<WGPsionicDisciplinePrototype>())
                {
                    var path = WGAwakeningSky.IndexOf(discipline.ID);
                    Assert.That(path, Is.Not.Negative, $"{discipline.ID} has no constellation.");
                    Written(WGAwakeningSky.Key(path));
                    Written($"{WGAwakeningSky.Key(path)}-about");
                    foreach (var star in WGAwakeningSky.Stars[path])
                    {
                        var power = client.ProtoMan.Index(star.Power);
                        Assert.That(power.Discipline?.Id, Is.EqualTo(discipline.ID), star.Power.Id);
                        Assert.That(power.Depth, Is.EqualTo(star.Depth), star.Power.Id);
                        Written($"wg-awakening-star-{star.Power}");
                        Written($"wg-awakening-star-{star.Power}-plain");
                        if (!power.ShipScale || power.SafeVariant is not { } safe)
                            continue;

                        Written($"wg-awakening-star-{safe}");
                        Written($"wg-awakening-star-{safe}-plain");
                    }
                }
            });
        });
        await pair.CleanReturnAsync();
        return;

        void Written(string key) => Assert.That(words.HasString(key), $"{key} is missing from awakening.ftl.");
    }

    [Test]
    public async Task NoPathIsOutOfReachOfTheQuestions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var questions = WGPsionicAwakening.Questions(server.ProtoMan);
            var ways = questions.Aggregate(1, (all, question) => all * question.Answers.Count);
            var found = new Dictionary<string, int>();
            for (var way = 0; way < ways; way++)
            {
                var answers = new List<int>();
                var left = way;
                foreach (var question in questions)
                {
                    answers.Add(left % question.Answers.Count);
                    left /= question.Answers.Count;
                }

                Assert.That(WGPsionicAwakening.Complete(questions, answers));
                var leaning = WGPsionicAwakening.Leaning(questions, answers)!;
                found[leaning] = found.GetValueOrDefault(leaning) + 1;
            }

            // An even share is a seventh. Whoever changes the answers has some room to play with.
            foreach (var discipline in server.ProtoMan.EnumeratePrototypes<WGPsionicDisciplinePrototype>())
            {
                Assert.That(found.GetValueOrDefault(discipline.ID) / (float) ways, Is.InRange(0.08f, 0.3f),
                    $"{discipline.ID} is suggested too rarely or too often.");
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnswersAreGivenOnceAndTheirPathGrowsALittleFaster()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var shrines = server.System<WGPsionicShrineSystem>();
        var progression = server.System<WGPsionicProgressionSystem>();
        await server.WaitAssertion(() =>
        {
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var ent = server.System<WGPsionicsSystem>().MakePsion(mob, 1)!.Value;
            var questions = WGPsionicAwakening.Questions(server.ProtoMan);
            var towards = questions.Select(question => Math.Max(0, question.Answers.FindIndex(answer => answer.Leans == Kinesis))).ToList();
            var place = new WGPsionicPathPlace();

            Assert.That(shrines.Paths(mob, place, false).Ask);
            Assert.That(shrines.Answered(mob, towards.Take(2).ToList()), Is.False, "half the answers were enough.");
            Assert.That(shrines.Answered(mob, questions.Select(_ => 99).ToList()), Is.False, "answers nobody offered were taken.");
            Assert.That(shrines.Answered(mob, towards));
            Assert.That(ent.Comp.Affinity?.Id, Is.EqualTo(Kinesis));
            Assert.That(shrines.Answered(mob, questions.Select(_ => 0).ToList()), Is.False, "a character was asked twice.");
            var paths = shrines.Paths(mob, place, false);
            Assert.That(paths.Ask, Is.False);
            Assert.That(paths.Leaning, Is.EqualTo(Kinesis));
            Assert.That(paths.Disciplines, Has.Count.EqualTo(WGAwakeningSky.Order.Length));

            // Their own way costs nothing, and is worth nothing more.
            Assert.That(progression.Quickening(ent.Comp), Is.EqualTo(1f));
            Assert.That(shrines.Chosen(mob, Hush, false));
            Assert.That(progression.Quickening(ent.Comp), Is.EqualTo(1f));
            progression.Careful(ent, 1);
            var plain = ent.Comp.Experience;
            Assert.That(shrines.Release(mob, Hush, place));
            Assert.That(ent.Comp.Affinity?.Id, Is.EqualTo(Kinesis), "letting go of a path forgot what they answered.");
            Assert.That(shrines.Chosen(mob, Kinesis, false));
            progression.Careful(ent, 1);
            Assert.That(ent.Comp.Experience, Is.EqualTo(plain * 1.1f).Within(0.01f), "the suggested path grows no faster.");
            server.EntMan.DeleteEntity(mob);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LettingGoAloneCostsARankButNeverTheFirst()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var shrines = server.System<WGPsionicShrineSystem>();
        var progression = server.System<WGPsionicProgressionSystem>();
        await server.WaitAssertion(() =>
        {
            var shrine = em.SpawnAttachedTo(WGPsionicShrineSystem.RelicShrine, map.GridCoords);
            var mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.Grid, new Vector2(1.5f, 0.5f)));
            var place = new WGPsionicPathPlace(shrine);
            var ent = psionics.MakePsion(mob, 4, Hush, Kinesis)!.Value;
            ent.Comp.Colour = Color.FromHex("#ff8800");
            progression.Grant(ent, 100000f);
            Assert.That(ent.Comp.TrialReady);
            Assert.That(shrines.Paths(mob, place, true).Disciplines, Is.EquivalentTo(new[] { Hush, Kinesis }));
            Assert.That(shrines.Paths(mob, place, true).Price, Is.EqualTo(WGPsionicPathPrice.Rank));
            Assert.That(shrines.Release(mob, "WGPsionicEcho", place), Is.False, "a path they never had was let go.");

            Assert.That(shrines.Release(mob, Hush, place));
            Assert.Multiple(() =>
            {
                Assert.That(ent.Comp.Rank, Is.EqualTo(3));
                Assert.That(ent.Comp.Experience, Is.Zero);
                Assert.That(ent.Comp.TrialReady, Is.False, "the rank could be won straight back.");
                Assert.That(ent.Comp.Primary, Is.Null);
                Assert.That(ent.Comp.PrimaryDepth, Is.Zero);
                Assert.That(ent.Comp.Secondary?.Id, Is.EqualTo(Kinesis), "the other path went with it.");
                Assert.That(ent.Comp.Colour, Is.EqualTo(Color.FromHex("#ff8800")));
                Assert.That(shrines.CallingOf(ent.Comp), Is.EqualTo(WGPsionicShrineSystem.Calling.Primary));
                Assert.That(shrines.Paths(mob, place, false).Disciplines, Does.Not.Contain(Kinesis));
            });

            // The second path goes when there is no rank left for one, and waits for the rank to come back.
            Assert.That(shrines.Chosen(mob, "WGPsionicEcho", false));
            Assert.That(shrines.Release(mob, Kinesis, place));
            Assert.That(ent.Comp.Rank, Is.EqualTo(2));
            Assert.That(ent.Comp.Primary?.Id, Is.EqualTo("WGPsionicEcho"));
            Assert.That(shrines.CallingOf(ent.Comp), Is.EqualTo(WGPsionicShrineSystem.Calling.Nothing));

            psionics.MakePsion(mob, 1);
            progression.Grant(ent, 10f);
            Assert.That(shrines.Paths(mob, place, true).Price, Is.EqualTo(WGPsionicPathPrice.Growth));
            server.System<SharedTransformSystem>().SetCoordinates(mob, new EntityCoordinates(map.Grid, new Vector2(30f, 0.5f)));
            Assert.That(shrines.Release(mob, "WGPsionicEcho", place), Is.False, "a path was let go far from the shrine.");
            server.System<SharedTransformSystem>().SetCoordinates(mob, new EntityCoordinates(map.Grid, new Vector2(1.5f, 0.5f)));
            Assert.That(shrines.Release(mob, "WGPsionicEcho", place));
            Assert.That(ent.Comp.Rank, Is.EqualTo(1), "the first rank was lost.");
            Assert.That(ent.Comp.Experience, Is.Zero);
            em.DeleteEntity(mob);
            em.DeleteEntity(shrine);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHandlerAtTheMonitorKeepsTheRank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, DummyTicker = false });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var shrines = server.System<WGPsionicShrineSystem>();
        var chambers = server.System<WGMeditationChamberSystem>();
        var second = (int) server.Timing.TickRate;
        EntityUid mob = default, handler = default, bed = default, monitor = default;
        await server.WaitAssertion(() =>
        {
            for (var x = -3; x <= 14; x++)
            {
                server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            bed = em.SpawnAttachedTo("WGMeditationChamber", At(0f));
            monitor = em.SpawnAttachedTo("WGEsperPatientMonitor", At(1f));
            server.System<PowerReceiverSystem>().SetNeedsPower(bed, false);
            server.System<PowerReceiverSystem>().SetNeedsPower(monitor, false);
            mob = em.SpawnAttachedTo("MobHuman", At(0f));
            handler = em.SpawnAttachedTo("MobHuman", At(2f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            server.System<WGPsionicsSystem>().MakePsion(mob, 4, Hush, Kinesis);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(mob, null, bed));
        });
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() =>
        {
            Assert.That(shrines.OfferGuided(mob, handler), Is.False, "they were talked through it with the canopy up.");
            Assert.That(chambers.SetCanopy((bed, em.GetComponent<WGMeditationChamberComponent>(bed)), true, null));
        });
        await pair.RunTicksSync(second);
        var awakening = pair.Client.System<WGAwakeningSystem>();
        await server.WaitPost(() => em.EventBus.RaiseLocalEvent(monitor, new WGPatientGuideMessage { Actor = handler }));
        await pair.RunTicksSync(20);
        await pair.Client.WaitAssertion(() => Assert.That(awakening.Scene, Is.Null, "somebody without ASF access talked them through it."));
        await server.WaitAssertion(() =>
        {
            var card = em.SpawnAttachedTo("WGAsfFieldResearcherIDCard", At(2f));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(handler, card));
            WGPsionicSideServerTest.SetRole(server, WGSideRole.Side);
            try
            {
                em.EventBus.RaiseLocalEvent(monitor, new WGPatientGuideMessage { Actor = handler });
                Assert.That(em.GetComponent<WGPatientMonitorComponent>(monitor).NextGuide, Is.EqualTo(TimeSpan.Zero), "a side server let them choose what it can't keep.");
            }
            finally
            {
                WGPsionicSideServerTest.SetRole(server, WGSideRole.Off);
            }

            em.EventBus.RaiseLocalEvent(monitor, new WGPatientGuideMessage { Actor = handler });
        });
        await pair.RunTicksSync(20);

        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(awakening.Scene, Is.Not.Null, "the patient saw nothing.");
            Assert.That(awakening.Scene!.Given.Price, Is.EqualTo(WGPsionicPathPrice.Guided));
            Assert.That(awakening.Scene.Given.Step, Is.EqualTo(WGPsionicPathStep.Own));
        });

        await server.WaitAssertion(() =>
        {
            var place = new WGPsionicPathPlace(Handler: handler);
            var psion = em.GetComponent<WGPsionComponent>(mob);
            server.System<SharedTransformSystem>().SetCoordinates(handler, At(12f));
            Assert.That(shrines.Release(mob, Kinesis, place), Is.False, "the Handler had left.");
            server.System<SharedTransformSystem>().SetCoordinates(handler, At(2f));
            Assert.That(shrines.Release(mob, Kinesis, place));
            Assert.That(psion.Rank, Is.EqualTo(4), "it cost a rank with a Handler there.");
            Assert.That(psion.Experience, Is.Zero);
            Assert.That(psion.Secondary, Is.Null);
        });
        await pair.CleanReturnAsync();
        return;

        EntityCoordinates At(float x) => new(map.Grid, 0.5f + x, 0.5f);
    }

    /// <summary>The arrow keys go across the sky as it stands, and Enter opens a constellation.</summary>
    [Test]
    public void TheKeyboardFindsEveryPath()
    {
        var scene = new WGAwakeningScene(new List<WGPsionicQuestionPrototype>());
        scene.Set(new WGPsionicChoiceState { Disciplines = WGAwakeningSky.Order.Select(id => id.Id).ToList() });
        scene.Skip(0);
        Assert.That((scene.Stage, scene.Near, scene.Open), Is.EqualTo((WGAwakeningStage.Sky, -1, -1)));

        scene.Nudge(0, 1);
        Assert.That(scene.Near, Is.EqualTo(WGAwakeningSky.Hush), "the first press starts at the first path.");
        scene.Nudge(0, 1);
        Assert.That(scene.Near, Is.EqualTo(WGAwakeningSky.Stasis));
        scene.Nudge(1, 0);
        Assert.That(scene.Near, Is.EqualTo(WGAwakeningSky.Mend), "Mend stands between them, on the stream.");
        scene.Nudge(1, 0);
        Assert.That(scene.Near, Is.EqualTo(WGAwakeningSky.Kinesis));
        scene.Nudge(1, 0);
        Assert.That(scene.Near, Is.EqualTo(WGAwakeningSky.Kinesis), "there is nothing past the edge.");
        scene.Enter();
        Assert.That(scene.Open, Is.EqualTo(WGAwakeningSky.Kinesis));
        scene.Nudge(1, 0);
        Assert.That(scene.Open, Is.EqualTo(WGAwakeningSky.Fold), "with one open, the arrows go on to the next.");
        scene.Escape();
        Assert.That(scene.Open, Is.EqualTo(-1));
    }

    [Test]
    public async Task TheSceneIsPlayedThroughAndPainEndsIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true, DummyTicker = false });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var shrines = server.System<WGPsionicShrineSystem>();
        var awakening = client.System<WGAwakeningSystem>();
        var mind = client.System<WGPsionicMindSystem>();
        var gauge = client.ResolveDependency<IUserInterfaceManager>().PopupRoot.Children.OfType<WGWarmthHud>().Single();
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = server.EntMan.Spawn("MobHuman", new MapCoordinates(Vector2.Zero, map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
        });
        await pair.RunTicksSync(20);
        await server.WaitPost(() => shrines.Awaken(mob));
        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var scene = awakening.Scene!;
            Assert.That(scene, Is.Not.Null, "the awakening never opened.");
            Assert.That(scene.Stage, Is.EqualTo(WGAwakeningStage.Room));
            Assert.That(scene.Given.Ask);
            scene.Shut();
            Pass(8f);
            Assert.That(scene.Inside);
            Assert.That((mind.Away, gauge.Modulate.A), Is.EqualTo((true, 0f)), "nothing of the room lies over the picture.");
            for (var i = 0; i < WGPsionicAwakening.Questions(client.ProtoMan).Count; i++)
            {
                Assert.That(scene.Stage, Is.EqualTo(WGAwakeningStage.Ask), $"question {i + 1} was never asked.");
                Assert.That(scene.Title?.Key, Is.EqualTo(scene.Asking?.Question.Id));
                scene.Answer(0);
                Pass(1.5f);
            }
        });
        await pair.RunTicksSync(20);

        var leaning = server.EntMan.GetComponent<WGPsionComponent>(mob).Affinity;
        Assert.That(leaning, Is.Not.Null, "the answers never reached the server.");
        await client.WaitAssertion(() =>
        {
            var scene = awakening.Scene!;
            Pass(3f);
            Assert.That(scene.Stage, Is.EqualTo(WGAwakeningStage.Sky));
            Assert.That(WGAwakeningSky.Order[scene.Leaning].Id, Is.EqualTo(leaning!.Value.Id));
            Assert.That(client.ResolveDependency<IUserInterfaceManager>().ActiveScreen, Is.InstanceOf<InGameScreen>());
            for (var i = 0; i < WGAwakeningSky.Order.Length; i++)
            {
                // Every constellation answers to a click on it, and opens alone.
                scene.Point(scene.Frame(i).Middle);
                Assert.That(scene.Near, Is.EqualTo(i));
                scene.Press();
                Pass(1f);
                Assert.That(scene.Open, Is.EqualTo(i));
                Assert.That(awakening.OpenOnEscape());
                Assert.That((scene.Stage, scene.Open), Is.EqualTo((WGAwakeningStage.Sky, -1)), "Escape goes back to all of them.");
                Pass(1f);
            }

            scene.Point(null);
            scene.LookAt(WGAwakeningSky.Fold);
            scene.Go();
            Assert.That(scene.Stage, Is.EqualTo(WGAwakeningStage.Sure));
            Assert.That(awakening.OpenOnEscape());
            Assert.That(scene.Stage, Is.EqualTo(WGAwakeningStage.Sky), "Escape goes one step back.");
            scene.LookAt(WGAwakeningSky.Fold);
            scene.Go();
            scene.Enter();
        });
        await pair.RunTicksSync(20);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<WGPsionComponent>(mob).Primary?.Id, Is.EqualTo("WGPsionicFold"));
        });
        await client.WaitAssertion(() =>
        {
            var scene = awakening.Scene!;
            Pass(5f);
            Assert.That(scene.Stage, Is.EqualTo(WGAwakeningStage.Done));
            scene.Enter();
            Pass(3f);
            Assert.That(awakening.Scene, Is.Null, "the eyes never opened again.");
            Assert.That((mind.Away, gauge.Modulate.A), Is.EqualTo((false, 1f)), "the gauges never came back.");
        });
        await pair.RunTicksSync(20);

        // Once more, and somebody hits them.
        await server.WaitPost(() => shrines.Awaken(mob));
        await pair.RunTicksSync(20);
        await client.WaitAssertion(() =>
        {
            awakening.Scene!.Shut();
            Pass(3f);
            Assert.That(awakening.Scene.Inside);
        });
        await server.WaitPost(() =>
        {
            var blow = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 10);
            server.System<DamageableSystem>().TryChangeDamage(mob, blow, true);
        });
        await pair.RunTicksSync(20);
        await client.WaitAssertion(() =>
        {
            Pass(1f);
            Assert.That(awakening.Scene?.Inside, Is.Not.True, "a blow didn't open their eyes.");
            Pass(6f);
            Assert.That(awakening.Scene, Is.Null);
        });
        await server.WaitAssertion(() =>
        {
            var psion = server.EntMan.GetComponent<WGPsionComponent>(mob);
            Assert.That(psion.Primary, Is.Null);
            Assert.That(psion.Affinity, Is.Null, "half an awakening was counted.");
            Assert.That(shrines.OfferChoice((mob, psion)), "it can't be started again.");
        });
        await pair.CleanReturnAsync();
        return;

        void Pass(float seconds)
        {
            for (var i = 0; i < seconds * 10f; i++)
            {
                awakening.FrameUpdate(0.1f);
            }
        }
    }
}

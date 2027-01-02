#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.NpcNav;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.Chat.Systems;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC;
using Content.Shared.Paper;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Shard's people notice, whom they ask, how the news of a visitor gets about and who comes of it.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralNewsSystem))]
public sealed class CathedralNewsTest
{
    /// <summary>A small world with its timetable drawn and its beadles mustered.</summary>
    internal sealed record Watch(TestPair Pair, EntityUid Ground, WGTimetableComponent Table, WGCathedralGarrisonComponent Garrison, Vector2 Centre)
    {
        public IEntityManager Ent => Pair.Server.EntMan;
        public TimeSpan Now => Pair.Server.ResolveDependency<IGameTiming>().CurTime;
        public WGCathedralNewsSystem News => Ent.System<WGCathedralNewsSystem>();
        public SharedTransformSystem Transform => Ent.System<SharedTransformSystem>();

        /// <summary>From the middle of the church.</summary>
        public Vector2 At(EntityUid uid) => Transform.GetWorldPosition(uid) - Centre;

        public void Put(EntityUid uid, Vector2 at) => Transform.SetCoordinates(uid, new EntityCoordinates(Ground, Centre + at));

        /// <summary>The people of a squad who are on the ground.</summary>
        public List<EntityUid> Men(int squad)
        {
            var first = Table.Table!.LineOf(squad);
            return Enumerable.Range(first, WGCathedralTimetable.SquadSize).Select(line => Table.Bodies[line])
                .Where(body => body is { } uid && Ent.EntityExists(uid) && Ent.GetComponent<TransformComponent>(uid).MapUid == Ground)
                .Select(body => body!.Value).ToList();
        }

        /// <summary>A second at a time until something is so, for at most so long.</summary>
        public async Task<bool> Until(Func<bool> so, int seconds, bool penitent = false)
        {
            for (var second = 0; second < seconds; second++)
            {
                var done = false;
                await Pair.Server.WaitPost(() =>
                {
                    if (!penitent)
                        NoPenitent();
                    done = so();
                });
                if (done)
                    return true;

                await PlanetFixture.RunWorldSeconds(Pair, 1f);
            }

            return false;
        }

        /// <summary>Takes a visitor off the Penitent's Way: whoever stands at a chapel for long is on it, and beadles leave them be.</summary>
        public void NoPenitent()
        {
            foreach (var (uid, _) in Ent.AllEntities<WGPenitentComponent>())
            {
                Ent.RemoveComponent<WGPenitentComponent>(uid);
            }
        }

        /// <summary>Puts somebody out of a squad's sight until it has bodies, then a few tiles from its lantern.</summary>
        public async Task<(EntityUid Viewer, List<EntityUid> Men, int Squad)> MeetSquad()
        {
            var squad = -1;
            var stands = await Until(() =>
            {
                squad = Enumerable.Range(0, Table.Mustered).Where(Stands).Cast<int?>().FirstOrDefault() ?? -1;
                return squad >= 0;
            }, 150);
            Assert.That(stands, Is.True, "No squad ever stands at a door.");
            var line = Table.Table!.Lines[Table.Table.LineOf(squad)];
            var at = line.Where(Now).At;
            var out_ = Vector2.Normalize(new Vector2(-at.Y, at.X));
            var viewer = await PlanetFixture.AttachViewer(Pair, Ground, Centre + at + out_ * 18f);
            Assert.That(await Until(() => Men(squad).Count == WGCathedralTimetable.SquadSize, 25), Is.True, "The squad never came.");
            var men = Men(squad);
            // Wherever around him he has a clear view of them, and nothing stands between.
            for (var turn = 0; turn < 8; turn++)
            {
                var beside = At(men[0]) + new Angle(new Angle(out_).Theta + turn * MathF.PI / 4f).ToVec() * 4f;
                await Pair.Server.WaitPost(() => Put(viewer, beside));
                await PlanetFixture.RunWorldSeconds(Pair, 0.2f);
                var sees = false;
                await Pair.Server.WaitPost(() => sees = Ent.System<MobSensesSystem>().CanSeeEntity(men[0], viewer, 8f)
                                                       && Ent.System<SharedInteractionSystem>().InRangeUnobstructed(men[0], viewer, 8f));
                if (sees)
                    break;
            }

            await PlanetFixture.RunWorldSeconds(Pair, 1f);
            return (viewer, men, squad);
        }

        /// <summary>Whether a squad stands somewhere outside the church for the next while.</summary>
        private bool Stands(int squad)
        {
            var line = Table.Table!.Lines[Table.Table.LineOf(squad)];
            return line.Where(Now).At.Length() > 40f && Enumerable.Range(0, 12).All(s => line.Where(Now + TimeSpan.FromSeconds(s)).Doing == WGDoing.Stand);
        }

        /// <summary>What somebody is about, for a test that failed.</summary>
        public string Doing(EntityUid man, EntityUid viewer)
        {
            var judged = new MobJudgeHostileEvent(man, viewer);
            Ent.EventBus.RaiseEvent(EventSource.Local, ref judged);
            var senses = Ent.System<MobSensesSystem>();
            var held = Ent.System<SharedHandsSystem>().EnumerateHeld(man).Select(one => Ent.ToPrettyString(one).Name);
            var plan = Ent.GetComponentOrNull<HTNComponent>(man)?.Plan;
            return $"{Ent.ToPrettyString(man)} at {(At(man) - At(viewer)).Length():0.0} tiles, judges {judged.Verdict}, "
                   + $"in contact {senses.InContact(man)}, holds {string.Join(" and ", held)}, does {plan?.CurrentOperator.GetType().Name}, "
                   + $"makes {News.Suspicion(man, viewer):0} of them (at most {Ent.GetComponentOrNull<WGCathedralVisitorComponent>(viewer)?.Cap}), stands at {At(man)}, steers {Ent.GetComponentOrNull<NPCSteeringComponent>(man)?.Status}, "
                   + $"is {(Ent.HasComponent<ActiveNPCComponent>(man) ? "awake" : "asleep")}{(Ent.GetComponentOrNull<HTNComponent>(man)?.Enabled == false ? " and stopped" : "")}, "
                   + $"is told to {Ent.System<MobCommandSystem>().Kind(man)}{Orders(man)}";
        }

        /// <summary>Where a beadle's post is and where it has been sent, if it is one.</summary>
        private string Orders(EntityUid man)
        {
            if (!Ent.TryGetComponent<WGCrewComponent>(man, out var crew) || !Ent.TryGetComponent<WGSquadMemberComponent>(man, out var member))
                return string.Empty;

            var order = Ent.GetComponentOrNull<WGSquadComponent>(member.Squad);
            return $", post {Place(crew.Post)} reached {crew.PostReached}, sent to {Place(member.MoveOrder)}, squad {order?.Order} {order?.Posture} to {Place(order?.Objective)} arrived {order?.Arrived}";

            Vector2? Place(EntityCoordinates? at) => at is { } place ? Ent.System<SharedTransformSystem>().ToMapCoordinates(place).Position - Centre : null;
        }

        public void Speak(EntityUid who, string text)
        {
            Ent.System<ChatSystem>().TrySendInGameICMessage(who, text, InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        }
    }

    internal static async Task<Watch> Build(TestPair pair, int seed, int radius = CathedralWorldTest.Radius)
    {
        var (_, ground) = await CathedralWorldTest.Build(pair, seed, radius: radius);
        var entMan = pair.Server.EntMan;
        var table = entMan.GetComponent<WGTimetableComponent>(ground);
        // There are fewer until the first people sit in the pews.
        await CathedralTestGround.Done(pair, () => table.Mustered >= 5);
        Assert.That(table.Mustered, Is.GreaterThanOrEqualTo(5), "No beadles were ever mustered.");
        await CathedralTestGround.NewTurn(pair);
        return new Watch(pair, ground, table, entMan.GetComponent<WGCathedralGarrisonComponent>(ground), entMan.GetComponent<WGCathedralLayerComponent>(ground).Centre);
    }

    /// <summary>A squad that notices somebody while the bell rings stands as still as the others, and asks once it is over.</summary>
    [Test]
    public async Task NoticedOnTheStroke()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await Build(pair, 3);
        // Shortly before a bell, or they have walked on by then or noticed somebody already.
        EntityUid viewer = default;
        var men = new List<EntityUid>();
        var squad = -1;
        for (var tries = 0; tries < 6; tries++)
        {
            Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 58 and < 61, 80), Is.True);
            (viewer, men, squad) = await watch.MeetSquad();
            if (WGCathedralBreath.At(watch.Now) is > 58 and < WGCathedralBreath.Stroke)
                break;
        }

        for (var ticks = 0; ticks < 3000 && !WGCathedralBreath.Held(WGCathedralBreath.At(watch.Now)); ticks++)
        {
            await pair.RunTicksSync(1);
        }

        var stood = new List<Vector2>();
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Garrison.Squads[squad].Order, Is.Null, "They have noticed somebody already.");
            men = watch.Men(squad);
            watch.News.Raise(men[0], (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 40f);
            stood = men.Select(watch.At).ToList();
        });
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Garrison.Squads[squad].Order, Is.Not.Null, "They haven't noticed.");
            Assert.That(men.Zip(stood, (man, at) => (watch.At(man) - at).Length()), Has.All.LessThan(0.2f), "They walk while the bell rings.");
            Assert.That(watch.Garrison.Squads[squad].Question, Is.Null, "They speak while the bell rings.");
        });
        Assert.That(await watch.Until(() => watch.Garrison.Squads[squad].Question != null, 10), Is.True, "They never ask.");
        await pair.CleanReturnAsync();
    }

    /// <summary>Giving the kept name satisfies a challenge. Another is asked for again, then attacked. Choir members are never asked.</summary>
    [Test]
    public async Task WhoWalks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await Build(pair, 3);
        var (viewer, men, squad) = await watch.MeetSquad();
        var mine = watch.Garrison.Squads[squad];
        var kept = string.Empty;
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Ent.TryGetComponent(viewer, out WGCathedralVisitorComponent? visitor), Is.True, "Nobody notices that somebody is there.");
            kept = visitor!.Kept;
            Assert.That(kept, Is.Not.Empty);
            Assert.That(mine.Order, Is.Null, "They ask somebody who stands still with nothing in their hands.");
            var hands = watch.Ent.System<SharedHandsSystem>();
            Assert.That(men.Count(man => hands.EnumerateHeld(man).Any(held => watch.Ent.HasComponent<WGBeadleLanternComponent>(held))), Is.EqualTo(1), "One lantern.");
            foreach (var man in men)
            {
                Assert.That(watch.Ent.GetComponent<WGPilgrimComponent>(man).EyesOpen, Is.True);
                var judged = new MobJudgeHostileEvent(man, viewer);
                watch.Ent.EventBus.RaiseEvent(EventSource.Local, ref judged);
                Assert.That(judged.Verdict, Is.EqualTo(MobVerdict.Ignore));
            }

            watch.News.Raise(men[0], (viewer, visitor), 40f);
        });

        Assert.That(await watch.Until(() => mine.Question != null, 25), Is.True, "They never ask.");
        await server.WaitPost(() => watch.Speak(viewer, $"It's {kept.ToUpperInvariant()}, only {kept}!"));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(mine.Question, Is.Null, "The right name isn't heard.");
            Assert.That(men.Select(man => watch.News.Suspicion(man, viewer)), Has.All.LessThan(WGSuspicion.Settled));
            Assert.That(mine.Passed, Does.ContainKey(viewer));
            watch.News.Raise(men[1], (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 45f);
            Assert.That(watch.News.Suspicion(men[1], viewer), Is.LessThan(WGSuspicion.Stranger), "They wonder again about somebody they let by.");
            // As if five minutes had gone by.
            mine.Passed.Clear();
            mine.Asked.Clear();
            watch.News.Raise(men[0], (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 40f);
        });

        // The second time the name is on a piece of paper that is held up.
        Assert.That(await watch.Until(() => mine.Question != null, 25), Is.True, "They don't ask a second time.");
        await server.WaitAssertion(() =>
        {
            var paper = watch.Ent.SpawnAtPosition("Paper", watch.Ent.GetComponent<TransformComponent>(viewer).Coordinates);
            watch.Ent.System<PaperSystem>().SetContent((paper, watch.Ent.GetComponent<PaperComponent>(paper)), $"Passenger: {kept}.");
            Assert.That(watch.Ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, paper, checkActionBlocker: false), Is.True);
        });
        Assert.That(await watch.Until(() => mine.Question == null, 3), Is.True, "They can't read.");
        await server.WaitAssertion(() =>
        {
            Assert.That(mine.Passed, Does.ContainKey(viewer));
            watch.Ent.DeleteEntity(watch.Ent.System<SharedHandsSystem>().GetActiveItem(viewer));
            mine.Passed.Clear();
            mine.Asked.Clear();

            // With a chapel's mark on them they are asked as well, and nothing they say or don't say has them hunted.
            var way = watch.Ent.EnsureComponent<WGPenitentComponent>(viewer);
            watch.Ent.System<WGPenitentSystem>().Mark((viewer, way), WGCathedralChapelKind.Belfry);
            watch.News.Raise(men[0], (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), WGSuspicion.Most);
            Assert.That(watch.News.Suspicion(men[0], viewer), Is.EqualTo(WGSuspicion.PenitentMost), "A penitent is hunted.");
        });
        Assert.That(await watch.Until(() => mine.Question != null, 25, penitent: true), Is.True, "They don't ask a penitent.");
        await server.WaitPost(() => watch.Speak(viewer, "Xyzzyva."));
        var worst = 0f;
        var refused = await watch.Until(() =>
        {
            worst = Math.Max(worst, men.Max(man => watch.News.Suspicion(man, viewer)));
            return mine.Question == null;
        }, 25, penitent: true);
        await server.WaitAssertion(() =>
        {
            Assert.That(refused, Is.True, "They ask a penitent for ever.");
            Assert.That(worst, Is.InRange(WGSuspicion.Stranger, WGSuspicion.PenitentMost));
            Assert.That(mine.Passed, Does.Not.ContainKey(viewer), "Saying nothing is as good as an answer.");
            watch.News.Heard(viewer, WGSuspicion.Scream, WGSuspicion.ScreamReach);
            foreach (var man in men)
            {
                Assert.That(watch.News.Suspicion(man, viewer), Is.LessThanOrEqualTo(WGSuspicion.PenitentMost));
                var judged = new MobJudgeHostileEvent(man, viewer);
                watch.Ent.EventBus.RaiseEvent(EventSource.Local, ref judged);
                Assert.That(judged.Verdict, Is.Not.EqualTo(MobVerdict.Engage), "They strike at a penitent.");
            }

            Assert.That(watch.Ent.GetComponent<DamageableComponent>(viewer).TotalDamage > 0, Is.False, "They have struck a penitent.");
            watch.NoPenitent();
            watch.News.Forgive();
            mine.Asked.Clear();
            watch.News.Raise(men[0], (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 40f);
        });

        // A name that is nobody's, and then no name at all.
        Assert.That(await watch.Until(() => mine.Question != null, 25), Is.True, "They don't ask a third time.");
        await server.WaitPost(() => watch.Speak(viewer, "Xyzzyva."));
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(mine.Question?.Again, Is.True);
            Assert.That(watch.News.Suspicion(men[0], viewer), Is.GreaterThan(WGSuspicion.Stranger));
        });
        Assert.That(await watch.Until(() => watch.News.Suspicion(men[0], viewer) >= WGSuspicion.Hunted, 30), Is.True, "Silence is let pass.");
        var struck = await watch.Until(() => watch.Ent.GetComponent<DamageableComponent>(viewer).TotalDamage > 0, 40);
        await server.WaitAssertion(() => Assert.That(struck, Is.True, $"They hunt somebody and never strike: {string.Join("; ", men.Select(man => watch.Doing(man, viewer)))}."));

        // To one of the Choir they are the best of friends.
        await server.WaitPost(() => watch.Ent.EnsureComponent<WGChoirMemberComponent>(viewer));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Ent.HasComponent<WGCathedralVisitorComponent>(viewer), Is.False);
            foreach (var man in watch.Men(squad))
            {
                var judged = new MobJudgeHostileEvent(man, viewer);
                watch.Ent.EventBus.RaiseEvent(EventSource.Local, ref judged);
                Assert.That(judged.Verdict, Is.EqualTo(MobVerdict.Ignore));
            }

            // One of the Choir who strikes one of theirs is stared at, and nothing worse.
            var (struck, looks) = (men[0], men[1]);
            watch.Put(viewer, watch.At(looks) + new Vector2(0f, 2f));
            watch.Transform.SetWorldRotation(looks, Angle.Zero);
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            watch.Ent.System<DamageableSystem>().TryChangeDamage(struck, new DamageSpecifier(blunt, 5), ignoreResistances: true, origin: viewer);
            Assert.That(Vector2.Dot(watch.Transform.GetWorldRotation(looks).ToWorldVec(), Vector2.UnitY), Is.GreaterThan(0.9f), "Nobody looks round.");
            Assert.That(watch.News.Suspicion(looks, viewer), Is.Zero);
            watch.Put(viewer, -watch.At(viewer));
        });

        // Nobody is left to see them: they are back in their round.
        Assert.That(await watch.Until(() => mine.Order == null, 40), Is.True, "They never go back.");
        await pair.CleanReturnAsync();
    }

    /// <summary>Beadles with long guns take them up against somebody out of reach, and every shot falls in a volley.</summary>
    [Test]
    public async Task TheyFireTogether()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await Build(pair, 3);
        var (viewer, men, squad) = await watch.MeetSquad();
        var guns = new Dictionary<EntityUid, int>();
        var shots = new List<TimeSpan>();
        await server.WaitPost(() =>
        {
            // They have to live until the volley.
            watch.Ent.EnsureComponent<GodmodeComponent>(viewer);
            watch.NoPenitent();
            foreach (var man in men)
                watch.News.Raise(man, (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 100f);
        });
        for (var tick = 0; tick < 1800 && shots.Count < 2; tick++)
        {
            await server.WaitPost(() =>
            {
                var all = watch.Ent.EntityQueryEnumerator<BallisticAmmoProviderComponent, MetaDataComponent>();
                while (all.MoveNext(out var uid, out var rounds, out var meta))
                {
                    if (meta.EntityPrototype?.ID != "WGCathedralLongGun")
                        continue;

                    if (guns.TryGetValue(uid, out var last) && rounds.Count < last)
                        shots.Add(watch.Now);
                    guns[uid] = rounds.Count;
                }
            });
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(guns, Is.Not.Empty, "Nobody carries a long gun.");
            Assert.That(shots, Is.Not.Empty, $"They never fire: {string.Join("; ", men.Select(man => watch.Doing(man, viewer)))}.");
            foreach (var shot in shots)
                Assert.That(shot.TotalSeconds % WGVolley.Every, Is.LessThan(WGVolley.Lasts + 0.1), "They fire out of time.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A pilgrim with enough suspicion runs to tell a squad, which comes. A held one tells nobody. The bell opens every eye.</summary>
    [Test]
    public async Task NewsTravels()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await Build(pair, 5);

        // Somebody comes toward a spot by the road from just out of its sight.
        (int Line, Vector2 Spot)? meeting = null;
        Assert.That(await watch.Until(() => (meeting = Meeting(watch)) != null, 60), Is.True, "Nobody walks toward anywhere.");
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + meeting!.Value.Spot);
        var line = meeting.Value.Line;
        Assert.That(await watch.Until(() => watch.Table.Bodies[line] is { } one && (watch.At(one) - watch.At(viewer)).Length() < 9f, 25), Is.True, "The one who was coming never came.");

        var pilgrim = watch.Table.Bodies[line]!.Value;
        await server.WaitAssertion(() =>
        {
            // They stop humming first, and hum again once it was nothing.
            var visitor = (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer));
            var walks = watch.Ent.GetComponent<WGPilgrimComponent>(pilgrim);
            watch.News.Forgive(viewer);
            watch.News.Raise(pilgrim, visitor, WGSuspicion.Hushes);
            Assert.That(walks.Quiet, Is.True, "They go on humming.");
            Assert.That(walks.EyesOpen, Is.False);
            watch.News.Forgive(viewer);
        });
        Assert.That(await watch.Until(() => !watch.Ent.GetComponent<WGPilgrimComponent>(pilgrim).Quiet, 5), Is.True, "They never hum again.");
        await server.WaitAssertion(() =>
        {
            watch.News.Raise(pilgrim, (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 100f);
            Assert.That(watch.Ent.GetComponent<WGPilgrimComponent>(pilgrim).EyesOpen, Is.True);
            Assert.That(Runners(watch), Has.Count.EqualTo(1), "Nobody runs.");
        });

        // Held, they tell nobody.
        var runner = Runners(watch)[0];
        await server.WaitPost(() =>
        {
            watch.Put(viewer, watch.At(runner) + new Vector2(0.8f, 0f));
            watch.Ent.System<PullingSystem>().TryStartPull(viewer, runner);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(Runners(watch), Is.Empty, "They can't be stopped.");
            Assert.That(watch.Garrison.Squads.All(squad => squad.Errand is not { Told: true }), Is.True);
            watch.Ent.System<PullingSystem>().TryStopPull(runner, watch.Ent.GetComponent<Content.Shared.Movement.Pulling.Components.PullableComponent>(runner));
        });

        // A squad that is told comes to where the visitor was seen, not to where they are.
        var saw = Vector2.Zero;
        await server.WaitPost(() =>
        {
            saw = watch.Transform.GetWorldPosition(viewer);
            watch.Ent.System<WGCathedralGarrisonSystem>().Tell(0, saw);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Garrison.Squads[0].Errand, Is.Not.Null);
            Assert.That((watch.Garrison.Squads[0].Errand!.To - saw).Length(), Is.LessThan(0.1f));

            // The bell.
            var alarm = watch.Ent.System<WGCathedralAlarmSystem>();
            Assert.That(alarm.Door, Is.Not.Null, "The Belfry has no door.");
            Assert.That(alarm.Ring(saw), Is.True);
            Assert.That(watch.Ent.GetComponent<WGCathedralLayerComponent>(watch.Ground).Alarm, Is.True);
            Assert.That(watch.Ent.System<WGTimetableSystem>().CalledIn(watch.Table), Is.True, "Nobody goes home.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            foreach (var body in watch.Table.Bodies)
            {
                if (body is { } uid && watch.Ent.GetComponent<TransformComponent>(uid).MapUid == watch.Ground && watch.Ent.TryGetComponent(uid, out WGPilgrimComponent? pilgrim))
                    Assert.That(pilgrim.EyesOpen, Is.True, $"{watch.Ent.ToPrettyString(uid)} sleeps through the alarm.");
            }

            var alarm = watch.Ent.System<WGCathedralAlarmSystem>();
            alarm.Still();
            Assert.That(alarm.Rung, Is.False);
            Assert.That(watch.Ent.System<WGTimetableSystem>().CalledIn(watch.Table), Is.False, "They stay in.");
            Assert.That(alarm.Ring(saw), Is.False, "It is rung again at once.");
            Assert.That(watch.Ent.GetComponent<WGCathedralLayerComponent>(watch.Ground).Alarm, Is.False);
        });

        // A beadle falls silent like anybody else. Once the visitor has gone there is nobody left to mind, and they hum again.
        var both = new List<EntityUid>();
        var elsewhere = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var visitor = (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer));
            foreach (var proto in new[] { "WGMobPilgrim", "WGMobBeadleBody" })
            {
                var one = watch.Ent.SpawnAttachedTo(proto, new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer) + new Vector2(0f, 3f)));
                both.Add(one);
                watch.News.Raise(one, visitor, WGSuspicion.Stranger);
                Assert.That(watch.Ent.GetComponent<WGPilgrimComponent>(one).Quiet, Is.True, $"{proto} goes on humming.");
            }

            watch.Transform.SetCoordinates(viewer, elsewhere.GridCoords);
        });
        Assert.That(await watch.Until(() => both.All(one => !watch.Ent.GetComponent<WGPilgrimComponent>(one).Quiet), 5), Is.True, "They never hum again.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A squad told of somebody aboard a ship on a road comes and stands beside her. Nobody gets onto her, not even once they are seen on her deck.</summary>
    [Test]
    public async Task TheyStandBesideAShip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await Build(pair, 5);
        var plan = watch.Ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!;
        var houses = plan.Cells.Where(cell => cell.Value is WGCathedralCell.Built or WGCathedralCell.Walk).Select(cell => (Vector2) cell.Key).ToArray();
        var middle = plan.Roads.SelectMany(one => one.Line).First(point => point.Length() < CathedralWorldTest.Radius - 26f && houses.All(house => (house - point).Length() > 16f)
            && plan.Chapels.All(chapel => ((Vector2) chapel.Centre - point).Length() > 34f));

        // A hold with a deck three tiles wide round it.
        var size = new Vector2i(24, 14);
        var ship = await GroundTestKit.Land(pair, watch.Ent.GetComponent<TransformComponent>(watch.Ground).MapID, watch.Centre + middle, 25, size);
        await server.WaitPost(() =>
        {
            foreach (var x in Enumerable.Range(3, size.X - 6))
            foreach (var y in Enumerable.Range(3, size.Y - 6))
            {
                if (x == 3 || y == 3 || x == size.X - 4 || y == size.Y - 4)
                    watch.Ent.SpawnAttachedTo("WallSolid", new EntityCoordinates(ship, new Vector2(x + 0.5f, y + 0.5f)));
            }
        });
        var viewer = await PlanetFixture.AttachViewer(pair, ship, new Vector2(size.X, size.Y) / 2f);
        await server.WaitPost(() =>
        {
            watch.Ent.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            watch.Ent.System<WGCathedralGarrisonSystem>().Tell(0, watch.Centre + middle);
        });
        var squad = watch.Garrison.Squads[0];
        Assert.That(squad.Errand, Is.Not.Null, "Nobody is sent.");

        await Comes(() => squad.Errand?.Stage == WGErrandStage.In, 240, "They never come up to her");
        await server.WaitAssertion(() =>
        {
            Assert.That(watch.Men(0), Has.Count.EqualTo(WGCathedralTimetable.SquadSize), "They didn't all come.");
            foreach (var man in watch.Men(0))
                Assert.That(GroundTestKit.Off(pair, ship, watch.Transform.GetWorldPosition(man)), Is.InRange(0.3f, 14f), $"{watch.Doing(man, viewer)}.");
            watch.Transform.SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(1.5f, 7f)));
        });
        for (var second = 0; second < 40; second++)
            await Comes(() => true, 1, string.Empty);

        // Shut in again, they are looked for and given up.
        await server.WaitPost(() =>
        {
            watch.Transform.SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(size.X, size.Y) / 2f));
            watch.News.Forgive(viewer);
        });
        await Comes(() => squad.Errand == null, 240, "They never go home");
        for (var second = 0; second < 20; second++)
            await Comes(() => true, 1, string.Empty);
        await pair.CleanReturnAsync();

        async Task Comes(Func<bool> so, int seconds, string what)
        {
            var (said, onHer) = (string.Empty, false);
            var done = await watch.Until(() =>
            {
                var aboard = watch.Table.Bodies.Where(body => body is { } uid && watch.Ent.TryGetComponent(uid, out TransformComponent? at) && at.GridUid == ship).ToArray();
                said = string.Join("; ", (aboard.Length > 0 ? aboard.Select(body => body!.Value) : watch.Men(0)).Select(man => watch.Doing(man, viewer)));
                onHer = aboard.Length > 0;
                return onHer || so();
            }, seconds);
            Assert.That(onHer, Is.False, $"Somebody is on her: {said}.");
            Assert.That(done, Is.True, $"{what}: {squad.Errand?.Stage}, {said}.");
            await PlanetFixture.RunWorldSeconds(pair, 1f);
        }
    }

    /// <summary>A beadle has a word with somebody who runs, once, and has one of its own with open eyes shut them. Runners cry where it was.</summary>
    [Test]
    public async Task WhatTheySay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await Build(pair, 5);
        var loc = server.ResolveDependency<ILocalizationManager>();
        var plan = watch.Ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!;
        await server.WaitAssertion(() =>
        {
            foreach (var chapel in plan.Chapels)
            {
                var name = loc.GetString($"wg-cathedral-place-{chapel.Kind.ToString().ToLowerInvariant()}");
                var road = plan.Roads[chapel.Road].Line.First(point => point.Length() > WGCathedralPlanner.RingRadius && plan.Chapels.All(one => (point - one.Centre).Length() > 25f));
                Assert.That(watch.News.CryAt(plan, chapel.Centre), Is.EqualTo(loc.GetString("wg-cathedral-runner-chapel", ("chapel", name))));
                Assert.That(watch.News.CryAt(plan, road), Is.EqualTo(loc.GetString("wg-cathedral-runner-road", ("road", name))));
            }

            Assert.That(watch.News.CryAt(plan, new Vector2(0.5f, -50f)), Is.EqualTo(loc.GetString("wg-cathedral-runner-yard")));
            Assert.That(watch.News.CryAt(plan, new Vector2(0f, 4000f)), Is.Null);
        });

        var (viewer, men, _) = await watch.MeetSquad();
        var (slow, nothing) = (loc.GetString("wg-cathedral-beadle-hurry"), loc.GetString("wg-cathedral-beadle-nothing"));
        var said = new List<(EntityUid Who, string Words)>();
        var beside = Vector2.Zero;
        await server.WaitPost(() =>
        {
            beside = watch.At(viewer) - watch.At(men[0]);
            watch.Ent.System<WGChatStyleObserver>().Spoke = words => said.Add((words.Source, words.Message));
        });

        // Somebody who is dragged along doesn't run, however fast it goes.
        var physics = watch.Ent.System<SharedPhysicsSystem>();
        var gaits = WGConduct.None;
        for (var ticks = 0; ticks < 45; ticks++)
        {
            await server.WaitPost(() =>
            {
                watch.Put(viewer, watch.At(men[0]) + beside);
                physics.SetLinearVelocity(viewer, new Vector2(3f, 0f));
                gaits |= watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer).Conduct;
            });
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() => Assert.That(gaits & (WGConduct.Runs | WGConduct.Walks), Is.EqualTo(WGConduct.None), "Being dragged counts as running."));

        // They run beside him for a dozen seconds, and he never comes to make much of it.
        for (var ticks = 0; ticks < 360; ticks++)
        {
            await server.WaitPost(() =>
            {
                CathedralTestGround.Hold(watch.Ent, viewer, Vector2.UnitX);
                watch.Put(viewer, watch.At(men[0]) + beside);
                physics.SetLinearVelocity(viewer, new Vector2(3f, 0f));
                if (watch.News.Suspicion(men[0], viewer) > 22f)
                    watch.News.Forgive(viewer);
            });
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(said.Count(one => one.Words == slow), Is.EqualTo(1), $"They said {string.Join(" / ", said.Select(one => one.Words))}.");
            Assert.That(men, Does.Contain(said.First(one => one.Words == slow).Who));
        });

        // One of the others has noticed something, and it goes by with him there.
        var pilgrim = EntityUid.Invalid;
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 1 and < 60, 20), Is.True);
        await server.WaitAssertion(() =>
        {
            watch.News.Forgive(viewer);
            // Somebody may have been told so already who went by while they ran.
            said.Clear();
            CathedralTestGround.Hold(watch.Ent, viewer);
            physics.SetLinearVelocity(viewer, Vector2.Zero);
            var at = watch.At(men[0]);
            watch.Put(viewer, at + Vector2.Normalize(beside) * 15f);
            pilgrim = CathedralTestGround.Bring(watch.Ent, watch.Ground, watch.Centre + at + Vector2.Normalize(beside) * 2f, watch.Now);
            watch.Ent.System<WGTimetableSystem>().Stand(pilgrim, watch.Now);
            watch.News.Raise(pilgrim, (viewer, watch.Ent.GetComponent<WGCathedralVisitorComponent>(viewer)), 35f);
            Assert.That(watch.Ent.GetComponent<WGPilgrimComponent>(pilgrim).EyesOpen, Is.True);
        });
        Assert.That(await watch.Until(() => said.Any(one => one.Words == nothing), 5), Is.True, "Nobody tells them that it's nothing.");
        await server.WaitAssertion(() => Assert.That(watch.News.Suspicion(pilgrim, viewer), Is.LessThan(WGSuspicion.Settled)));
        Assert.That(await watch.Until(() => !watch.Ent.GetComponent<WGPilgrimComponent>(pilgrim).EyesOpen, 5), Is.True, "They go on staring.");
        await server.WaitPost(() => watch.Ent.System<WGChatStyleObserver>().Spoke = null);
        await pair.CleanReturnAsync();
    }

    /// <summary>Squads that are sent to a noise come out of nobody's sight, stand short of it until the bell, and go in together as it ends.</summary>
    [Test]
    public async Task TheyComeInOnTheBell()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await Build(pair, 7);
        var road = Vector2.Zero;
        await server.WaitPost(() =>
        {
            // By a road, with no squad anywhere near.
            var table = watch.Table.Table!;
            var squads = Enumerable.Range(0, watch.Table.Mustered).Select(squad => table.Lines[table.LineOf(squad)].Where(watch.Now).At).ToList();
            road = table.Lines.Take(table.Beadles).SelectMany(line => line.Way).Select(point => point.At)
                .Where(at => at.Length() is > 62f and < CathedralWorldTest.Radius - 20f)
                .MaxBy(at => Math.Min(45f, squads.Min(squad => (squad - at).Length())));
        });
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + road);
        await PlanetFixture.RunWorldSeconds(pair, 1f);

        var nearest = float.MaxValue;
        var stood = new HashSet<int>();
        var went = new Dictionary<int, TimeSpan>();
        var noisy = true;
        for (var second = 0; second < 170 && (stood.Count == 0 || !stood.IsSubsetOf(went.Keys)); second++)
        {
            await server.WaitPost(() =>
            {
                // The fight goes on until somebody is there to end it.
                if (noisy && second % 4 == 0)
                    watch.Ent.System<WGCathedralGarrisonSystem>().Noise(viewer, 12f);
                foreach (var squad in watch.Garrison.Squads)
                {
                    if (squad.Errand is not { } errand)
                        continue;

                    // One that was next to it already stays where it is.
                    if (errand.Stage == WGErrandStage.Stand && (errand.From - errand.To).Length() > 14f && stood.Add(squad.Index))
                        nearest = Math.Min(nearest, watch.Men(squad.Index).Min(man => (watch.At(man) - watch.At(viewer)).Length()));
                    if (errand.Stage == WGErrandStage.In)
                        went.TryAdd(squad.Index, watch.Now);
                    noisy &= errand.Stage == WGErrandStage.March;
                }
            });
            await PlanetFixture.RunWorldSeconds(pair, 1f);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(stood, Is.Not.Empty, $"Nobody comes. {string.Join(", ", watch.Garrison.Squads.Select(squad => $"{squad.Index}: {squad.Errand?.Stage} due {squad.Errand?.Due - watch.Now}"))}");
            Assert.That(nearest, Is.GreaterThan(7f), "They don't stop short.");
            Assert.That(went, Is.Not.Empty, "They never go in.");
            foreach (var at in went.Values)
                Assert.That(WGCathedralBreath.At(at), Is.LessThan(3.0).Or.GreaterThan(71.5), "They go in out of time.");
        });
        await pair.CleanReturnAsync();
    }

    private static List<EntityUid> Runners(Watch watch)
    {
        var found = new List<EntityUid>();
        var runners = watch.Ent.EntityQueryEnumerator<WGRunnerComponent>();
        while (runners.MoveNext(out var uid, out var runner))
        {
            if (runner.LifeStage <= ComponentLifeStage.Running)
                found.Add(uid);
        }

        return found;
    }

    private static (int, Vector2)? Meeting(Watch watch)
    {
        var garrison = watch.Ent.System<WGCathedralGarrisonSystem>();
        for (var line = 0; line < watch.Table.Table!.Beadles; line++)
        {
            var walk = watch.Table.Table.Lines[line];
            var here = walk.Where(watch.Now).At;
            for (var s = 7; s < 14; s++)
            {
                var place = walk.Where(watch.Now + TimeSpan.FromSeconds(s));
                if (place.Doing == WGDoing.Walk && CathedralTestGround.IsComing(here - place.At)
                    && place.At.Length() is > 58f and < CathedralWorldTest.Radius - 15f
                    // With beadles beside them there is nobody they have to run to.
                    && watch.Garrison.Squads.All(squad => garrison.Where(squad.Index) is not { } there || (there - watch.Centre - place.At).Length() > 20f)
                    && Enumerable.Range(0, s).All(i => walk.Where(watch.Now + TimeSpan.FromSeconds(i)).Doing == WGDoing.Walk))
                    return (line, place.At);
            }
        }

        return null;
    }
}

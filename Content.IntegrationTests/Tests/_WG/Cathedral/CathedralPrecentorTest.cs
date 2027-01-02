#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The fight in the nave: one hand a stroke, for blows while somebody looks or for a hum, and two ways to end it.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralPrecentorSystem))]
public sealed class CathedralPrecentorTest
{
    private sealed record Nave(TestPair Pair, EntityUid Ground, EntityUid Viewer, WGCathedralNaveComponent Comp, WGCathedralLayerComponent Layer)
    {
        public IEntityManager Ent => Pair.Server.EntMan;
        public System.TimeSpan Now => Pair.Server.ResolveDependency<IGameTiming>().CurTime;
        public WGPrecentorComponent Precentor => Ent.GetComponent<WGPrecentorComponent>(Comp.Precentor!.Value);

        /// <summary>Runs until so many seconds into the breath, or into a third of one.</summary>
        public async Task Until(double into, double of = WGCathedralBreath.Length)
        {
            var wait = 0.0;
            await Pair.Server.WaitPost(() => wait = (into - WGCathedralBreath.At(Now) % of + of) % of);
            await PlanetFixture.RunWorldSeconds(Pair, (float) wait);
        }

        public void Hit(float amount, EntityUid? by = null)
        {
            var blunt = Pair.Server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            Ent.System<DamageableSystem>().TryChangeDamage(Comp.Precentor!.Value, new DamageSpecifier(blunt, amount), ignoreResistances: true, origin: by);
        }

        /// <summary>Stands the visitor somewhere, with their face to it.</summary>
        public void Put(Vector2 at)
        {
            var transform = Ent.System<SharedTransformSystem>();
            transform.SetCoordinates(Viewer, new EntityCoordinates(Ground, Layer.Centre + at));
            transform.SetLocalRotation(Viewer, (transform.GetWorldPosition(Comp.Precentor!.Value) - transform.GetWorldPosition(Viewer)).ToWorldAngle());
        }

        public List<EntityUid> Up()
        {
            var up = new List<EntityUid>();
            var all = Ent.EntityQueryEnumerator<WGRisenComponent>();
            while (all.MoveNext(out var uid, out var risen))
            {
                if (risen.LifeStage <= ComponentLifeStage.Running && !Ent.IsQueuedForDeletion(uid))
                    up.Add(uid);
            }

            return up;
        }

        /// <summary>The beadles who are in the nave, alive.</summary>
        public List<EntityUid> Beadles()
        {
            var table = Ent.GetComponent<WGTimetableComponent>(Ground);
            var transform = Ent.System<SharedTransformSystem>();
            return table.Bodies.Skip(table.Table!.LineOf(0)).Take(table.Mustered * WGCathedralTimetable.SquadSize)
                .Where(body => body is { } uid && Ent.EntityExists(uid) && Ent.System<MobStateSystem>().IsAlive(uid)
                               && Ent.GetComponent<TransformComponent>(uid).MapUid == Ground && WGCathedralNave.Contains(transform.GetWorldPosition(uid) - Layer.Centre))
                .Select(body => body!.Value).ToList();
        }

        /// <summary>A second at a time until something is so, for at most so long.</summary>
        public async Task<bool> Wait(System.Func<bool> so, int seconds)
        {
            for (var second = 0; second < seconds; second++)
            {
                var done = false;
                await Pair.Server.WaitPost(() => done = so());
                if (done)
                    return true;

                await PlanetFixture.RunWorldSeconds(Pair, 1f);
            }

            return false;
        }

        /// <summary>A second at a time until something is so, for as long as the world's bell hasn't struck. Ways are found in real time, so a busy runner needs more of it.</summary>
        public async Task<bool> BeforeTheBell(System.Func<bool> so)
        {
            var left = 0;
            await Pair.Server.WaitPost(() => left = (int) (WGCathedralBreath.Stroke - WGCathedralBreath.At(Now)) - 1);
            return await Wait(so, left);
        }

        /// <summary>Runs until the tune is the visitor's, is for a while yet, and they haven't come in with it.</summary>
        public async Task Turn()
        {
            var wait = 0.0;
            await Pair.Server.WaitPost(() =>
            {
                var part = Ent.GetComponent<WGCathedralPlaceComponent>(Viewer).Part!.Value;
                var (from, to) = WGCathedralBreath.NextTurn(part, Now);
                var hummed = from <= Now && Ent.GetComponent<WGCathedralVisitorComponent>(Viewer).Hummed == WGCathedralBreath.Count(Now);
                if (hummed || (to - Now).TotalSeconds < 5)
                    from = WGCathedralBreath.NextTurn(part, to).From;
                wait = System.Math.Max(0, (from - Now).TotalSeconds) + 1.5;
            });
            await PlanetFixture.RunWorldSeconds(Pair, (float) wait);
        }

        /// <summary>The visitor hums with their button for it.</summary>
        public void Hum()
        {
            var actions = Ent.System<SharedActionsSystem>();
            var (uid, action) = actions.GetActions(Viewer).Single(one => one.Comp.BaseEvent is WGCathedralHumActionEvent);
            Assert.That(action.Cooldown?.End ?? Now, Is.LessThanOrEqualTo(Now), "The button isn't ready on their turn.");
            actions.PerformAction(Viewer, null, uid, action, action.BaseEvent, Now, false);
        }

        /// <summary>Nobody it wakes gets to whoever watches.</summary>
        public void Kill()
        {
            foreach (var uid in Up())
                Ent.System<MobStateSystem>().ChangeMobState(uid, MobState.Dead);
        }
    }

    private static async Task<Nave> Build(TestPair pair, int seed, bool patrols = false)
    {
        var (_, ground) = await CathedralWorldTest.Build(pair, seed);
        var entMan = pair.Server.EntMan;
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        var table = entMan.GetComponent<WGTimetableComponent>(ground);
        // There are fewer until the first people sit in the pews.
        await CathedralTestGround.Done(pair, () => table.Mustered >= 5);
        Assert.That(table.Mustered, Is.GreaterThanOrEqualTo(5), "No beadles were ever mustered.");
        // At the foot of the choir, to its left, with the whole of it in view.
        var viewer = await PlanetFixture.AttachViewer(pair, ground, layer.Centre + new Vector2(-2.5f, 3.5f));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        var nave = new Nave(pair, ground, viewer, entMan.GetComponent<WGCathedralNaveComponent>(ground), layer);
        await pair.Server.WaitPost(() =>
        {
            // Whoever has got up may reach them before the test sees to it.
            entMan.System<SharedGodmodeSystem>().EnableGodmode(viewer);
            nave.Put(new Vector2(-2.5f, 3.5f));
            // With nobody left to call in, nobody carries the visitor off before the fight is over.
            if (!patrols)
                System.Array.Fill(table.Gone, true, table.Table!.LineOf(0), WGCathedralTimetable.Squads * WGCathedralTimetable.SquadSize);
        });
        return nave;
    }

    /// <summary>
    /// Whoever is heard in the nave is looked at for a while, by as many as heard them. The third shot has them on their feet, and they come for whoever is
    /// there from wherever they sat.
    /// </summary>
    [Test]
    public async Task TheyHear()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var nave = await Build(pair, 3);
        await nave.Until(10);
        await server.WaitAssertion(() =>
        {
            var visitor = nave.Ent.GetComponent<WGNaveVisitorComponent>(nave.Viewer);
            Assert.That(visitor.Until, Is.LessThan(nave.Now), "They look at somebody who stands still.");
            nave.Ent.System<WGCathedralNewsSystem>().Heard(nave.Viewer, WGSuspicion.Word, WGSuspicion.WordReach);
            Assert.That(visitor.Loud, Is.EqualTo(WGSuspicion.WordReach));
            Assert.That(visitor.Until, Is.GreaterThan(nave.Now), "Nobody hears a word in there.");

            var garrison = nave.Ent.System<WGCathedralGarrisonSystem>();
            for (var shot = 1; shot <= 3; shot++)
            {
                Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.Conducting), $"They stand up after {shot - 1} shots.");
                garrison.Noise(nave.Viewer, 1f);
            }

            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.First), "They sleep through anything.");
        });

        var up = new List<EntityUid>();
        var ready = new Dictionary<EntityUid, System.TimeSpan>();
        var struck = new HashSet<EntityUid>();
        await server.WaitAssertion(() =>
        {
            up = nave.Up();
            Assert.That(up.Max(Away), Is.GreaterThan(12f), "Nobody rose out of sight of them.");
        });
        for (var tick = 0; tick < 50 * 30 && struck.Count < up.Count; tick += 5)
        {
            await server.WaitPost(() =>
            {
                foreach (var risen in up)
                {
                    var next = nave.Ent.GetComponent<MeleeWeaponComponent>(risen).NextAttack;
                    if (ready.TryGetValue(risen, out var was) && next > was && Away(risen) < 2.6f)
                        struck.Add(risen);
                    ready[risen] = next;
                }
            });
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(struck, Has.Count.EqualTo(up.Count), $"They don't all come: {string.Join(", ", up.Select(risen => $"{Away(risen):0}"))} tiles off.");
            nave.Kill();
        });
        await pair.CleanReturnAsync();
        return;

        float Away(EntityUid risen)
        {
            var transform = nave.Ent.System<SharedTransformSystem>();
            return (transform.GetWorldPosition(risen) - transform.GetWorldPosition(nave.Viewer)).Length();
        }
    }

    /// <summary>First the one hand, then the other, then the robe, a stroke each. What nobody looks at was never touched.</summary>
    [Test]
    public async Task ByForce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var nave = await Build(pair, 3);
        var strength = 0f;
        await nave.Until(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Comp.Precentor, Is.Not.Null, "Nobody leads them.");
            Assert.That(nave.Precentor.Name, Is.Not.Empty);
            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.Conducting));
            Assert.That(nave.Up(), Is.Empty);
            strength = nave.Precentor.Strength;
            nave.Hit(strength, nave.Viewer);
            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.First));
            Assert.That(nave.Precentor.Left, Is.EqualTo(strength));
            Assert.That(nave.Precentor.Right, Is.Zero, "The far hand has it too.");
            Assert.That(nave.Precentor.LeftGone, Is.False, "It gives before the stroke.");
            Assert.That(nave.Up(), Has.Count.EqualTo(WGCathedralPrecentorSystem.AtOnce(WGCathedralNave.AtFirst)));
            // Whoever is on their feet is who sat there, and as it is sung nobody is there until they are back, or dead.
            var up = nave.Up()[0];
            var seat = nave.Ent.GetComponent<WGRisenComponent>(up).Seat;
            Assert.That(nave.Ent.GetComponent<WGFolkComponent>(up).Number, Is.EqualTo(nave.Ent.GetComponent<WGFolkComponent>(seat).Number));
            Assert.That(nave.Ent.GetComponent<WGFolkComponent>(seat).Away, Is.True);
            nave.Kill();
            Assert.That(nave.Ent.GetComponent<WGFolkComponent>(seat).Away, Is.False);
            Assert.That(nave.Comp.Count, Is.LessThan(WGCathedralNave.AtFirst), "Killing them empties no seats.");
            // Nobody looks.
            nave.Put(new Vector2(0.5f, -60f));
        });

        await nave.Until(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Precentor.LeftGone, Is.False, "It gives with nobody there.");
            Assert.That(nave.Precentor.Left, Is.Zero, "What nobody saw is kept.");
            nave.Kill();
            nave.Put(new Vector2(-2.5f, 3.5f));
            nave.Hit(strength * 2f, nave.Viewer);
        });

        await nave.Until(WGCathedralBreath.Stroke - 1);
        await server.WaitPost(nave.Kill);
        await nave.Until(WGCathedralBreath.Stroke + 3);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Precentor.LeftGone, Is.True, "It never gives.");
            Assert.That(CathedralTestGround.Misplaced(pair), Is.Empty);
            Assert.That(nave.Precentor.RightGone, Is.False);
            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.Second));
            Assert.That(nave.Layer.Silent, Is.EqualTo(WGChoirSides.Left));
            Assert.That(nave.Layer.Quick, Is.True);
        });

        // From the other side of it now; and there are three strokes in a breath.
        await nave.Until(2);
        EntityUid statue = default;
        var stone = 0f;
        await server.WaitPost(() =>
        {
            nave.Kill();
            nave.Put(new Vector2(3.5f, 3.5f));
            nave.Hit(strength, nave.Viewer);
            statue = nave.Ent.AllEntities<WGStrokeWatcherComponent>().First(one => one.Comp.Aisle).Owner;
            stone = Strike();
        });
        // The statues in the aisles walk at those as well, and can be hurt then.
        await nave.Until(WGCathedralNave.Third - 3.4, WGCathedralNave.Third);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Layer.Quick, Is.True, "It is over already.");
            Assert.That(stone, Is.GreaterThan(0f));
            Assert.That(Strike(), Is.EqualTo(stone * 4f).Within(0.1f), "It is stone while it walks.");
        });
        await nave.Until(WGCathedralNave.Third - 0.5, WGCathedralNave.Third);
        await server.WaitAssertion(() =>
        {
            Assert.That(WGCathedralBreath.At(nave.Now), Is.LessThan(WGCathedralNave.Third + 1), "It waits for the world's stroke.");
            Assert.That(nave.Precentor.RightGone, Is.True);
            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.Last));
            Assert.That(nave.Layer.Silent, Is.EqualTo(WGChoirSides.Both));
            Assert.That(nave.Layer.Quick, Is.False);
            Assert.That(nave.Comp.Count, Is.EqualTo(WGCathedralNave.AtFirst), "Not everybody is back in their seat.");
        });

        await nave.Until(WGCathedralNave.Third + 4);
        await server.WaitPost(() =>
        {
            nave.Kill();
            nave.Hit(strength, nave.Viewer);
        });
        await nave.Until(WGCathedralBreath.Stroke - 1);
        await server.WaitPost(() =>
        {
            nave.Kill();
            nave.Put(new Vector2(3.5f, 3.5f));
        });
        await nave.Until(WGCathedralBreath.Stroke + 3);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Comp.Precentor, Is.Null, "It never falls.");
            Assert.That(nave.Ent.GetComponent<WGCathedralGridComponent>(nave.Ground).Silenced, Is.True, "The hymn goes on without it.");
        });
        await pair.CleanReturnAsync();
        return;

        // How much of a blow it takes.
        float Strike()
        {
            var taken = nave.Ent.GetComponent<DamageableComponent>(statue);
            var before = taken.TotalDamage;
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            nave.Ent.System<DamageableSystem>().TryChangeDamage(statue, new DamageSpecifier(blunt, 8), origin: nave.Viewer);
            return (taken.TotalDamage - before).Float();
        }
    }

    /// <summary>Two squads come up the nave as soon as it is struck, wherever they were, and another after the next of the world's strokes.</summary>
    [Test]
    public async Task ItCallsPatrolsIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var nave = await Build(pair, 3, patrols: true);
        var garrison = nave.Ent.GetComponent<WGCathedralGarrisonComponent>(nave.Ground);
        await nave.Until(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Beadles(), Is.Empty);
            nave.Hit(10f, nave.Viewer);
            nave.Kill();
            Assert.That(garrison.Squads.Count(squad => squad.Errand?.Door != null), Is.EqualTo(2), "It calls nobody.");
        });
        Assert.That(await nave.BeforeTheBell(() => nave.Beadles().Count >= 2 * WGCathedralTimetable.SquadSize), Is.True, $"They don't come: {nave.Beadles().Count} are there.");
        Assert.That(await nave.BeforeTheBell(() => nave.Beadles().Count(beadle => Away(beadle) < 12f) >= WGCathedralTimetable.SquadSize), Is.True,
            $"They stay by the doors: {string.Join(", ", nave.Beadles().Select(beadle => $"{Away(beadle):0}"))} tiles off.");
        await server.WaitAssertion(() =>
        {
            Assert.That(WGCathedralBreath.At(nave.Now), Is.LessThan(WGCathedralBreath.Stroke), "They wait for the bell.");
            foreach (var beadle in nave.Beadles())
                nave.Ent.System<MobStateSystem>().ChangeMobState(beadle, MobState.Dead);
            nave.Put(new Vector2(-2.5f, 3.5f));
        });

        await nave.Until(1);
        Assert.That(await nave.Wait(() => nave.Beadles().Count >= WGCathedralTimetable.SquadSize, 40), Is.True, "Nobody comes after the stroke.");
        await pair.CleanReturnAsync();
        return;

        float Away(EntityUid beadle)
        {
            var transform = nave.Ent.System<SharedTransformSystem>();
            return (transform.GetWorldPosition(beadle) - transform.GetWorldPosition(nave.Viewer)).Length();
        }
    }

    /// <summary>Three times it is enough to come in on one's turn. Nobody has struck it or has to look, and it calls nobody in for it.</summary>
    [Test]
    public async Task ByJoiningIn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var nave = await Build(pair, 4);
        await nave.Until(10);
        await server.WaitAssertion(() =>
        {
            nave.Hit(10f, nave.Viewer);
            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.First));
            Assert.That(Sides(), Is.EquivalentTo(new[] { true, false }), "They don't stand up on both sides.");
        });

        // The hand on their side stays held out to them, and whoever it leads goes back.
        await nave.Turn();
        await server.WaitAssertion(() =>
        {
            nave.Hum();
            Assert.That(nave.Precentor.LeftSoothed, Is.True, "They come in, and nothing comes of it.");
            Assert.That(nave.Precentor.RightSoothed, Is.False, "One hum is enough for both.");
            Assert.That(nave.Precentor.LeftGone, Is.False, "It gives before the stroke.");
            foreach (var up in nave.Up())
            {
                var risen = nave.Ent.GetComponent<WGRisenComponent>(up);
                Assert.That(risen.SitsBy != null, Is.EqualTo(risen.Left), "The wrong side goes back to their seats.");
            }
        });
        Assert.That(await nave.Wait(() => !Sides().Contains(true), 25), Is.True, "They never sit down.");
        await server.WaitPost(() =>
        {
            nave.Kill();
            // Nobody looks.
            nave.Put(new Vector2(0.5f, -60f));
        });

        Assert.That(await nave.Wait(() => nave.Precentor.LeftGone, 70), Is.True, "It waits for somebody to look.");
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.Second));
            Assert.That(nave.Precentor.Calm, Is.True);
            Assert.That(nave.Precentor.RightGone, Is.False);
            Assert.That(nave.Layer.Silent, Is.EqualTo(WGChoirSides.Left));
            nave.Kill();
            nave.Put(new Vector2(-2.5f, 3.5f));
        });

        // It has only the other one now, and holds that out to them wherever they stand.
        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await nave.Turn();
        await server.WaitAssertion(() =>
        {
            nave.Kill();
            nave.Hum();
            Assert.That(nave.Precentor.RightSoothed, Is.True, "It doesn't hear whoever stands on the other side.");
            Assert.That(nave.Precentor.RightGone, Is.False, "It gives before the next stroke.");
        });
        Assert.That(await nave.Wait(() => nave.Precentor.RightGone, 26), Is.True, "It waits for more than the nave's next stroke.");
        await server.WaitAssertion(() =>
        {
            Assert.That(nave.Precentor.Verse, Is.EqualTo(WGVerse.Last));
            nave.Kill();
        });

        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await nave.Turn();
        await server.WaitAssertion(() =>
        {
            nave.Kill();
            nave.Hum();
            Assert.That(nave.Precentor.Ending, Is.True, "They come in at the end, and nothing comes of it.");
            Assert.That(nave.Layer.Closes(nave.Now), Is.True);
            Assert.That(nave.Comp.Successor, Is.EqualTo(nave.Ent.GetComponent<MetaDataComponent>(nave.Viewer).EntityName));
        });
        Assert.That(await nave.Wait(() => nave.Comp.Precentor == null, 74), Is.True, "It doesn't leave at the next stroke.");
        await server.WaitAssertion(() => Assert.That(WGCathedralBreath.At(nave.Now), Is.GreaterThanOrEqualTo(WGCathedralBreath.Stroke), "It leaves before the world's stroke."));
        await pair.CleanReturnAsync();
        return;

        // On which sides somebody is up who hasn't been sent back.
        bool[] Sides() => nave.Up().Where(up => nave.Ent.System<MobStateSystem>().IsAlive(up)).Select(up => nave.Ent.GetComponent<WGRisenComponent>(up).Left).Distinct().ToArray();
    }
}

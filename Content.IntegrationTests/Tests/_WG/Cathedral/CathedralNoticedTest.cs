#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.News;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What pilgrims do who have noticed somebody.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralNewsSystem))]
public sealed class CathedralNoticedTest
{
    /// <summary>They stay where they are with their eyes open and look at whom they noticed. Once somebody is hunted, one of them leaves to tell.</summary>
    [TestCase(40f)]
    [TestCase(75f)]
    public async Task TheyStandAndLook(float value)
    {
        const int people = 5, seconds = 25;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var em = watch.Ent;
        var free = Vector2.Zero;
        await server.WaitPost(() => free = CathedralLawsTest.Quiet(watch));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + free);
        await server.WaitPost(() => em.System<SharedGodmodeSystem>().EnableGodmode(viewer));
        Assert.That(await watch.Until(() => em.HasComponent<WGCathedralVisitorComponent>(viewer) && WGCathedralBreath.At(watch.Now) is > 1 and < 20, 80), Is.True);

        var pilgrims = new List<EntityUid>();
        var stood = new Dictionary<EntityUid, Vector2>();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < people; i++)
            {
                pilgrims.Add(CathedralTestGround.Bring(em, watch.Ground, watch.Centre + free + new Angle(MathF.Tau * i / people).ToVec() * 3f, watch.Now));
            }
        });

        var wrong = new List<string>();
        for (var second = 0; second < seconds; second++)
        {
            await server.WaitPost(() =>
            {
                var visitor = (viewer, em.GetComponent<WGCathedralVisitorComponent>(viewer));
                foreach (var one in pilgrims)
                {
                    watch.News.Raise(one, visitor, value - watch.News.Suspicion(one, viewer));
                    if (em.HasComponent<WGRunnerComponent>(one))
                        continue;

                    if (second == 1)
                        stood[one] = watch.At(one);
                    if (second < 2 || !stood.TryGetValue(one, out var from))
                        continue;

                    var turned = Math.Abs(Angle.ShortestDistance(watch.Transform.GetWorldRotation(one), (watch.At(viewer) - watch.At(one)).ToWorldAngle()).Degrees);
                    var strayed = (watch.At(one) - from).Length();
                    if (strayed > 0.5f || turned > 50 || !em.GetComponent<WGPilgrimComponent>(one).EyesOpen)
                        wrong.Add($"after {second} s {strayed:0.0} tiles from there and {turned:0} degrees off, {watch.Doing(one, viewer)}");
                }
            });
            await PlanetFixture.RunWorldSeconds(pair, 1f);
        }

        Assert.That(stood, Has.Count.GreaterThanOrEqualTo(people - 1), "They all run to tell.");
        Assert.That(wrong, Is.Empty, "They don't stand and look.");
        await pair.CleanReturnAsync();
    }
}

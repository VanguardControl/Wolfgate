using System.Numerics;
using Content.Client._WG.Psionics.Kinesis;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Kinesis;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Hands.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>What somebody standing by sees of Kinesis.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicKinesisMomentSystem))]
public sealed class WGPsionicKinesisMomentTest
{
    private const string Kinesis = "WGPsionicKinesis";

    [Test]
    public async Task EveryMomentHasItsPictures()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var moments = client.System<WGPsionicKinesisMomentSystem>();
        var files = client.ResolveDependency<IResourceManager>();
        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var moment in Enum.GetValues<WGPsionicKinesisMoment>())
                {
                    for (var step = 0; step < 9; step++)
                    {
                        for (var clip = WGPsionicKinesisClip.For(moment, step); clip != null; clip = clip.Next)
                        {
                            foreach (var layer in new[] { "-c1", "-core" })
                            {
                                Assert.That(files.ContentFileExists(WGPsionicKinesisClip.Folder / $"{clip.Sheet}.rsi/{clip.State}{layer}.png"),
                                    $"{moment} has no {clip.State}{layer}.");
                            }

                            var playing = new WGPsionicKinesisPlaying { Moment = moment, Clip = clip, Colour = Color.White };
                            Assert.That(moments.Length(clip), Is.GreaterThan(0.2f), $"{clip.State} is over too soon to see.");
                            Assert.That(clip.Still * 0.05f, Is.LessThan(moments.Length(clip)), $"{clip.State} has no frame {clip.Still} to hold.");
                            Assert.DoesNotThrow(() => moments.Frame(playing));
                        }
                    }
                }

                foreach (var sound in new[] { "crush", "grip", "lift", "manifest", "pressure", "pull", "release", "slam", "throw", "wrest" })
                {
                    Assert.That(files.ContentFileExists(new ResPath($"/Audio/_WG/Psionics/Kinesis/{sound}.ogg")), $"{sound}.ogg is missing.");
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Pull and Throw fly the way the body does, and are turned over to the left rather than upside down.</summary>
    [Test]
    public void TheWakeFollowsTheBody()
    {
        var thrown = new WGPsionicKinesisPlaying
        {
            Moment = WGPsionicKinesisMoment.Throw,
            Clip = WGPsionicKinesisClip.For(WGPsionicKinesisMoment.Throw)!,
            Colour = Color.White,
        };
        Assert.Multiple(() =>
        {
            foreach (var degrees in new[] { 0f, 40f, 90f, 135f, 180f, 225f, 300f })
            {
                var way = Angle.FromDegrees(degrees);
                var (_, turn, mirror) = WGPsionicKinesisMomentOverlay.Place(thrown, Angle.Zero, way);
                var nose = turn.RotateVec(new Vector2(mirror ? -1f : 1f, 0f));
                var up = turn.RotateVec(Vector2.UnitY);
                Assert.That((nose - way.ToVec()).Length(), Is.LessThan(0.01f), $"At {degrees} the wake flies {nose}.");
                Assert.That(up.Y, Is.GreaterThan(-0.01f), $"At {degrees} the wake is upside down.");
            }

            var wrest = new WGPsionicKinesisPlaying
            {
                Moment = WGPsionicKinesisMoment.Wrest,
                Clip = WGPsionicKinesisClip.For(WGPsionicKinesisMoment.Wrest)!,
                Colour = Color.White,
                Hand = HandLocation.Right,
            };
            // Facing the viewer, a right hand is on their left; from behind it is on their right.
            Assert.That(WGPsionicKinesisMomentOverlay.Place(wrest, Angle.Zero, Angle.Zero).Offset.X, Is.LessThan(-0.2f));
            Assert.That(WGPsionicKinesisMomentOverlay.Place(wrest, Angle.FromDegrees(180), Angle.Zero).Offset.X, Is.GreaterThan(0.2f));
        });
    }

    [Test]
    public async Task ABystanderSeesEachMomentAndNotTheVictimsOwnData()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var moments = client.System<WGPsionicKinesisMomentSystem>();
        var target = EntityUid.Invalid;
        var crowbar = EntityUid.Invalid;
        Entity<WGPsionComponent> psion = default;
        await server.WaitAssertion(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var mob = server.EntMan.Spawn("MobHuman", new MapCoordinates(new Vector2(20f, 20f), map.MapId));
            target = server.EntMan.Spawn("MobHuman", new MapCoordinates(new Vector2(23f, 20f), map.MapId));
            crowbar = server.EntMan.Spawn("Crowbar", new MapCoordinates(new Vector2(20f, 22f), map.MapId));
            var bystander = server.EntMan.Spawn("MobHuman", new MapCoordinates(new Vector2(20f, 17f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, bystander);
            psion = psionics.MakePsion(mob, 6, Kinesis).Value;
        });
        await pair.RunTicksSync(20);
        var seen = client.EntMan.GetEntity(server.EntMan.GetNetEntity(target));
        var bar = client.EntMan.GetEntity(server.EntMan.GetNetEntity(crowbar));

        async Task Cast(string power, EntityUid? on)
        {
            await server.WaitAssertion(() =>
            {
                psionics.SetHolds(psion, 6);
                Assert.That(psionics.TryCast(psion, power, on, null), $"{power} was refused.");
            });
            await pair.RunTicksSync(10);
        }

        async Task Look(float seconds, Action look)
        {
            await client.WaitAssertion(() =>
            {
                for (var t = 0f; t < seconds; t += 0.05f)
                {
                    moments.FrameUpdate(0.05f);
                }

                look();
            });
        }

        await Cast("WGPsionicGrip", crowbar);
        await Look(0.6f, () => Assert.That(moments.Playing[bar].Clip, Is.EqualTo(WGPsionicKinesisClip.Gripped), "a held thing stays ringed."));
        await server.WaitPost(() => server.System<WGPsionicKinesisSystem>().ReleaseGrip(psion, false));
        await pair.RunTicksSync(10);
        await Look(0f, () => Assert.That(moments.Playing[bar].Moment, Is.EqualTo(WGPsionicKinesisMoment.GripEnd)));
        await Look(0.6f, () => Assert.That(moments.Playing, Is.Empty, "and then it is over."));

        await Cast("WGPsionicLift", target);
        await Look(0.5f, () => Assert.That(moments.Playing[seen].Clip, Is.EqualTo(WGPsionicKinesisClip.Lifted)));
        await Cast("WGPsionicSlam", null);
        await Look(0f, () => Assert.That(moments.Playing[seen].Moment, Is.EqualTo(WGPsionicKinesisMoment.Slam), "a Slam cuts straight in."));
        await Look(1f, () => Assert.That(moments.Playing, Is.Empty));

        await Cast("WGPsionicCrush", target);
        await Look(0f, () =>
        {
            Assert.That(moments.Playing[seen].Clip.State, Is.EqualTo("crush-1"));
            Assert.That(client.EntMan.HasComponent<WGPsionicCrushedComponent>(seen), Is.False, "how long it has left is the victim's to know.");
        });
        await pair.RunSeconds(2.2f);
        await Look(0f, () => Assert.That(moments.Playing[seen].Clip.State, Is.EqualTo("crush-2"), "it gets heavier with each beat that lands."));
        await server.WaitPost(() => server.System<WGPsionicFocusSystem>().End(psion));
        await pair.RunTicksSync(10);
        await Look(0f, () => Assert.That(moments.Playing[seen].Moment, Is.EqualTo(WGPsionicKinesisMoment.CrushEnd)));
        await pair.RunSeconds(1.5f);
        await Look(0.6f, () => Assert.That(moments.Playing, Is.Empty, "nothing lands after it is broken."));

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }
}

using System.Linq;
using Content.Client._WG.Proteans;
using Content.Server._WG.Proteans;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using Content.Shared.Alert;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using StatusEffectsSystem = Content.Shared.StatusEffectNew.StatusEffectsSystem;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>What a Protean looks like: its body's shader, its marks and seams on a host, its size, its light and its alerts.</summary>
[TestFixture]
[TestOf(typeof(WGProteanLookSystem))]
public sealed class ProteanLookTest
{
    private const string Protean = "MobWGProtean";
    private const string Ears = "FelinidEarsBasic";
    private const string EarsLayer = "FelinidEarsBasic-basic_outer";
    private const string EarsMark = "wg-protean-mark-FelinidEarsBasic-basic_outer";
    private const string TailMark = "wg-protean-mark-CatTail";

    /// <summary>The look's shader is on the body and its markings, and there are no eyes.</summary>
    [Test]
    public async Task BodyTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            entities.GetComponent<WGProteanComponent>(mob).Look = WGProteanBody.Swarm;
            entities.Dirty(mob, entities.GetComponent<WGProteanComponent>(mob));
            entities.System<SharedHumanoidAppearanceSystem>().AddMarking(mob, Ears, Color.White, forced: true);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var body = client.EntMan.GetEntity(entities.GetNetEntity(mob));
            var sprites = client.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(body);
            client.System<WGProteanVisualsSystem>().FrameUpdate(0.1f);

            Assert.That(client.EntMan.GetComponent<HumanoidAppearanceComponent>(body).BaseLayers, Does.Not.ContainKey(HumanoidVisualLayers.Eyes));
            Assert.Multiple(() =>
            {
                Assert.That(sprites.TryGetLayer((body, sprite), HumanoidVisualLayers.Chest, out var chest, false)
                            && chest.ShaderPrototype?.Id == "WGProteanBodySwarm", "the body should take the look that was picked");
                Assert.That(sprites.TryGetLayer((body, sprite), EarsLayer, out var ears, false)
                            && ears.ShaderPrototype?.Id == "WGProteanBodySwarm", "and so should its ears");
                Assert.That(sprites.TryGetLayer((body, sprite), HumanoidVisualLayers.Eyes, out var eyes, false) && eyes.Visible && !eyes.Blank,
                    Is.False, "it has no eyes");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Worn, its ears and tail show over the host's plates, with its light and seams, and all of it goes when it leaves.</summary>
    [Test]
    public async Task MarksOnHostTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mob = default, host = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(mob);
            godmode.EnableGodmode(host);
            var humanoids = entities.System<SharedHumanoidAppearanceSystem>();
            humanoids.AddMarking(mob, Ears, Color.White, forced: true);
            humanoids.AddMarking(mob, "CatTail", Color.White, forced: true);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host)));
        await pair.RunSeconds(5f);

        SpriteComponent Draw(out EntityUid wearer)
        {
            wearer = client.EntMan.GetEntity(entities.GetNetEntity(host));
            client.System<WGProteanVisualsSystem>().FrameUpdate(0.1f);
            client.System<WGProteanPlateGrowthSystem>().FrameUpdate(0.1f);
            client.System<WGProteanSeedLightSystem>().FrameUpdate(0.1f);
            return client.EntMan.GetComponent<SpriteComponent>(wearer);
        }

        bool Any(EntityUid wearer, string start)
        {
            return client.System<SpriteSystem>().LayerMapKeys((wearer, client.EntMan.GetComponent<SpriteComponent>(wearer)))
                .OfType<string>().Any(key => key.StartsWith(start));
        }

        await client.WaitAssertion(() =>
        {
            var sprite = Draw(out var wearer);
            var sprites = client.System<SpriteSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(sprites.LayerMapTryGet((wearer, sprite), EarsMark, out _, false), "the ears should come through the helmet");
                Assert.That(Any(wearer, TailMark), "the tail should come through the chestplate");
                Assert.That(sprites.LayerMapTryGet((wearer, sprite), WGProteanSeedLightLayers.Glow, out _, false), "the seed's light should be on the host");
                Assert.That(client.System<SpriteSystem>().LayerMapKeys((wearer, sprite)).OfType<string>().Any(key => key.EndsWith("-wg-protean-seam")),
                    "the plates should show its colour in their seams");
            });
        });

        await server.WaitAssertion(() =>
            entities.System<WGProteanWornSystem>().Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob))));
        await pair.RunSeconds(2f);

        await client.WaitAssertion(() =>
        {
            var sprite = Draw(out var wearer);
            Assert.Multiple(() =>
            {
                Assert.That(Any(wearer, "wg-protean-mark-"), Is.False, "its marks go with it");
                Assert.That(client.System<SpriteSystem>().LayerMapTryGet((wearer, sprite), WGProteanSeedLightLayers.Glow, out _, false), Is.False,
                    "and so does its light");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every sheet a plate is drawn from has a seam mask.</summary>
    [Test]
    public async Task SeamMaskTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var resources = client.ResolveDependency<IResourceManager>();
            Assert.Multiple(() =>
            {
                foreach (var pattern in client.ProtoMan.EnumeratePrototypes<ModPatternPrototype>())
                {
                    foreach (var part in pattern.Parts.Values)
                    {
                        var plate = client.EntMan.Spawn(part, MapCoordinates.Nullspace);
                        var sheet = client.EntMan.GetComponent<SpriteComponent>(plate).BaseRSI?.Path;
                        if (client.EntMan.TryGetComponent(plate, out Content.Shared.Clothing.Components.ClothingComponent clothing) && clothing.RsiPath != null)
                            sheet = SpriteSystem.TextureRoot / clothing.RsiPath;

                        Assert.That(sheet is { } path && resources.ContentFileExists(WGProteanPlateGrowthSystem.MaskPath(path) / "meta.json"),
                            $"{part} of {pattern.ID} has no seam mask for {sheet}. Run Tools/_WG/Proteans/seams.py.");
                        client.EntMan.DeleteEntity(plate);
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>It shrinks evenly to 88% at 5 mass and swells to 104% at 100, and between 60 and 90 is its own size.</summary>
    [TestCase(0f, 0.88f)]
    [TestCase(5f, 0.88f)]
    [TestCase(32.5f, 0.94f)]
    [TestCase(60f, 1f)]
    [TestCase(90f, 1f)]
    [TestCase(95f, 1.02f)]
    [TestCase(100f, 1.04f)]
    public void SizeTest(float mass, float size)
    {
        Assert.That(WGProteanSystem.SizeAt(mass), Is.EqualTo(size).Within(0.001f));
    }

    /// <summary>However many traces run, one alert shows them, until the last is gone.</summary>
    [Test]
    public async Task TraceAlertTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var alerts = entities.System<AlertsSystem>();
        var status = entities.System<StatusEffectsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            Assert.That(alerts.IsShowingAlert(mob, "WGProteanTraces"), Is.False);
            Assert.That(status.TrySetStatusEffectDuration(mob, "WGStatusEffectProteanLimber", System.TimeSpan.FromMinutes(1)));
            Assert.That(status.TrySetStatusEffectDuration(mob, "WGStatusEffectProteanHardened", System.TimeSpan.FromMinutes(1)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(alerts.IsShowingAlert(mob, "WGProteanTraces"));
            Assert.That(status.TryRemoveStatusEffect(mob, "WGStatusEffectProteanLimber"));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(alerts.IsShowingAlert(mob, "WGProteanTraces"), "one trace is still running");
            Assert.That(status.TryRemoveStatusEffect(mob, "WGStatusEffectProteanHardened"));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() => Assert.That(alerts.IsShowingAlert(mob, "WGProteanTraces"), Is.False));
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever wears a Protean sees its figure in place of the suit's power, until it comes off.</summary>
    [Test]
    public async Task SuitGaugeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var alerts = entities.System<AlertsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default, host = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
            entities.System<SharedGodmodeSystem>().EnableGodmode(host);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host)));
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(alerts.IsShowingAlert(host, "WGProteanSuitMass"));
            Assert.That(alerts.IsShowingAlert(host, "ModsuitPower"), Is.False);
            Assert.That(alerts.IsShowingAlert(mob, "ModsuitPower"), Is.False);
            entities.System<WGProteanWornSystem>().Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() => Assert.That(alerts.IsShowingAlert(host, "WGProteanSuitMass"), Is.False));
        await pair.CleanReturnAsync();
    }
}

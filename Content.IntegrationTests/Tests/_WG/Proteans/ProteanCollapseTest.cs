using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.Components;
using Content.Server.Database;
using Content.Server.Ghost;
using Content.Shared._WG.Proteans;
using Content.Shared.Alert;
using Content.Shared.Chasm;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Storage.EntitySystems;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Collapsing into the seed, coming back, and the look picked in the creator.</summary>
[TestFixture]
[TestOf(typeof(WGProteanCollapseSystem))]
public sealed class ProteanCollapseTest
{
    private const string Protean = "MobWGProtean";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly Color Pink = Color.FromHex("#E060A0");

    /// <summary>A hurt Protean ends up whole inside its seed, the same entity with the same mind, and nothing hurts it there.</summary>
    [Test]
    public async Task CollapseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var collapse = entities.System<WGProteanCollapseSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var minds = entities.System<SharedMindSystem>();
        EntityUid mob = default, mind = default, seed = default, shoes = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            mind = minds.CreateMind(null, "Protean");
            minds.TransferTo(mind, mob);
            nanomass.SetMass(mob, 100f);
            seed = nanomass.GetSeed(mob)!.Value;

            shoes = entities.SpawnAttachedTo("ClothingShoesColorBlack", map.GridCoords);
            entities.System<InventorySystem>().TryEquip(mob, shoes, "shoes", silent: true, force: true);
            Hurt(server, mob, 100);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "it did not collapse");
                Assert.That(collapse.GetOccupant(seed)?.Owner, Is.EqualTo(mob), "the seed should hold its own Protean");
                Assert.That(entities.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(mob), "the mind should not move");
                Assert.That(entities.System<MobStateSystem>().IsAlive(mob), "a collapsed Protean is not dead");
                Assert.That(nanomass.GetMass(mob), Is.Zero, "the body's mass should be on the floor");
                Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Any(), "collapsing should leave slurry");
                Assert.That(entities.HasComponent<DamageableComponent>(seed), Is.False, "nothing should be able to break a seed");
                Assert.That(entities.System<SharedContainerSystem>().IsEntityInContainer(shoes), Is.False, "clothes should fall off");
            });

            Hurt(server, mob, 100);
            Assert.That(entities.GetComponent<DamageableComponent>(mob).TotalDamage, Is.EqualTo(FixedPoint2.Zero),
                "a Protean inside its seed should not be hurt");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Enough mass rebuilds the body around the seed; less than that doesn't.</summary>
    [Test]
    public async Task ReformTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default, seed = default;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            seed = nanomass.GetSeed(mob)!.Value;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            nanomass.SetMass(mob, 39f);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "39 mass should not be enough");
            nanomass.SetMass(mob, 40f);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() => AssertWhole(server, mob, seed));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A seed nobody feeds comes back by itself when its player is there, unless that is turned off. One whose player
    /// is gone stays a seed rather than stand up an empty body. Coming back by itself makes no mass: the seed takes
    /// back its own slurry, and with that cleaned up it stands up empty.
    /// </summary>
    [TestCase(0.02f, true, true, false)]
    [TestCase(0.02f, true, true, true)]
    [TestCase(0f, true, false, false)]
    [TestCase(0.02f, false, false, false)]
    public async Task SelfReformTest(float minutes, bool player, bool reforms, bool cleaned)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var old = cfg.GetCVar(WGProteanCVars.SelfReformMinutes);
        EntityUid mob = default, seed = default;
        var before = 0f;

        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGProteanCVars.SelfReformMinutes, minutes);
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            if (player)
            {
                Play(pair, mob);
            }
            else
            {
                minds.TransferTo(minds.CreateMind(null, "Protean"), mob);
            }

            seed = entities.System<WGNanomassSystem>().GetSeed(mob)!.Value;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
            before = entities.System<WGNanomassSystem>().GetMass(mob);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            if (cleaned)
            {
                foreach (var spill in entities.EntityQuery<WGProteanSlurryComponent>().Select(c => c.Owner).ToList())
                    entities.DeleteEntity(spill);
            }
        });

        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(WGProteanCVars.SelfReformMinutes, old);
            if (reforms)
            {
                AssertWhole(server, mob, seed);
                var mass = entities.System<WGNanomassSystem>().GetMass(mob);
                if (cleaned)
                    Assert.That(mass, Is.EqualTo(0f).Within(0.01f), "a seed with nothing to gather made mass");
                else
                    Assert.That(mass, Is.InRange(before * 0.5f, before + 0.01f), $"reformed with {mass} mass from {before}");
            }
            else
                Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), "it should wait to be fed");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Ghosting from a seed keeps the way back, the body still rebuilds meanwhile, and the player lands in it.</summary>
    [Test]
    public async Task GhostReturnsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default, seed = default, mindId = default;
        MindComponent mind = null;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            Play(pair, mob);
            seed = nanomass.GetSeed(mob)!.Value;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));

            Assert.That(minds.TryGetMind(mob, out mindId, out mind), Is.True);
            Assert.That(entities.System<GhostSystem>().OnGhostAttempt(mindId, true, viaCommand: true, mind: mind), Is.True, "the player couldn't ghost");
            var ghost = pair.Player!.AttachedEntity!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<GhostComponent>(ghost).CanReturnToBody, Is.True, "the ghost can't go back");
                Assert.That(mind!.OwnedEntity, Is.EqualTo(mob), "the mind left the seed for good");
            });
            nanomass.SetMass(mob, 40f);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            AssertWhole(server, mob, seed);
            minds.UnVisit(mindId, mind);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(mob), "the player didn't land in their body");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// While a seed is shut in something its clock stops, up to the Protean's limit, and its player sees the
    /// seed's alert instead of the one for running thin.
    /// </summary>
    [Test]
    public async Task HeldSeedTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var old = cfg.GetCVar(WGProteanCVars.SelfReformMinutes);
        EntityUid mob = default, seed = default;
        var collapsedAt = TimeSpan.Zero;

        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(WGProteanCVars.SelfReformMinutes, 0.02f);
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            Play(pair, mob);
            seed = entities.System<WGNanomassSystem>().GetSeed(mob)!.Value;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(1);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            collapsedAt = entities.GetComponent<WGProteanDormantComponent>(mob).CollapsedAt;
            var box = entities.SpawnAttachedTo("ToolboxMechanical", map.GridCoords);
            Assert.That(entities.System<SharedStorageSystem>().Insert(box, seed, out _, playSound: false), Is.True, "the toolbox would not take the seed");
        });

        await pair.RunSeconds(5f);
        await server.WaitAssertion(() =>
        {
            var alerts = entities.System<AlertsSystem>();
            Assert.Multiple(() =>
            {
                var dormant = entities.GetComponent<WGProteanDormantComponent>(mob);
                Assert.That(dormant.ReformAt, Is.Null, "a held seed's clock ran on");
                Assert.That(dormant.CollapsedAt, Is.EqualTo(collapsedAt), "how long it has been down is not the clock's to change");
                Assert.That(alerts.IsShowingAlert(mob, "WGProteanSeed"), Is.True, "the player can't see how far along they are");
                Assert.That(alerts.IsShowingAlert(mob, "WGProteanMassLow"), Is.False, "a seed is told its plates shut off");
            });

            // The limit reached, it runs on wherever the seed is.
            entities.GetComponent<WGProteanHeldComponent>(mob).Limit = TimeSpan.Zero;
        });

        await pair.RunSeconds(7f);
        await server.WaitAssertion(() =>
        {
            cfg.SetCVar(WGProteanCVars.SelfReformMinutes, old);
            AssertWhole(server, mob, seed);
            Assert.That(entities.System<AlertsSystem>().IsShowingAlert(mob, "WGProteanSeed"), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Being held uses up one allowance whatever the seed goes through, and it comes back as the time passes out of the window.</summary>
    [Test]
    public async Task HeldAcrossCollapsesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var collapse = entities.System<WGProteanCollapseSystem>();
        EntityUid mob = default, box = default;

        void Hold()
        {
            Assert.That(collapse.TryCollapse(mob));
            var seed = entities.System<WGNanomassSystem>().GetSeed(mob)!.Value.Owner;
            Assert.That(entities.System<SharedStorageSystem>().Insert(box, seed, out _, playSound: false), "the toolbox would not take the seed");
        }

        TimeSpan Held() => entities.GetComponent<WGProteanDormantComponent>(mob).HeldFor;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            box = entities.SpawnAttachedTo("ToolboxMechanical", map.GridCoords);
            entities.AddComponent<WGProteanHeldComponent>(mob).Limit = TimeSpan.FromSeconds(3);
            Hold();
        });
        await pair.RunSeconds(7f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Held().TotalSeconds, Is.EqualTo(3).Within(0.1), "being held shouldn't add more than the limit");
            Assert.That(collapse.Reform((mob, entities.GetComponent<WGProteanDormantComponent>(mob))));
            Hold();
        });
        await pair.RunSeconds(3f);

        await server.WaitAssertion(() =>
        {
            Assert.That(Held(), Is.EqualTo(TimeSpan.Zero), "a second collapse shouldn't give it back");
            entities.GetComponent<WGProteanHeldComponent>(mob).Window = TimeSpan.FromSeconds(2);
        });
        await pair.RunSeconds(3f);
        await server.WaitAssertion(() => Assert.That(Held(), Is.GreaterThan(TimeSpan.Zero), "once out of the window it counts again"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A body stands up as hurt as it was short of mass: 40 at 40 mass, none at 100.</summary>
    [TestCase(10f, 40f)]
    [TestCase(40f, 40f)]
    [TestCase(70f, 20f)]
    [TestCase(100f, 0f)]
    public async Task ReformHurtTest(float mass, float hurt)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var collapse = entities.System<WGProteanCollapseSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            Assert.That(collapse.TryCollapse(mob));
            nanomass.SetMass(mob, mass);
            Assert.That(collapse.Reform((mob, entities.GetComponent<WGProteanDormantComponent>(mob))));
            Assert.That(entities.GetComponent<DamageableComponent>(mob).TotalDamage.Float(), Is.EqualTo(hurt).Within(0.01f));
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(mass).Within(0.01f), "standing up hurt shouldn't shed mass");

            // It can still be hurt and healed by type.
            Hurt(server, mob, 5);
            Assert.That(entities.GetComponent<DamageableComponent>(mob).TotalDamage.Float(), Is.EqualTo(hurt + 5f).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A seed that has started rebuilding still takes what it is fed, and stands up whole for it.</summary>
    [Test]
    public async Task FedWhileRebuildingTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default, seed = default;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            seed = nanomass.GetSeed(mob)!.Value;
            entities.GetComponent<WGProteanSeedComponent>(seed).ReformTime = TimeSpan.FromSeconds(3);
            // A new test map's pressure can hurt for a moment.
            entities.RemoveComponent<BarotraumaComponent>(mob);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            nanomass.SetMass(mob, 40f);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGProteanDormantComponent>(mob).ReformAt, Is.Not.Null, "it should be rebuilding");
            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var steel = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            Assert.That(nanomass.TryAbsorb((mob, entities.GetComponent<WGNanomassComponent>(mob)), steel, human), "it should still take material");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(100f).Within(0.01f));
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            AssertWhole(server, mob, seed);
            Assert.That(entities.GetComponent<DamageableComponent>(mob).TotalDamage, Is.EqualTo(FixedPoint2.Zero), "fed full, it should stand up whole");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A loose seed slowly draws in slurry close by, and starts rebuilding once that is enough.</summary>
    [Test]
    public async Task SeedDrawsSlurryTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid mob = default, far = default;
        WGProteanSeedComponent seed = null;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            Play(pair, mob);
            nanomass.SetMass(mob, 100f);
            seed = entities.GetComponent<WGProteanSeedComponent>(nanomass.GetSeed(mob)!.Value);
            seed.DrawRate = 1f;
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            far = nanomass.SpillSlurry(map.GridCoords.Offset(new Vector2(5f, 0f)), "WGProteanSlurry", 10f);
        });

        await pair.RunSeconds(5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(nanomass.GetMass(mob), Is.InRange(2f, 8f), "the seed doesn't draw a mass a second");
            Assert.That(entities.GetComponent<WGProteanSlurryComponent>(far).Mass, Is.EqualTo(10f), "it drew slurry out of its reach");
            seed.DrawRate = 50f;
        });

        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGProteanDormantComponent>(mob).ReformAt, Is.Not.Null, "enough slurry should start the rebuild");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(40f).Within(0.01f), "it drew more than it needs");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Collapsing is announced on the Protean first, while its body is still whole and free.</summary>
    [Test]
    public async Task CollapsingEventTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var probe = entities.System<WGProteanCollapsingProbeSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            entities.AddComponent<WGProteanCollapsingProbeComponent>(mob);
            probe.Raised.Clear();

            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            Assert.That(probe.Raised, Is.EqualTo(new[] { (mob, true) }), "the event should fire once, before the body moves");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A seed that falls down a chasm grows back where the body collapsed, not over the chasm.</summary>
    [Test]
    public async Task ChasmSeedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var seed = nanomass.GetSeed(mob)!.Value.Owner;
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));

            entities.System<SharedTransformSystem>().SetCoordinates(seed, new EntityCoordinates(map.MapUid, new Vector2(20f, 20f)));
            entities.AddComponent<ChasmFallingComponent>(seed);
            entities.DeleteEntity(seed);

            var replacement = nanomass.GetSeed(mob);
            Assert.That(replacement, Is.Not.Null, "the Protean should have a new seed");
            Assert.That(entities.GetComponent<TransformComponent>(replacement!.Value).GridUid, Is.EqualTo(map.Grid.Owner),
                "the new seed should be back on the grid where the body collapsed");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Deleting the seed must not delete the player inside it.</summary>
    [Test]
    public async Task LostSeedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var seed = nanomass.GetSeed(mob)!.Value.Owner;
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            nanomass.SetMass(mob, 12f);

            entities.DeleteEntity(seed);
            Assert.That(entities.Deleted(mob), Is.False, "the player went with their seed");

            var replacement = nanomass.GetSeed(mob);
            Assert.That(replacement, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(replacement!.Value.Owner, Is.Not.EqualTo(seed));
                Assert.That(entities.System<WGProteanCollapseSystem>().GetOccupant(replacement.Value)?.Owner, Is.EqualTo(mob));
                Assert.That(nanomass.GetMass(mob), Is.EqualTo(12f).Within(0.01f), "the mass should carry over");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The accent, puddle and body look survive copying, validation and the database.</summary>
    [Test]
    public async Task ProfileTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var db = GetDb(server);
        HumanoidCharacterProfile picked = default!;

        await server.WaitAssertion(() =>
        {
            var plain = HumanoidCharacterProfile.RandomWithSpecies("Human");
            picked = (HumanoidCharacterProfile) plain
                .WithProteanAccent(Pink.WithAlpha(0.3f))
                .WithProteanPuddle(WGProteanPuddle.Spill)
                .WithProteanBody(WGProteanBody.Swarm)
                .Validated(pair.Player!, IoCManager.Instance!);

            Assert.Multiple(() =>
            {
                Assert.That(plain.ProteanAccent, Is.Null);
                Assert.That(plain.ProteanPuddle, Is.EqualTo(WGProteanPuddle.Slime), "the small slime is the default");
                Assert.That(plain.ProteanBody, Is.EqualTo(WGProteanBody.Pot), "the pot is the default");
                Assert.That(picked.ProteanAccent, Is.EqualTo(Pink), "the accent should be kept, made opaque");
                Assert.That(picked.Clone().ProteanAccent, Is.EqualTo(Pink));
                Assert.That(picked.Clone().ProteanPuddle, Is.EqualTo(WGProteanPuddle.Spill));
                Assert.That(picked.Clone().ProteanBody, Is.EqualTo(WGProteanBody.Swarm));
                Assert.That(picked.MemberwiseEquals(picked.WithProteanAccent(null)), Is.False);
                Assert.That(picked.MemberwiseEquals(picked.WithProteanPuddle(WGProteanPuddle.Slime)), Is.False);
                Assert.That(picked.MemberwiseEquals(picked.WithProteanBody(WGProteanBody.Pot)), Is.False);
                Assert.That(plain.WithProteanBody((WGProteanBody) 200).ProteanBody, Is.EqualTo(WGProteanBody.Pot));
                Assert.That(plain.WithProteanPuddle((WGProteanPuddle) 200).ProteanPuddle, Is.EqualTo(WGProteanPuddle.Slime));
            });
        });

        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, picked);
        var prefs = await db.GetPlayerPreferencesAsync(user);
        var loaded = (HumanoidCharacterProfile) prefs!.Characters.Single().Value;
        Assert.Multiple(() =>
        {
            Assert.That(loaded.ProteanAccent, Is.EqualTo(Pink), "the accent was not saved");
            Assert.That(loaded.ProteanPuddle, Is.EqualTo(WGProteanPuddle.Spill), "the puddle was not saved");
            Assert.That(loaded.ProteanBody, Is.EqualTo(WGProteanBody.Swarm), "the body look was not saved");
        });

        await pair.CleanReturnAsync();
    }

    private static ServerDbSqlite GetDb(RobustIntegrationTest.ServerIntegrationInstance server)
    {
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var opsLog = server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        builder.UseSqlite(conn);
        return new ServerDbSqlite(() => builder.Options, true, cfg, true, opsLog);
    }

    /// <summary>Puts the pair's player in the body with a mind of their own.</summary>
    private static void Play(Pair.TestPair pair, EntityUid mob)
    {
        var minds = pair.Server.EntMan.System<SharedMindSystem>();
        var session = pair.Player!;
        minds.WipeMind(session.ContentData()?.Mind);
        minds.TransferTo(minds.CreateMind(session.UserId).Owner, mob);
    }

    private static void Hurt(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid mob, int amount)
    {
        var damage = new DamageSpecifier(server.ProtoMan.Index(Blunt), amount);
        server.EntMan.System<DamageableSystem>().TryChangeDamage(mob, damage, true);
    }

    /// <summary>It stands outside its seed, which is an organ in its body again.</summary>
    private static void AssertWhole(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid mob, EntityUid seed)
    {
        var entities = server.EntMan;
        Assert.Multiple(() =>
        {
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(mob), Is.False, "it did not reform");
            Assert.That(entities.System<SharedContainerSystem>().IsEntityInContainer(mob), Is.False, "it is still inside something");
            Assert.That(entities.System<WGNanomassSystem>().GetSeed(mob)?.Owner, Is.EqualTo(seed), "the seed should be back in its body");
        });
    }
}

/// <summary>Test-only marker: <see cref="WGProteanCollapsingProbeSystem"/> records collapses on Proteans that carry it.</summary>
[RegisterComponent]
public sealed partial class WGProteanCollapsingProbeComponent : Component;

/// <summary>Test-only listener for <see cref="WGProteanCollapsingEvent"/>, noting whether the body was still whole.</summary>
public sealed partial class WGProteanCollapsingProbeSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    public readonly List<(EntityUid Protean, bool Whole)> Raised = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProteanCollapsingProbeComponent, WGProteanCollapsingEvent>(OnCollapsing);
    }

    private void OnCollapsing(Entity<WGProteanCollapsingProbeComponent> ent, ref WGProteanCollapsingEvent args)
    {
        Raised.Add((ent.Owner, !HasComp<WGProteanDormantComponent>(ent) && !_container.IsEntityInContainer(ent)));
    }
}

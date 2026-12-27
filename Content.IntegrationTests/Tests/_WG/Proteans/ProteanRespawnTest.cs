using Content.Server._Corvax.Respawn;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Proteans;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Shared._NF.CCVar;
using Content.Shared._WG.Proteans;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Collapsing makes a Protean's player wait to respawn as a death would, and standing up lets them off that wait alone.</summary>
[TestFixture]
[TestOf(typeof(RespawnSystem))]
public sealed class ProteanRespawnTest
{
    private const string Protean = "MobWGProtean";

    private static PoolSettings Settings => new() { Connected = true, Dirty = true };

    private static void Play(Pair.TestPair pair, EntityUid mob)
    {
        var minds = pair.Server.EntMan.System<SharedMindSystem>();
        var session = pair.Player!;
        minds.WipeMind(session.ContentData()?.Mind);
        minds.TransferTo(minds.CreateMind(session.UserId).Owner, mob);
    }

    private static TimeSpan Until(Pair.TestPair pair)
    {
        return pair.Server.System<RespawnSystem>().GetRespawnTime(pair.Player!.UserId) ?? TimeSpan.Zero;
    }

    private static TimeSpan DeathWait(Pair.TestPair pair)
    {
        var cfg = pair.Server.ResolveDependency<IConfigurationManager>();
        return TimeSpan.FromSeconds(cfg.GetCVar(NFCCVars.RespawnTime) * (pair.Server.System<GameTicker>().CurrentPreset?.RespawnMultiplier ?? 1f));
    }

    private static bool Reform(Pair.TestPair pair, EntityUid mob)
    {
        var entities = pair.Server.EntMan;
        return entities.System<WGProteanCollapseSystem>().Reform((mob, entities.GetComponent<WGProteanDormantComponent>(mob)));
    }

    /// <summary>A collapse starts a death's wait once, ghosting doesn't get around it, and it goes when the player stands up.</summary>
    [Test]
    public async Task CollapseStartsWaitTest()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var collapse = entities.System<WGProteanCollapseSystem>();
        var minds = entities.System<SharedMindSystem>();
        EntityUid mob = default, mindId = default;
        MindComponent mind = null;
        var until = TimeSpan.Zero;

        await server.WaitAssertion(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            Play(pair, mob);
            Assert.That(Until(pair), Is.LessThanOrEqualTo(timing.CurTime), "the test needs a player who isn't waiting");
            Assert.That(collapse.TryCollapse(mob));
            until = Until(pair);
            Assert.That((until - timing.CurTime).TotalSeconds, Is.EqualTo(DeathWait(pair).TotalSeconds).Within(1), "a collapse should start a death's wait");
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(collapse.TryCollapse(mob), Is.False);
            Assert.That(minds.TryGetMind(mob, out mindId, out mind));
            Assert.That(entities.System<GhostSystem>().OnGhostAttempt(mindId, true, viaCommand: true, mind: mind), "the player couldn't ghost");
            Assert.That(Until(pair), Is.EqualTo(until), "it starts once a collapse");

            // Fed while its player looks around as a ghost: they could respawn at once if that cleared it.
            Assert.That(Reform(pair, mob));
            Assert.That(Until(pair), Is.EqualTo(until), "a ghost is still waiting");
            minds.UnVisit(mindId, mind);
            Assert.That(Until(pair), Is.LessThanOrEqualTo(timing.CurTime), "back on their feet, they shouldn't be");

            Assert.That(collapse.TryCollapse(mob));
            Assert.That(Until(pair), Is.GreaterThan(timing.CurTime), "the next collapse starts another");
            Assert.That(Reform(pair, mob));
            Assert.That(Until(pair), Is.LessThanOrEqualTo(timing.CurTime));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wait something else started is neither restarted by a collapse nor cleared by standing up.</summary>
    [Test]
    public async Task OtherWaitsStandTest([Values] bool cryo)
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var admins = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var cryoTime = cfg.GetCVar(NFCCVars.RespawnCryoFirstTime);
        EntityUid mob = default;
        var until = TimeSpan.Zero;
        var admin = false;

        await server.WaitAssertion(() =>
        {
            // Admins skip the cryosleep wait.
            admin = admins.IsAdmin(pair.Player!);
            if (admin)
                admins.DeAdmin(pair.Player!);

            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            Play(pair, human);
            if (cryo)
            {
                // Over at once, so only it having been cryosleep can hold the collapse off.
                cfg.SetCVar(NFCCVars.RespawnCryoFirstTime, 0f);
                entities.EventBus.RaiseLocalEvent(human, new CryosleepBeforeMindRemovedEvent(human, pair.Player!.UserId), true);
            }
            else
            {
                entities.System<MobStateSystem>().ChangeMobState(human, MobState.Dead);
            }

            until = Until(pair);
            Assert.That(until, Is.GreaterThan(TimeSpan.Zero), "the test needs a wait");
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            entities.System<SharedMindSystem>().TransferTo(pair.Player!.ContentData()!.Mind!.Value, mob);
        });
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob));
            Assert.That(Until(pair), Is.EqualTo(until), "a collapse shouldn't touch it");
            Assert.That(Reform(pair, mob));
            Assert.That(Until(pair), Is.EqualTo(until), "nor should standing up");

            cfg.SetCVar(NFCCVars.RespawnCryoFirstTime, cryoTime);
            if (admin)
                admins.ReAdmin(pair.Player!);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Going down by choice starts no wait, and changing shape doesn't either.</summary>
    [Test]
    public async Task ChoiceStartsNoWaitTest()
    {
        await using var pair = await PoolManager.GetServerClient(Settings);
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var admins = server.ResolveDependency<IAdminManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var forms = entities.System<WGProteanFormsSystem>();
        EntityUid mob = default;
        var admin = false;

        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            Play(pair, mob);

            // An admin who leaves a body has no wait, which would hide one here.
            admin = admins.IsAdmin(pair.Player!);
            if (admin)
                admins.DeAdmin(pair.Player!);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            var puddle = forms.TryPuddle((mob, entities.GetComponent<WGProteanFormsComponent>(mob)))!.Value;
            Assert.That(Until(pair), Is.LessThanOrEqualTo(timing.CurTime), "a puddle's player hasn't left their body");
            Assert.That(forms.Gather((puddle, entities.GetComponent<WGProteanFormComponent>(puddle))), Is.EqualTo(mob));
            Assert.That(Until(pair), Is.LessThanOrEqualTo(timing.CurTime));

            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob, voluntary: true));
            Assert.That(Until(pair), Is.LessThanOrEqualTo(timing.CurTime), "folding down isn't losing");
            if (admin)
                admins.ReAdmin(pair.Player!);
        });

        await pair.CleanReturnAsync();
    }
}

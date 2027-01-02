using System.Linq;
using Content.IntegrationTests.Tests._WG.Cathedral;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Lattice;
using Content.Server._WG.Remade.Conversion;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Ghost;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared._WG.Wolfmed.Reagents;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.NPC.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;
using Content.Shared.Traits.Assorted;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Lattice;

/// <summary>The song is offered only deep in Drift and within the caps, answering it makes someone Choir, and it raises its dead.</summary>
public sealed class WGChoirTest
{
    [Test]
    public async Task OfferAndJoin()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var players = server.ResolveDependency<IPlayerManager>();
        var config = server.ResolveDependency<IConfigurationManager>();
        var choir = entities.System<WGChoirSystem>();
        var factions = entities.System<NpcFactionSystem>();

        await server.WaitAssertion(() =>
        {
            var session = players.Sessions.Single();
            var mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            players.SetAttachedEntity(session, mob, force: true);

            config.SetCVar(WGChoirCVars.MinPlayers, 0);
            choir.Consider(session, mob, 10f);
            Assert.That(entities.HasComponent<WGChoirOfferComponent>(mob), Is.False, "the song came at low Drift.");

            config.SetCVar(WGChoirCVars.MinPlayers, 100);
            choir.Consider(session, mob, 95f);
            Assert.That(entities.HasComponent<WGChoirOfferComponent>(mob), Is.False, "the song came in a quiet round.");

            config.SetCVar(WGChoirCVars.MinPlayers, 0);
            choir.Consider(session, mob, 95f);
            var offer = entities.GetComponent<WGChoirOfferComponent>(mob);
            Assert.That(offer.Action, Is.Not.Null, "the offer has no action to answer it.");

            choir.Join(mob);
            Assert.That(entities.HasComponent<WGChoirMemberComponent>(mob), Is.True);
            Assert.That(entities.HasComponent<WGChoirOfferComponent>(mob), Is.False);
            Assert.That(factions.IsMember(mob, WGChoirSystem.Faction), Is.True);
            Assert.That(choir.Members(), Is.EqualTo(1));
            Assert.That(entities.HasComponent<UnrevivableComponent>(mob), Is.True, "a Choir member can be revived.");

            entities.RemoveComponent<WGChoirMemberComponent>(mob);
            Assert.That(factions.IsMember(mob, WGChoirSystem.Faction), Is.False, "leaving the Choir kept its faction.");
            Assert.That(entities.HasComponent<UnrevivableComponent>(mob), Is.False, "leaving the Choir kept them unrevivable.");

            // A character may have been that before.
            entities.EnsureComponent<UnrevivableComponent>(mob);
            choir.Join(mob);
            entities.RemoveComponent<WGChoirMemberComponent>(mob);
            Assert.That(entities.HasComponent<UnrevivableComponent>(mob), Is.True, "leaving the Choir took a trait of theirs.");

            config.SetCVar(WGChoirCVars.MinPlayers, 15);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnsweringIsACoinToss()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var choir = entities.System<WGChoirSystem>();

        await server.WaitAssertion(() =>
        {
            var lucky = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = entities.System<Content.Shared.Mind.SharedMindSystem>();
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind, lucky);
            entities.EnsureComponent<WGChoirOfferComponent>(lucky);
            choir.Answer(lucky, false);
            Assert.That(entities.HasComponent<WGChoirMemberComponent>(lucky), Is.True, "the good side of the toss didn't join.");
            Assert.That(entities.System<Content.Shared.Roles.SharedRoleSystem>().MindHasRole<WGChoirRoleComponent>(mind), Is.True,
                "a member has no Choir role for admins to see.");

            var unlucky = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.EnsureComponent<WGChoirOfferComponent>(unlucky);
            choir.Answer(unlucky, true);
            Assert.That(entities.HasComponent<WGChoirMemberComponent>(unlucky), Is.False, "the bad side of the toss joined anyway.");
            Assert.That(entities.System<MobStateSystem>().IsDead(unlucky), Is.True, "the bad side of the toss didn't die.");
            Assert.That(entities.HasComponent<Content.Server._WG.Remade.Conversion.WGRemadeConvertingComponent>(unlucky), Is.True,
                "the bad side of the toss isn't turning Remade.");

            // Necrotoxin is no sure way in: the bad side of the toss withdraws the offer, the good side still joins.
            foreach (var abomination in new[] { true, false })
            {
                var shielded = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
                entities.EnsureComponent<WGChoirOfferComponent>(shielded);
                entities.EnsureComponent<Content.Server._WG.Remade.Counterplay.WGNecrotoxinProtectedComponent>(shielded);
                choir.Answer(shielded, abomination);
                Assert.That(entities.HasComponent<WGChoirMemberComponent>(shielded), Is.EqualTo(!abomination), "the toss didn't decide for a protected body.");
                Assert.That(entities.HasComponent<WGChoirOfferComponent>(shielded), Is.False, "a protected body kept the offer.");
                Assert.That(entities.System<MobStateSystem>().IsDead(shielded), Is.False, "a protected body died anyway.");
            }

            // A body that can never turn always joins, dosed or not.
            foreach (var dosed in new[] { false, true })
            {
                var cyborg = entities.SpawnAttachedTo("BorgChassisGeneric", map.GridCoords);
                entities.EnsureComponent<WGChoirOfferComponent>(cyborg);
                if (dosed)
                    entities.EnsureComponent<Content.Server._WG.Remade.Counterplay.WGNecrotoxinProtectedComponent>(cyborg);
                choir.Answer(cyborg, true);
                Assert.That(entities.HasComponent<WGChoirMemberComponent>(cyborg), Is.True, "a body that can't turn didn't join.");
                Assert.That(entities.System<MobStateSystem>().IsDead(cyborg), Is.False, "a body that can't turn died anyway.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A dead member gets up in the same body, hurt in the sector and whole on the Shard. They don't turn Remade or lose handcuffs.</summary>
    [Test]
    public async Task DeadMembersRise([Values] bool home)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var players = server.ResolveDependency<IPlayerManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var choir = entities.System<WGChoirSystem>();
        var mobState = entities.System<MobStateSystem>();
        var scenario = new WolfmedScenario(entities);

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            scenario.SetAir(map.MapUid, true);
            if (home)
                entities.EnsureComponent<WGChoirHomeComponent>(map.MapUid);

            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = entities.System<Content.Shared.Mind.SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(players.Sessions.Single().UserId), mob);
            choir.Join(mob);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            entities.System<WolfmedLifeSystem>().Kill(mob);
            var cuffs = entities.SpawnAttachedTo("Handcuffs", map.GridCoords);
            Assert.That(entities.System<SharedCuffableSystem>().TryAddNewCuffs(mob, mob, cuffs), Is.True, "the cuffs didn't go on.");
        });
        await pair.RunSeconds(1f);

        var member = entities.GetComponent<WGChoirMemberComponent>(mob);
        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsDead(mob), Is.True, "the fixture never died.");
            Assert.That(entities.System<WGRemadeConversionSystem>().TryStartConversion(mob), Is.False,
                "a dead member can still be turned Remade.");
            Assert.That(member.FellAt, Is.Not.Null, "the song didn't notice the death.");
            Assert.That(member.NextRise - member.FellAt, Is.EqualTo(WGChoirSystem.RiseAfter));
            member.NextRise = timing.CurTime;
        });
        await pair.RunSeconds(1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsAlive(mob), Is.True, "a dead member never got up.");
            Assert.That(players.Sessions.Single().AttachedEntity, Is.EqualTo(mob), "the player isn't in the body that rose.");
            Assert.That(entities.HasComponent<WGChoirMemberComponent>(mob), Is.True, "rising took them out of the Choir.");
            Assert.That(entities.HasComponent<UnrevivableComponent>(mob), Is.True, "rising let medicine revive them.");
            Assert.That(entities.GetComponent<CuffableComponent>(mob).CuffedHandCount, Is.GreaterThan(0), "rising freed them of their handcuffs.");

            var hurt = entities.GetComponent<DamageableComponent>(mob).TotalDamage.Float();
            TestContext.Out.WriteLine($"home {home}: damage {hurt}, blood {scenario.Blood(mob)}, {scenario.State(mob)}, {scenario.Analyzer(mob)}");
            if (home)
                Assert.That(hurt, Is.LessThan(1f), "they didn't rise whole at home.");
            else
            {
                Assert.That(hurt, Is.GreaterThan(60f), "they rose barely hurt away from home.");
                Assert.That(scenario.Blood(mob), Is.LessThan(0.8f), "they rose with most of their blood.");
            }
        });

        // Badly hurt, but not raised only to drop again.
        await pair.RunSeconds(20f);
        await server.WaitAssertion(() =>
        {
            TestContext.Out.WriteLine($"later: blood {scenario.Blood(mob)}, {scenario.State(mob)}, {scenario.Analyzer(mob)}");
            Assert.That(mobState.IsAlive(mob), Is.True, "a raised member went down again on their own.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A member too hurt to wake gets up as well. Under Wolfmed most of these never die, and would lie there for good.</summary>
    [Test]
    public async Task TooHurtToWakeTheyStillRise([Values("Blunt", "Slash", "Piercing", "blood")] string way)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var choir = entities.System<WGChoirSystem>();
        var mobState = entities.System<MobStateSystem>();
        var standing = entities.System<StandingStateSystem>();
        var scenario = new WolfmedScenario(entities);

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            scenario.SetAir(map.MapUid, true);
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = entities.System<Content.Shared.Mind.SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId), mob);
            choir.Join(mob);
        });
        await pair.RunSeconds(1f);
        await server.WaitPost(() => KnockOut(scenario, mob, way));
        await pair.RunSeconds(1f);

        var member = entities.GetComponent<WGChoirMemberComponent>(mob);
        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsDead(mob), Is.False, "they died at once, which is the other test.");
            Assert.That(scenario.State(mob), Is.EqualTo(WolfmedConsciousness.Unconscious), "the fixture isn't hurt enough.");
            Assert.That(member.FellAt, Is.Not.Null, "the song doesn't count somebody who can't wake.");
            Assert.That(member.Told, Is.EqualTo("wg-choir-fell"), "nobody told them they will get up.");
            member.NextRise = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsAlive(mob), Is.True, "a member too hurt to wake never got up.");
            Assert.That(scenario.Vitals(mob).TraumaLocked, Is.False, "the wounds that kept them down are still there.");
        });

        // Up, on their feet, and still so a while later.
        await pair.RunSeconds(20f);
        await server.WaitAssertion(() =>
        {
            Assert.That(scenario.State(mob), Is.EqualTo(WolfmedConsciousness.Up), scenario.Analyzer(mob));
            Assert.That(standing.IsDown(mob), Is.False, "they rose and can't stand.");
            Assert.That(member.FellAt, Is.Null, "the song still counts them as fallen.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A faint passes, and a drug or gas is somebody's doing, such as the surgeon's who cuts the song out. None of them starts the clock.</summary>
    [Test]
    public async Task FaintsAndAnaestheticsAreNoFall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var choir = entities.System<WGChoirSystem>();
        var scenario = new WolfmedScenario(entities);

        EntityUid faint = default, drugged = default, gassed = default;
        await server.WaitPost(() =>
        {
            scenario.SetAir(map.MapUid, true);
            faint = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            drugged = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            gassed = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<WolfmedPainReliefSystem>().AddDose(drugged, "overdose", WolfmedPainReliefTier.Strong, 0f, TimeSpan.FromSeconds(600), 1.5f);
        });
        await pair.RunSeconds(22f);
        await server.WaitAssertion(() =>
        {
            Assert.That(scenario.Consciousness.StartHeadBlow(faint), Is.True);
            KnockOut(scenario, gassed, "Blunt");
            foreach (var mob in new[] { faint, drugged, gassed })
            {
                scenario.Consciousness.Refresh(mob);
                Assert.That(scenario.State(mob), Is.EqualTo(WolfmedConsciousness.Unconscious), $"{scenario.Vitals(mob).Cause}");
            }

            Assert.That(choir.HasFallen(faint), Is.False, "a faint counts as a fall.");
            Assert.That(choir.HasFallen(drugged), Is.False, "a sedated patient counts as fallen.");
            Assert.That(choir.HasFallen(gassed), Is.True, "the fixture isn't hurt enough.");
            entities.System<SleepingSystem>().TrySleeping(gassed);
            Assert.That(choir.HasFallen(gassed), Is.False, "a patient put to sleep counts as fallen.");

            scenario.Life.Kill(gassed);
            Assert.That(choir.HasFallen(gassed), Is.True, "a dead patient doesn't.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Hurts somebody so much that they lie unconscious for good, all over the body as a fight does.</summary>
    private static void KnockOut(WolfmedScenario scenario, EntityUid mob, string way)
    {
        if (way == "blood")
        {
            scenario.SetBlood(mob, 0.01f);
            return;
        }

        TargetBodyPart[] parts = [TargetBodyPart.Torso, TargetBodyPart.LeftArm, TargetBodyPart.RightLeg, TargetBodyPart.Torso, TargetBodyPart.Head, TargetBodyPart.LeftLeg, TargetBodyPart.Torso, TargetBodyPart.RightArm];
        for (var i = 0; i < 20; i++)
        {
            scenario.Entities.System<DamageableSystem>().TryChangeDamage(mob, WolfmedScenario.Spec(way, 25f), ignoreResistances: true, targetPart: parts[i % parts.Length]);
        }

        scenario.Consciousness.Refresh(mob);
    }

    /// <summary>A member whose head is gone, or whose player is, stays dead; both would keep the song trying.</summary>
    [Test]
    public async Task HeadlessAndEmptyMembersStayDead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var players = server.ResolveDependency<IPlayerManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var choir = entities.System<WGChoirSystem>();
        var life = entities.System<WolfmedLifeSystem>();
        var mobState = entities.System<MobStateSystem>();

        EntityUid headless = default;
        EntityUid empty = default;
        await server.WaitPost(() =>
        {
            headless = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            empty = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = entities.System<Content.Shared.Mind.SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(players.Sessions.Single().UserId), headless);
            choir.Join(headless);
            choir.Join(empty);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            var brain = life.GetBrainOrgan(headless);
            Assert.That(brain, Is.Not.Null);
            entities.DeleteEntity(brain!.Value);
            life.Kill(headless);
            life.Kill(empty);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(choir.StaysDead(headless), Is.True, "a body with no brain is still in the song's reach.");
            Assert.That(choir.Members(), Is.Zero, "a member who can't come back still takes a place.");
            foreach (var body in new[] { headless, empty })
            {
                entities.GetComponent<WGChoirMemberComponent>(body).NextRise = timing.CurTime;
            }
        });
        await pair.RunSeconds(2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(mobState.IsDead(headless), Is.True, "a body with no brain got up.");
            Assert.That(mobState.IsDead(empty), Is.True, "a body with nobody to come back to it got up.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A member who went out as a ghost is asked back. If something keeps the body down as they say yes, they are asked again once it doesn't.</summary>
    [Test]
    public async Task AskedAgainOnceNothingKeepsThem()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var timing = server.ResolveDependency<IGameTiming>();
        var choir = entities.System<WGChoirSystem>();
        var minds = entities.System<Content.Shared.Mind.SharedMindSystem>();
        var mobState = entities.System<MobStateSystem>();

        EntityUid mob = default, mind = default;
        await server.WaitPost(() =>
        {
            entities.EnsureComponent<WGChoirHomeComponent>(map.MapUid);
            mob = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            mind = minds.CreateMind(session.UserId);
            minds.TransferTo(mind, mob);
            choir.Join(mob);
        });
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            entities.System<WolfmedLifeSystem>().Kill(mob);
            Assert.That(entities.System<GhostSystem>().OnGhostAttempt(mind, canReturnGlobal: true, forced: true), Is.True);
            Assert.That(session.AttachedEntity, Is.Not.EqualTo(mob));
        });
        await pair.RunSeconds(1f);
        await server.WaitPost(() => entities.GetComponent<WGChoirMemberComponent>(mob).NextRise = timing.CurTime);
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            var asked = CathedralReturnedTest.Questions(server, session);
            Assert.That(asked, Has.Count.EqualTo(1), "nobody asked the ghost.");
            entities.EnsureComponent<WGShroudedComponent>(mob);
            asked[0].HandleMessage(new WolfmedChoiceMessage(true));
            Assert.That(mobState.IsDead(mob), Is.True, "they got up from under the Shroud.");
        });
        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(CathedralReturnedTest.Questions(server, session), Is.Empty, "they are asked while the Shroud lies on their body.");
            entities.RemoveComponent<WGShroudedComponent>(mob);
        });
        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            var asked = CathedralReturnedTest.Questions(server, session);
            Assert.That(asked, Has.Count.EqualTo(1), "nobody asks them again once it is off.");
            asked[0].HandleMessage(new WolfmedChoiceMessage(true));
            Assert.That(mobState.IsAlive(mob), Is.True, "they said yes and stayed dead.");
            Assert.That(session.AttachedEntity, Is.EqualTo(mob), "the player isn't in the body that rose.");
        });

        await pair.CleanReturnAsync();
    }
}

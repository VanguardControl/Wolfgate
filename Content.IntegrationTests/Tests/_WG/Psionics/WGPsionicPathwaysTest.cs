#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Mono.Cloning;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Persistence;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Database;
using Content.Server.Materials;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cloning;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>A gift goes with the person and its pathways with their brain, so a new brain has every power to burn in again.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicPathwaysSystem))]
public sealed class WGPsionicPathwaysTest
{
    private const string Stasis = "WGPsionicStasis";
    private const string Fold = "WGPsionicFold";

    [Test]
    public async Task ACloneKnowsEveryPowerAndHasToBurnThemInAgain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var persistence = server.System<WGPsionicPersistenceSystem>();
        var minds = server.System<SharedMindSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human"), default);
        var profile = (await db.GetProfileIdsAsync(user.UserId))[0];

        await server.WaitAssertion(() =>
        {
            var session = server.PlayerMan.Sessions.First();
            var mind = minds.CreateMind(session.UserId, "Tester");
            var source = entMan.Spawn("MobHuman", map.MapCoords);
            minds.TransferTo(mind, source, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);
            var ent = psionics.MakePsion(source, 5, Stasis, Fold)!.Value;
            ent.Comp.Colour = Color.FromHex("#FF8800");
            persistence.SetCharacter(source, profile);

            var cloning = server.System<GeneticCloningSystem>();
            var record = cloning.CreateRecord(source, out var why);
            Assert.That(record, Is.Not.Null, why);

            // Whatever they learned after the scan is theirs as well.
            psionics.MakePsion(source, 6);
            var pod = entMan.Spawn("CloningPod", map.MapCoords);
            var cloner = entMan.GetComponent<CloningPodComponent>(pod);
            server.System<MaterialStorageSystem>().TryChangeMaterialAmount(pod, cloner.RequiredMaterial, 100000);
            entMan.DeleteEntity(source);
            Assert.That(cloning.TryCloning(pod, record!, cloner));
            var clone = cloner.BodyContainer.ContainedEntity!.Value;
            Assert.That(entMan.HasComponent<WGPsionComponent>(clone), Is.False, "nobody is in it yet, and it's an Esper.");

            minds.TransferTo(mind, clone, mind: mind.Comp);
            var psion = entMan.GetComponent<WGPsionComponent>(clone);
            Assert.Multiple(() =>
            {
                Assert.That(psion.Rank, Is.EqualTo(6), "they went back to what they were at the scan.");
                Assert.That((psion.Primary?.Id, psion.Secondary?.Id), Is.EqualTo((Stasis, Fold)));
                Assert.That(psion.Colour, Is.EqualTo(Color.FromHex("#FF8800")));
                Assert.That(entMan.GetComponent<WGPsionicCharacterComponent>(clone).ProfileId, Is.EqualTo(profile), "nothing would keep what they learn.");
                foreach (var id in psion.Powers)
                {
                    Assert.That(psion.Practice.ContainsKey(id), Is.EqualTo(WGPsionicPractice.Applies(server.ProtoMan.Index(id), server.ProtoMan)), id.Id);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheGiftGoesWithTheBrainAndANewBrainStartsOver()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var bodies = server.System<SharedBodySystem>();
        var life = server.System<WolfmedLifeSystem>();
        var minds = server.System<SharedMindSystem>();
        EntityUid first = default, second = default;
        Entity<MindComponent> mind = default;

        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            first = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            second = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var session = server.PlayerMan.Sessions.First();
            mind = minds.CreateMind(session.UserId, "Tester");
            minds.TransferTo(mind, first, mind: mind.Comp);
            minds.SetUserId(mind, session.UserId, mind.Comp);
            server.System<WGPsionicsSystem>().MakePsion(first, 4, Stasis, Fold);
        });
        await pair.RunTicksSync(server.Timing.TickRate);

        await server.WaitAssertion(() =>
        {
            var brain = life.GetBrainOrgan(first)!.Value.Owner;
            Assert.That(bodies.RemoveOrgan(brain));
            Assert.That(entMan.HasComponent<WGPsionComponent>(first), Is.False, "a body kept the gift without its brain.");

            Assert.That(bodies.InsertOrgan(Head(first), brain, "brain"));
            Assert.That(entMan.GetComponent<WGPsionComponent>(first).Practice, Is.Empty, "their own brain has to train.");

            // Another body, the same brain.
            Assert.That(bodies.RemoveOrgan(brain));
            Assert.That(bodies.RemoveOrgan(life.GetBrainOrgan(second)!.Value.Owner));
            Assert.That(bodies.InsertOrgan(Head(second), brain, "brain"));
            var moved = entMan.GetComponent<WGPsionComponent>(second);
            Assert.That((moved.Rank, moved.Practice.Count), Is.EqualTo((4, 0)), "the gift didn't go along with the brain.");

            // The first body, a new brain and the same person.
            Assert.That(bodies.InsertOrgan(Head(first), entMan.SpawnAttachedTo("OrganHumanBrain", map.GridCoords), "brain"));
            Assert.That(entMan.HasComponent<WGPsionComponent>(first), Is.False, "a new brain woke with nobody in it.");
            minds.TransferTo(mind, first, mind: mind.Comp);
            var fresh = entMan.GetComponent<WGPsionComponent>(first);
            Assert.That(fresh.Rank, Is.EqualTo(4));
            Assert.That(fresh.Practice.GetValueOrDefault("WGPsionicCatch"), Is.EqualTo(3), "a new brain came with the pathways in it.");
        });

        await pair.CleanReturnAsync();
        return;

        EntityUid Head(EntityUid body)
        {
            return bodies.GetBodyChildrenOfType(body, BodyPartType.Head).First().Id;
        }
    }
}

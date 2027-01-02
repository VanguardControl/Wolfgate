#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Wolfmed.Life;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What one of the Shard's people is made of. There are up to 170 of them, so each counts many times over.</summary>
[TestFixture]
public sealed class CathedralBodiesTest
{
    [TestCase("WGMobPilgrim", 20)]
    [TestCase("WGMobBeadleBody", 20)]
    public async Task IsLight(string proto, int most)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var ent = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var before = ent.GetEntities().ToHashSet();
            var body = ent.SpawnAttachedTo(proto, map.GridCoords);
            var made = ent.GetEntities().Where(one => !before.Contains(one)).ToList();
            var kinds = made.GroupBy(one => ent.GetComponent<MetaDataComponent>(one).EntityPrototype?.ID ?? ent.GetComponent<MetaDataComponent>(one).EntityName)
                .Select(group => $"{group.Count()} {group.Key}");
            TestContext.Out.WriteLine($"{proto}: {made.Count}: {string.Join(", ", kinds)}");
            Assert.That(made, Has.Count.LessThanOrEqualTo(most), string.Join(", ", kinds));
            Assert.That(ent.System<WolfmedLifeSystem>().HasBrain(body), "it has to be able to die");
            Assert.That(ent.System<MobStateSystem>().IsAlive(body));
            Assert.That(ent.HasComponent<BreathingImmunityComponent>(body), "it has no lungs, and would choke wherever somebody is near");
            ent.DeleteEntity(body);
        });
        await pair.CleanReturnAsync();
    }
}

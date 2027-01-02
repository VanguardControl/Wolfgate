#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Progression;
using Content.Shared._WG.Psionics;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>A power somebody chooses burns until they have trained it. One an admin gives them doesn't.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicPracticeSystem))]
public sealed class WGPsionicPracticeTest
{
    private const string Fold = "WGPsionicFold";
    private const string Stasis = "WGPsionicStasis";
    private const string Catch = "WGPsionicCatch";
    private const string Keep = "WGPsionicKeep";

    [Test]
    public async Task ANewPowerBurnsUntilItIsTrained()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var psionics = server.System<WGPsionicsSystem>();
        var shrines = server.System<WGPsionicShrineSystem>();

        await server.WaitAssertion(() =>
        {
            var given = psionics.MakePsion(server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords), 6, Stasis, Fold)!.Value;
            Assert.That(given.Comp.Practice, Is.Empty, "an Esper an admin made has to train.");

            var ent = psionics.MakePsion(server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords), 1)!.Value;
            var psion = ent.Comp;
            Assert.That(shrines.Chosen(ent, Stasis, false));
            Assert.That(psion.Practice.GetValueOrDefault(Catch), Is.EqualTo(3), "a power they just chose is already trained.");
            Assert.That(psion.Practice.Keys.Select(p => p.Id), Is.EquivalentTo(new[] { Catch, Keep }), "something other than the new powers has to be trained.");

            void Use(int strain, int left, string why)
            {
                psionics.SetHolds(ent, 2);
                Assert.That(psionics.TryCast(ent, Catch, null, null), "Catch was refused.");
                Assert.That((psion.Strain, psion.Practice.GetValueOrDefault(Catch)), Is.EqualTo((strain, left)), why);
            }

            Use(1, 2, "the first use didn't burn and teach.");
            Use(2, 2, "a second use straight after should burn and teach nothing.");
            Use(2, 2, "practice went past the second grade of strain.");
            Assert.That(psion.BurnoutRemaining, Is.Zero);

            psion.PracticeNext.Clear();
            Use(2, 1, "a rested use taught nothing.");
            psion.PracticeNext.Clear();
            Use(2, 0, "the last use didn't train it.");
            psion.Strain = 0;
            Use(0, 0, "a trained power still burns.");

            // A deeper rank brings the next power new, and leaves the trained one alone.
            shrines.RankUp(ent);
            Assert.That(psion.Practice.ContainsKey(Catch), Is.False);
            Assert.That(psion.Practice.ContainsKey("WGPsionicBarrier"), "the next power along came trained.");

            // Letting the path go lets its training go. A path taken up again is new again.
            Assert.That(shrines.Release(ent, Stasis, new WGPsionicPathPlace()));
            Assert.That(psion.Practice, Is.Empty);
            Assert.That(shrines.Chosen(ent, Stasis, false));
            Assert.That(psion.Practice.ContainsKey(Catch));
        });

        await pair.CleanReturnAsync();
    }
}

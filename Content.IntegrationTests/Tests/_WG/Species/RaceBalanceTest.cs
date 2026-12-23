#nullable enable
using System.Collections.Generic;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>How hard a moth burns, and the passive healing the guide pages state.</summary>
[TestFixture]
public sealed class RaceBalanceTest
{
    [Test]
    public async Task MothBurnsThreeTimesAsHard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            FixedPoint2 Burn(EntProtoId mob)
            {
                Assert.That(server.ProtoMan.Index(mob)
                    .TryComp<FlammableComponent>(out var flammable, server.EntMan.ComponentFactory), Is.True, mob.Id);
                return flammable!.Damage.GetTotal();
            }

            Assert.That(Burn("MobMoth"), Is.EqualTo(FixedPoint2.New(1.5f)));
            Assert.That(Burn("MobHuman"), Is.EqualTo(FixedPoint2.New(0.5f)));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>SlimePerson.md and Vox.md state these numbers: change them together.</summary>
    [TestCase("MobSlimePerson", 0.14f, 0.14f, 0f, 65)]
    [TestCase("MobVox", 0.07f, 0.07f, 0.2f, 20)]
    public async Task PassiveHealingMatchesTheGuide(string mob, float brute, float heat, float poison, int cap)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>(mob)
                .TryComp<PassiveDamageComponent>(out var passive, server.EntMan.ComponentFactory), Is.True);
            var damage = passive!.Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(damage["Blunt"] + damage["Slash"] + damage["Piercing"], Is.EqualTo(FixedPoint2.New(-brute)));
                Assert.That(damage["Heat"], Is.EqualTo(FixedPoint2.New(-heat)));
                Assert.That(damage.GetValueOrDefault("Poison"), Is.EqualTo(FixedPoint2.New(-poison)));
                Assert.That(passive.DamageCap, Is.EqualTo(FixedPoint2.New(cap)));
                Assert.That(passive.AllowedStates, Is.EquivalentTo(new[] { MobState.Alive }));
            });
        });
        await pair.CleanReturnAsync();
    }
}

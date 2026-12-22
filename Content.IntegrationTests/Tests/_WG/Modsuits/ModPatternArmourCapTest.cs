using System.Linq;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared.Armor;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Modsuits;

/// <summary>Modsuits compete on tools and storage, so no part of any plate may stop more than a fifth of any damage.</summary>
[TestFixture]
[TestOf(typeof(ModPatternPrototype))]
public sealed class ModPatternArmourCapTest
{
    /// <summary>Emergency response suits, which have no plating to learn and leave with the control units.</summary>
    private static readonly string[] Retired = { "Responsory", "Apocryphal", "Inquisitory" };

    [Test]
    public async Task PartsStayUnderTheCap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ProtoMan;
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var pattern in protoMan.EnumeratePrototypes<ModPatternPrototype>())
                {
                    if (Retired.Any(name => pattern.ID.Contains(name)))
                        continue;

                    foreach (var part in pattern.Parts.Values)
                    {
                        if (!protoMan.Index(part).TryGetComponent<ArmorComponent>(out var armor, factory))
                            continue;

                        foreach (var (type, coefficient) in armor.Modifiers.Coefficients)
                        {
                            Assert.That(coefficient, Is.GreaterThanOrEqualTo(ModArmorModuleSystem.LowestCoefficient),
                                $"{pattern.ID}: {part} stops too much {type}");
                        }
                    }
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}

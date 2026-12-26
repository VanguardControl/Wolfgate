#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.MedicalAlerts;

/// <summary>A tracking implant's call names the wearer's species, never its prototype id.</summary>
[TestFixture]
[TestOf(typeof(TriggerSystem))]
public sealed class CalloutSpeciesTest : GameTest
{
    [Test]
    public async Task CalloutNamesEverySpecies()
    {
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            var trigger = SEntMan.System<TriggerSystem>();
            Assert.Multiple(() =>
            {
                foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(s => s.RoundStart))
                {
                    var body = SEntMan.SpawnAttachedTo(species.Prototype, map.GridCoords);
                    var name = loc.GetString(species.Name);
                    var callout = trigger.WGCalloutSpecies(body);
                    Assert.That(callout, Is.EqualTo($" ({name})"), species.ID);
                    if (name != species.ID)
                        Assert.That(callout, Is.Not.EqualTo($" ({species.ID})"));
                    SEntMan.DeleteEntity(body);
                }
            });
        });
    }

    /// <summary>A custom species name shows in the call.</summary>
    [Test]
    public async Task CalloutUsesTheCustomName()
    {
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            SEntMan.GetComponent<HumanoidAppearanceComponent>(body).CustomSpeciesName = "Moon Wolf";
            Assert.That(SEntMan.System<TriggerSystem>().WGCalloutSpecies(body), Is.EqualTo(" (Moon Wolf)"));
        });
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Planets;
using Content.Server._WG.RaceShadekin;
using Content.Shared._HL.Traits.Physical;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.PlanetCities;
using Content.Shared._WG.Traits.Effects;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Traits;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>Every Shadekin heals in real darkness, one lamp or open daylight stops it, and the Extreme trait doubles it.</summary>
[TestFixture]
[TestOf(typeof(WGShadekinShadeSystem))]
public sealed class DarkHealingTest : WolfmedGameTest
{
    private static readonly ProtoId<TraitPrototype> Extreme = "ExtremeShadekinRegeneration";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGShadekinTestTube
  components:
  - type: PointLight
    radius: 10
    energy: 0.8
";

    private float Hurt(EntityUid body) => SEntMan.GetComponent<DamageableComponent>(body).TotalDamage.Float();

    private ShadekinState State(EntityUid body) => SEntMan.GetComponent<ShadekinComponent>(body).CurrentState;

    [Test]
    public async Task OneLampStopsTheHealing()
    {
        var map = await CreateTestMap();
        EntityUid body = default, torso = default, bruise = default, lamp = default;

        await Server.WaitAssertion(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            lamp = SEntMan.SpawnAttachedTo("WGShadekinTestTube", map.GridCoords.Offset(new Vector2(4f, 0f)));
            torso = SEntMan.System<SharedBodySystem>().GetBodyChildren(body)
                .Single(part => part.Component.PartType == BodyPartType.Torso).Id;
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 8 } };
            Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body, torso, hit, null, ignoreResistances: true), Is.True);
            bruise = SEntMan.System<WoundSystem>().CreateOrMergeWound(torso, "BluntWound", 1)!.Value;
        });
        await RunSeconds(2);

        var before = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(State(body), Is.EqualTo(ShadekinState.Low), "a light tube four tiles away is darkness");
            before = Hurt(body);
        });
        await RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hurt(body), Is.EqualTo(before).Within(0.5f), "healed under a lamp");
            SEntMan.DeleteEntity(lamp);
        });
        await RunSeconds(40);

        await Server.WaitAssertion(() =>
        {
            Assert.That(State(body), Is.EqualTo(ShadekinState.Dark));
            Assert.That(Hurt(body), Is.LessThan(before / 2f), "the dark healed nothing");
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(torso).Any(wound => wound.Owner == bruise), Is.False, "the bruise stayed open");
        });
    }

    [Test]
    public async Task OpenDaylightIsAnnoying()
    {
        var map = await CreateTestMap();
        EntityUid body = default;
        Entity<LightCycleComponent> cycle = default;

        await Server.WaitAssertion(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            SEntMan.System<SharedMapSystem>().SetAmbientLight(map.MapId, Color.White);
            SEntMan.EnsureComponent<WGPlanetCityGridComponent>(map.Grid.Owner);
            cycle = (map.MapUid, SEntMan.EnsureComponent<LightCycleComponent>(map.MapUid));
            cycle.Comp.OriginalColor = Color.White;
            SetHour(true);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(State(body), Is.EqualTo(ShadekinState.Annoying), "noon outdoors is darkness");
            SetHour(false);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(State(body), Is.EqualTo(ShadekinState.Dark), "the night outdoors is lit"));
        return;

        // Moves the world's clock to its brightest or its darkest.
        void SetHour(bool day)
        {
            var seconds = (float) cycle.Comp.Duration.TotalSeconds;
            var hours = Enumerable.Range(0, 48).Select(step => seconds * step / 48f)
                .OrderBy(time => SharedLightCycleSystem.CalculateLightLevel(cycle.Comp, time)).ToList();
            var clock = SEntMan.System<WGPlanetWeatherSystem>().CycleTime(map.MapUid, cycle.Comp) - cycle.Comp.Offset;
            SEntMan.System<SharedLightCycleSystem>().SetOffset(cycle, TimeSpan.FromSeconds(day ? hours[^1] : hours[0]) - clock);
        }
    }

    [Test]
    public async Task ExtremeReplacesTheRacesOwn()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            Assert.That(SEntMan.GetComponent<ShadekinRegenerationComponent>(body).HealPerSecond, Is.EqualTo(0.18f).Within(0.001f));

            var trait = SProtoMan.Index(Extreme);
            Assert.That(trait.Cost, Is.EqualTo(3));
            foreach (var effect in trait.Effects)
            {
                effect.Apply(new TraitEffectContext
                {
                    Player = body,
                    EntMan = SEntMan,
                    CompFactory = SEntMan.ComponentFactory,
                    Transform = SEntMan.GetComponent<TransformComponent>(body),
                });
            }

            var stronger = SEntMan.GetComponent<ShadekinRegenerationComponent>(body);
            Assert.That(stronger.HealPerSecond, Is.EqualTo(0.36f).Within(0.001f));
            Assert.That(stronger.HealTypes.Select(type => type.Id), Is.SupersetOf(new List<string> { "Blunt", "Caustic", "Poison" }));
        });
    }
}

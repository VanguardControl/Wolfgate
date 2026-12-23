#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Planets;
using Content.Server._WG.RaceShadekin;
using Content.Server._WG.RaceShadekin.SnuffLamp;
using Content.Server.Atmos.Components;
using Content.Server.Cloning;
using Content.Server.Materials;
using Content.Shared._HL.Traits.Physical;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.PlanetCities;
using Content.Shared._WG.Traits.Effects;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cloning;
using Content.Shared.Damage;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Traits;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceShadekin;

/// <summary>Every Shadekin heals in real darkness, one lamp or open daylight stops it, and the Extreme trait doubles it.</summary>
[TestFixture]
[TestOf(typeof(WGShadekinShadeSystem))]
public sealed class DarkHealingTest : WolfmedGameTest
{
    /// <summary>One test gives the player a mind.</summary>
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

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

    /// <summary>A hurt Shadekin in the dark, with a bruise on its torso.</summary>
    private async Task<(EntityUid Body, EntityUid Torso, EntityUid Bruise)> HurtInTheDark(TestMapData map)
    {
        EntityUid body = default, torso = default, bruise = default;
        await Server.WaitAssertion(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            SEntMan.RemoveComponent<BarotraumaComponent>(body); // a locker spawns without air
            torso = SEntMan.System<SharedBodySystem>().GetBodyChildren(body)
                .Single(part => part.Component.PartType == BodyPartType.Torso).Id;
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 8 } };
            Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body, torso, hit, null, ignoreResistances: true), Is.True);
            bruise = SEntMan.System<WoundSystem>().CreateOrMergeWound(torso, "BluntWound", 1)!.Value;
        });
        return (body, torso, bruise);
    }

    [Test]
    public async Task TheDeadDontHeal()
    {
        var map = await CreateTestMap();
        var (body, torso, bruise) = await HurtInTheDark(map);
        await Server.WaitAssertion(() =>
        {
            var bodies = SEntMan.System<SharedBodySystem>();
            var brain = bodies.GetBodyOrgans(body).Single(organ => organ.Component.SlotId == "brain").Id;
            Assert.That(bodies.RemoveOrgan(brain), Is.True);
            Assert.That(SEntMan.System<MobStateSystem>().IsDead(body), Is.True);
        });
        await RunSeconds(2);

        var before = 0f;
        var severity = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(State(body), Is.EqualTo(ShadekinState.Dark));
            before = Hurt(body);
            severity = SEntMan.GetComponent<WoundComponent>(bruise).Severity.Float();
            Assert.That(before, Is.GreaterThan(4f));
        });
        await RunSeconds(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hurt(body), Is.GreaterThanOrEqualTo(before - 0.1f), "a corpse healed");
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(torso).Any(wound => wound.Owner == bruise), Is.True, "a corpse's bruise closed");
            Assert.That(SEntMan.GetComponent<WoundComponent>(bruise).Severity.Float(), Is.GreaterThanOrEqualTo(severity - 0.1f));
        });
    }

    [Test]
    public async Task ALockerIsNotTheDark()
    {
        var map = await CreateTestMap();
        var (body, _, _) = await HurtInTheDark(map);
        var before = 0f;
        var stored = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            var locker = SEntMan.SpawnAttachedTo("LockerSteel", map.GridCoords);
            SEntMan.SpawnAttachedTo("WGShadekinTestTube", map.GridCoords);
            Assert.That(SEntMan.System<SharedEntityStorageSystem>().Insert(body, locker), Is.True);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(State(body), Is.EqualTo(ShadekinState.Dark), "Precondition: no light gets into a locker.");
            before = Hurt(body);
            stored = SEntMan.GetComponent<WGSnuffLampComponent>(body).Stored;
        });
        await RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hurt(body), Is.GreaterThanOrEqualTo(before - 0.1f), "healed in a locker");
            Assert.That(SEntMan.GetComponent<WGSnuffLampComponent>(body).Stored, Is.EqualTo(stored), "gained charges in a locker");
        });
    }

    /// <summary>The pod that clones a body straight from the scanner carries the trait's healing over, on top of the race's own.</summary>
    [Test]
    public async Task ACloneKeepsTheExtremeHealing()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobShadekin", map.GridCoords);
            ApplyExtreme(body);

            var minds = SEntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(Pair.Player!.UserId, "Dusk");
            minds.TransferTo(mind, body, mind: mind.Comp);
            minds.SetUserId(mind, Pair.Player.UserId, mind.Comp);

            var pod = SEntMan.SpawnAttachedTo("CloningPod", map.GridCoords);
            var podComp = SEntMan.GetComponent<CloningPodComponent>(pod);
            SEntMan.System<MaterialStorageSystem>().TryChangeMaterialAmount(pod, podComp.RequiredMaterial, 100000);
            Assert.That(SEntMan.System<CloningSystem>().TryCloning(pod, body, mind, podComp), Is.True);

            var clone = podComp.BodyContainer.ContainedEntity;
            Assert.That(clone, Is.Not.Null, "the pod holds no clone");
            var healing = SEntMan.GetComponent<ShadekinRegenerationComponent>(clone!.Value);
            Assert.That(healing.HealPerSecond, Is.EqualTo(0.36f).Within(0.001f));
            Assert.That(healing.HealTypes.Select(type => type.Id), Does.Contain("Poison"));

            SEntMan.DeleteEntity(clone.Value);
            SEntMan.DeleteEntity(pod);
            SEntMan.DeleteEntity(mind);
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
            cycle.Comp!.OriginalColor = Color.White;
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
            var seconds = (float) cycle.Comp!.Duration.TotalSeconds;
            var hours = Enumerable.Range(0, 48).Select(step => seconds * step / 48f)
                .OrderBy(time => SharedLightCycleSystem.CalculateLightLevel(cycle.Comp!, time)).ToList();
            var clock = SEntMan.System<WGPlanetWeatherSystem>().CycleTime(map.MapUid, cycle.Comp!) - cycle.Comp!.Offset;
            SEntMan.System<SharedLightCycleSystem>().SetOffset(cycle, TimeSpan.FromSeconds(day ? hours[^1] : hours[0]) - clock);
        }
    }

    private void ApplyExtreme(EntityUid body)
    {
        foreach (var effect in SProtoMan.Index(Extreme).Effects)
        {
            effect.Apply(new TraitEffectContext
            {
                Player = body,
                EntMan = SEntMan,
                CompFactory = SEntMan.ComponentFactory,
                Transform = SEntMan.GetComponent<TransformComponent>(body),
            });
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

            Assert.That(SProtoMan.Index(Extreme).Cost, Is.EqualTo(3));
            ApplyExtreme(body);
            var stronger = SEntMan.GetComponent<ShadekinRegenerationComponent>(body);
            Assert.That(stronger.HealPerSecond, Is.EqualTo(0.36f).Within(0.001f));
            Assert.That(stronger.HealTypes.Select(type => type.Id), Is.SupersetOf(new List<string> { "Blunt", "Caustic", "Poison" }));
        });
    }
}

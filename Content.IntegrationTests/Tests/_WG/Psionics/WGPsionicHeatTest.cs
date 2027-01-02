using System.Numerics;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Heat;
using Content.Server._WG.Psionics.Perception;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Heat;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Content.IntegrationTests.Pair;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Thermal Exchange between anything: what goes in is what came out, and depth decides how much and with whom.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicHeatSystem))]
public sealed class WGPsionicHeatTest
{
    private const string Power = WGPsionics.Exchange;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGHeatTestBody
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape: !type:PhysShapeCircle
          radius: 0.35
        density: 185
  - type: Temperature
    currentTemperature: 310
    specificHeat: 42

- type: entity
  id: WGHeatTestMachine
";

    /// <summary>A stage of a few tiles with a level 6 Esper on it.</summary>
    private static async Task<(EntityUid Map, Entity<WGPsionComponent> Psion, EntityCoordinates At)> Stage(TestPair pair, int rank)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        Entity<WGPsionComponent> psion = default;
        var at = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
        await server.WaitPost(() =>
        {
            for (var x = -1; x < 4; x++)
                server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var user = server.EntMan.SpawnAttachedTo("MobHuman", at);
            var psionics = server.System<WGPsionicsSystem>();
            psion = psionics.MakePsion(user, rank, "WGPsionicKinesis").Value;
            psionics.SetHolds(psion, 3);
        });
        return (map.MapUid, psion, at);
    }

    [Test]
    public async Task HeatGoesFromOneBodyIntoAnother()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (map, psion, at) = await Stage(pair, 6);
        await server.WaitAssertion(() =>
        {
            var psionics = server.System<WGPsionicsSystem>();
            var temperature = server.System<TemperatureSystem>();
            var source = entities.SpawnAttachedTo("WGHeatTestBody", at.Offset(new Vector2(1, 0)));
            var sink = entities.SpawnAttachedTo("WGHeatTestBody", at.Offset(new Vector2(2, 0)));
            var from = entities.GetComponent<TemperatureComponent>(source);
            var to = entities.GetComponent<TemperatureComponent>(sink);
            var capacity = temperature.GetHeatCapacity(source, from);
            var holds = psion.Comp.Holds;

            Assert.That(psionics.TryCast(psion, Power, source, null));
            Assert.That(psion.Comp.Holds, Is.EqualTo(holds - 1), "Taking heat costs one Hold.");
            var carried = entities.GetComponent<WGPsionicCarriedHeatComponent>(psion).Joules;
            Assert.That(carried, Is.EqualTo(60000).Within(5));
            Assert.That((310f - from.CurrentTemperature) * capacity, Is.EqualTo(carried).Within(50));

            Assert.That(psionics.TryCast(psion, Power, sink, null));
            Assert.That(psion.Comp.Holds, Is.EqualTo(holds - 1), "Putting it down is free.");
            Assert.That((to.CurrentTemperature - 310f) * capacity, Is.EqualTo(carried).Within(50));
            Assert.That(entities.HasComponent<WGPsionicCarriedHeatComponent>(psion), Is.False);
            entities.DeleteEntity(map);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DepthDecidesWhatCanBeReached()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (map, psion, at) = await Stage(pair, 2);
        await server.WaitAssertion(() =>
        {
            var psionics = server.System<WGPsionicsSystem>();
            var thing = entities.SpawnAttachedTo("WGHeatTestBody", at.Offset(new Vector2(1, 0)));
            var person = entities.SpawnAttachedTo("MobHuman", at.Offset(new Vector2(2, 0)));
            Assert.That(psionics.TryCast(psion, Power, thing, null), Is.False, "Level 2 only knows the bench.");

            var deeper = psionics.MakePsion(psion, 3, "WGPsionicKinesis").Value;
            psionics.SetHolds(deeper, 3);
            Assert.That(psionics.TryCast(deeper, Power, person, null), Is.False, "Level 3 took heat from somebody living.");
            Assert.That(psionics.TryCast(deeper, Power, thing, null));
            Assert.That(entities.GetComponent<WGPsionicCarriedHeatComponent>(deeper).Joules, Is.EqualTo(20000).Within(5));
            Assert.That(psionics.TryCast(deeper, Power, person, null), Is.False, "Level 3 put heat into somebody living.");

            deeper = psionics.MakePsion(psion, 4, "WGPsionicKinesis").Value;
            Assert.That(psionics.TryCast(deeper, Power, person, null));
            entities.DeleteEntity(map);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EnoughHeatBurstsATank()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (map, psion, at) = await Stage(pair, 6);
        EntityUid tank = default;
        await server.WaitAssertion(() =>
        {
            var psionics = server.System<WGPsionicsSystem>();
            tank = entities.SpawnAttachedTo("OxygenTankFilled", at.Offset(new Vector2(3, 0)));
            var comp = entities.GetComponent<GasTankComponent>(tank);
            for (var i = 0; i < 2; i++)
            {
                Assert.That(comp.Air.Pressure, Is.LessThan(comp.TankFragmentPressure));
                var source = entities.SpawnAttachedTo("WGHeatTestBody", at.Offset(new Vector2(1, 0)));
                Assert.That(psionics.TryCast(psion, Power, source, null));
                Assert.That(psionics.TryCast(psion, Power, tank, null));
                entities.DeleteEntity(source);
            }

            Assert.That(comp.Air.Pressure, Is.GreaterThan(comp.TankFragmentPressure));
        });
        await PoolManager.WaitUntil(server, () => entities.Deleted(tank), maxTicks: 120);
        await server.WaitPost(() => entities.DeleteEntity(map));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChemicalsWarmAndWhatIsKeptComesHome()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (map, psion, at) = await Stage(pair, 6);
        var before = 0f;
        await server.WaitAssertion(() =>
        {
            var psionics = server.System<WGPsionicsSystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();
            var source = entities.SpawnAttachedTo("WGHeatTestBody", at.Offset(new Vector2(1, 0)));
            var beaker = entities.SpawnAttachedTo("Beaker", at.Offset(new Vector2(2, 0)));
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out var liquid));
            solutions.TryAddReagent(soln.Value, "Water", 50, out _);
            var cold = liquid.Temperature;

            Assert.That(psionics.TryCast(psion, Power, source, null));
            Assert.That(psionics.TryCast(psion, Power, beaker, null));
            Assert.That(liquid.Temperature, Is.GreaterThan(cold));

            // A beaker is small. The rest is still in the air, and has nowhere to go but home.
            Assert.That(entities.HasComponent<WGPsionicCarriedHeatComponent>(psion));
            before = entities.GetComponent<TemperatureComponent>(psion).CurrentTemperature;
            entities.GetComponent<WGPsionicCarriedHeatComponent>(psion).Until = TimeSpan.Zero;
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGPsionicCarriedHeatComponent>(psion), Is.False);
            Assert.That(entities.GetComponent<TemperatureComponent>(psion).CurrentTemperature, Is.GreaterThan(before));
            entities.DeleteEntity(map);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ARunningMachineHasHeatToGive()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (map, psion, at) = await Stage(pair, 6);
        await server.WaitAssertion(() =>
        {
            var psionics = server.System<WGPsionicsSystem>();
            var machine = entities.SpawnAttachedTo("WGHeatTestMachine", at.Offset(new Vector2(1, 0)));
            var signature = server.System<WGFieldSignatureSystem>();
            Assert.That(psionics.TryCast(psion, Power, machine, null), Is.False, "Something cold and off in a vacuum gave heat.");
            signature.SetSource(machine, 10000f);
            Assert.That(psionics.TryCast(psion, Power, machine, null));
            Assert.That(entities.GetComponent<WGPsionicCarriedHeatComponent>(psion).Joules, Is.EqualTo(50000).Within(5));
            entities.RemoveComponent<WGPsionicCarriedHeatComponent>(psion);
            Assert.That(psionics.TryCast(psion, Power, machine, null), Is.False, "It gave the same heat twice.");
            entities.DeleteEntity(map);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public void LimitsKeepHeatBetweenTheEnds()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGPsionicHeatSystem.Limit(100f, 10f, 300f, 200f, 305f), Is.EqualTo(50f));
            Assert.That(WGPsionicHeatSystem.Limit(-100f, 10f, 205f, 200f, 305f), Is.EqualTo(-50f));
            Assert.That(WGPsionicHeatSystem.Limit(100f, 10f, 400f, 200f, 305f), Is.EqualTo(0f), "Already past the top.");
            Assert.That(WGPsionicHeatSystem.Limit(-100f, 0f, 300f, 200f, 305f), Is.EqualTo(0f), "Nothing to hold it.");
        });
    }
}

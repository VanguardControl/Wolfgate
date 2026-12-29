using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Focus;
using Content.Server._WG.Psionics.Keystones;
using Content.Server._WG.Psionics.Null;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Keystones;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The Lance: only a Moyo granted it has it, and it burns what stands in the line and nothing behind a wall.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicLanceSystem))]
public sealed class WGPsionicLanceTest
{
    private const string Hush = "WGPsionicHush";
    private static readonly ProtoId<WGPsionicPowerPrototype> Lance = WGPsionicLanceSystem.Power;

    [Test]
    public async Task OnlyAGrantedMoyoHasTheLance()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var nullSystem = server.System<WGNullSystem>();

        await server.WaitAssertion(() =>
        {
            var human = psionics.MakePsion(entMan.Spawn("MobHuman", new MapCoordinates(new Vector2(300f, 300f), map.MapId)), 6, Hush).Value;
            var moyo = psionics.MakePsion(entMan.Spawn("WGMobMoyo", new MapCoordinates(new Vector2(305f, 300f), map.MapId)), 6, Hush).Value;
            Assert.That(moyo.Comp.Powers, Does.Not.Contain(Lance), "a Moyo has the Lance without being granted it.");

            Assert.That(psionics.GrantKeystone(human, Lance));
            Assert.That(psionics.GrantKeystone(moyo, Lance));
            Assert.That(human.Comp.Powers, Does.Not.Contain(Lance), "a human was given the Lance.");
            Assert.That(moyo.Comp.Powers, Does.Contain(Lance), "a granted Moyo doesn't have the Lance.");
            Assert.That(moyo.Comp.Actions.ContainsKey(Lance.Id), "the Lance has no action behind it.");

            try
            {
                nullSystem.SetKeystoneAllowed(Lance, false);
                Assert.That(moyo.Comp.Powers, Does.Not.Contain(Lance), "Null held the Lance back and the Moyo kept it.");
                nullSystem.SetKeystoneAllowed(Lance, true);
                Assert.That(moyo.Comp.Powers, Does.Contain(Lance), "Null let the Lance go and the Moyo didn't get it back.");
            }
            finally
            {
                nullSystem.SetKeystoneAllowed(Lance, true);
            }

            entMan.DeleteEntity(human);
            entMan.DeleteEntity(moyo);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheLanceBurnsTheLineAndStopsAtAWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var focus = server.System<WGPsionicFocusSystem>();
        var moyo = EntityUid.Invalid;
        var victim = EntityUid.Invalid;
        var hidden = EntityUid.Invalid;
        WGPsionComponent psion = default!;

        await server.WaitAssertion(() =>
        {
            // Out in the open, where the map's air is: a grid made here would be a vacuum, and the cold would hurt.
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            moyo = entMan.Spawn("WGMobMoyo", At(map, 1.5f));
            victim = entMan.Spawn("MobHuman", At(map, 3.5f));
            entMan.Spawn("WallSolid", At(map, 5.5f));
            hidden = entMan.Spawn("MobHuman", At(map, 7.5f));

            var ent = psionics.MakePsion(moyo, 6, Hush).Value;
            psion = ent.Comp;
            Assert.That(psionics.GrantKeystone(ent, Lance));
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, Lance, null, server.System<SharedTransformSystem>().ToCoordinates(At(map, 5.5f))),
                "the Lance couldn't be used at a wall in plain sight.");

            // Keep Null's answer to a capstone from breaking the focus during the test.
            psion.Attention = 0f;
            Assert.That(psion.Holds, Is.Zero, "the Lance should take the full hex.");
            Assert.That(focus.IsFocused(moyo, Lance), "the Lance isn't held.");
            Assert.That(entMan.TryGetComponent<WGPsionicLanceBeamComponent>(moyo, out var beam), "nobody can see the Lance.");
            Assert.That(beam!.Colour, Is.EqualTo(psion.Colour));
        });

        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(Heat(entMan, victim), Is.GreaterThan(0f), "the Lance didn't burn who stood in the line.");
            Assert.That(Heat(entMan, hidden), Is.Zero, "the Lance burned through a wall.");
            Assert.That(Heat(entMan, moyo), Is.Zero, "the Lance burned the Moyo.");
            var beam = entMan.GetComponent<WGPsionicLanceBeamComponent>(moyo);
            var end = At(map, 5f).Position;
            Assert.That(Vector2.Distance(beam.End, end), Is.LessThan(0.15f), $"the line ended at {beam.End}, not at the wall's face.");

            Assert.That(focus.End(moyo), "the Lance couldn't be let go.");
            Assert.That(entMan.HasComponent<WGPsionicLanceBeamComponent>(moyo), Is.False, "the light outlived the Lance.");
            Assert.That(entMan.HasComponent<WGPsionicLancingComponent>(moyo), Is.False);
        });

        var before = 0f;
        await server.WaitPost(() => before = Heat(entMan, victim));
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(Heat(entMan, victim), Is.EqualTo(before), "the Lance burned after it was let go.");
            entMan.DeleteEntity(moyo);
            entMan.DeleteEntity(victim);
            entMan.DeleteEntity(hidden);
        });

        await pair.CleanReturnAsync();
    }

    private static MapCoordinates At(TestMapData map, float x)
    {
        return new MapCoordinates(new Vector2(500f + x, 500.5f), map.MapId);
    }

    private static float Heat(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<DamageableComponent>(uid).Damage.DamageDict.TryGetValue("Heat", out var heat) ? heat.Float() : 0f;
    }
}

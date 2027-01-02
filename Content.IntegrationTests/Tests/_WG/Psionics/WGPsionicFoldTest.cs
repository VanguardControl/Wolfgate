using System.Numerics;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Fold;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Fold;
using Content.Shared.Actions;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Fold: Blink stops short of glass, Entangle is free and Swap trades places, Exile needs stillness, Gate needs a Seam.</summary>
[TestFixture]
[TestOf(typeof(WGPsionicFoldSystem))]
public sealed class WGPsionicFoldTest
{
    private const string Fold = "WGPsionicFold";

    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, TestMapData Map)> Start(int length)
    {
        var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        await pair.Server.WaitPost(() =>
        {
            pair.Server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            var maps = pair.Server.System<SharedMapSystem>();
            for (var x = 0; x < length; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
        });
        return (pair, map);
    }

    private static Vector2 Local(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<TransformComponent>(uid).LocalPosition;
    }

    [Test]
    public async Task FetchBringsSomebodyWhoIsDownAndGlassOnlyKeepsInTheWell()
    {
        var (pair, map) = await Start(20);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var standing = server.System<StandingStateSystem>();
        var grid = map.Grid.Owner;
        EntityUid mob = default, friend = default, window = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            friend = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(12.5f, 0.5f)));
            var ent = psionics.MakePsion(mob, 1, Fold).Value;
            psionics.SetHolds(ent, 2);
            Assert.That(psionics.TryCast(ent, "WGPsionicFetch", friend, null), Is.False, "Fetch took somebody on their feet.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "a refused Fetch wasn't refunded.");

            Assert.That(standing.Down(friend), "they wouldn't lie down.");
            Assert.That(psionics.TryCast(ent, "WGPsionicFetch", friend, null), "Fetch refused somebody lying down in the open.");
            Assert.That(ent.Comp.Holds, Is.Zero);
            Assert.That(Vector2.Distance(Local(entMan, mob), Local(entMan, friend)), Is.LessThan(1.2f), "they aren't at the Esper's side.");
            Assert.That(entMan.GetComponent<TransformComponent>(friend).ParentUid, Is.EqualTo(grid));

            server.System<SharedTransformSystem>().SetCoordinates(friend, new EntityCoordinates(grid, new Vector2(12.5f, 0.5f)));
            window = entMan.SpawnAttachedTo("Window", new EntityCoordinates(grid, new Vector2(6.5f, 0.5f)));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 5f));
        await server.WaitAssertion(() =>
        {
            Entity<WGPsionComponent> ent = (mob, entMan.GetComponent<WGPsionComponent>(mob));
            psionics.SetHolds(ent, 2);
            standing.Down(friend);
            Assert.That(psionics.TryCast(ent, "WGPsionicFetch", friend, null), Is.False, "somebody only resting was taken through a window.");

            server.System<MobStateSystem>().ChangeMobState(friend, MobState.Dead);
            Assert.That(psionics.TryCast(ent, "WGPsionicFetch", friend, null), "a window kept a body in.");
            Assert.That(Local(entMan, friend).X, Is.LessThan(3f));
            entMan.DeleteEntity(window);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BlinkLandsOnTheSpotAndStopsShortOfGlass()
    {
        var (pair, map) = await Start(12);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var grid = map.Grid.Owner;

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            entMan.SpawnAttachedTo("Window", new EntityCoordinates(grid, new Vector2(8.5f, 0.5f)));
            var ent = psionics.MakePsion(mob, 6, Fold).Value;
            psionics.SetHolds(ent, 3);

            Assert.That(psionics.TryCast(ent, "WGPsionicBlink", null, new EntityCoordinates(grid, new Vector2(4.5f, 0.5f))),
                "Blink to open floor was refused.");
            Assert.That(Vector2.Distance(Local(entMan, mob), new Vector2(4.5f, 0.5f)), Is.LessThan(0.1f), "Blink didn't land on the spot.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2));

            Assert.That(psionics.TryCast(ent, "WGPsionicBlink", null, new EntityCoordinates(grid, new Vector2(10.5f, 0.5f))),
                "Blink towards glass was refused.");
            var x = Local(entMan, mob).X;
            Assert.That(x, Is.InRange(6f, 8f), $"Blink went through the window or stopped far short, at {x}.");
            Assert.That(entMan.GetComponent<TransformComponent>(mob).ParentUid, Is.EqualTo(grid));
            Assert.That(ent.Comp.Holds, Is.EqualTo(1));
            ent.Comp.Attention = 0f;
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MarkingIsFreeAndSwapTradesPlaces()
    {
        var (pair, map) = await Start(10);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var fold = server.System<WGPsionicFoldSystem>();
        var grid = map.Grid.Owner;

        await server.WaitAssertion(() =>
        {
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            var crate = entMan.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(grid, new Vector2(5.5f, 0.5f)));
            var ent = psionics.MakePsion(mob, 6, Fold).Value;
            psionics.SetHolds(ent, 2);

            Assert.That(psionics.TryCast(ent, "WGPsionicSwap", null, null), Is.False, "Swap worked with nothing marked.");
            Assert.That(psionics.TryCast(ent, "WGPsionicEntangle", crate, null), "the crate couldn't be marked.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(2), "marking wasn't free.");
            Assert.That(fold.Marked(mob), Is.EqualTo(crate));
            var action = ent.Comp.Actions["WGPsionicEntangle"];
            Assert.That(entMan.GetComponent<EntityTargetActionComponent>(action).Toggled, "Entangle doesn't show its mark.");

            Assert.That(psionics.TryCast(ent, "WGPsionicSwap", null, null), "Swap was refused.");
            Assert.That(Vector2.Distance(Local(entMan, mob), new Vector2(5.5f, 0.5f)), Is.LessThan(0.1f), "the psion didn't go to the crate.");
            Assert.That(Vector2.Distance(Local(entMan, crate), new Vector2(1.5f, 0.5f)), Is.LessThan(0.1f), "the crate didn't go to the psion.");
            Assert.That(ent.Comp.Holds, Is.Zero, "Swap didn't cost 2 Holds.");
            Assert.That(fold.Marked(mob), Is.Null, "the mark wasn't spent.");
            Assert.That(entMan.GetComponent<EntityTargetActionComponent>(action).Toggled, Is.False);
            ent.Comp.Attention = 0f;
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExileNeedsStillnessThenSendsThemToTheDeep()
    {
        var (pair, map) = await Start(10);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var deep = server.System<WGPsionicDeepSystem>();
        var grid = map.Grid.Owner;
        EntityUid mob = default, victim = default;
        Entity<WGPsionComponent> ent = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            victim = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(3.5f, 0.5f)));
            var consent = entMan.EnsureComponent<ConsentComponent>(victim);
            consent.ConsentSettings.Toggles["WGPsionicHorror"] = "on";
            ent = psionics.MakePsion(mob, 6, Fold).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicExile", victim, null), "Exile was refused.");
            ent.Comp.Attention = 0f;
            entMan.System<SharedTransformSystem>().SetCoordinates(mob, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(deep.IsInDeep(victim), Is.False, "a wind-up broken by moving still sent them.");
            Assert.That(entMan.HasComponent<WGPsionicExilingComponent>(mob), Is.False);
            Assert.That(psionics.TryCast(ent, "WGPsionicExile", victim, null), "the second Exile was refused.");
            ent.Comp.Attention = 0f;
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(deep.IsInDeep(victim), "a still wind-up didn't send them to the Deep.");
            deep.Recall(victim);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 1f));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GateNeedsASeamAndCarriesWhoWalksIn()
    {
        var (pair, map) = await Start(12);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var fold = server.System<WGPsionicFoldSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var grid = map.Grid.Owner;
        EntityUid mob = default, walker = default, seam = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(10.5f, 0.5f)));
            var ent = psionics.MakePsion(mob, 6, Fold).Value;
            psionics.SetHolds(ent, 6);
            Assert.That(psionics.TryCast(ent, "WGPsionicGate", null, null), Is.False, "Gate opened with no Seam.");
            Assert.That(ent.Comp.Holds, Is.EqualTo(6), "a refused Gate spent Holds.");

            xforms.SetCoordinates(mob, new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            seam = fold.PressSeam(mob);
            Assert.That(entMan.GetComponent<WGPsionicSeamComponent>(seam).Psion, Is.EqualTo(mob));
            xforms.SetCoordinates(mob, new EntityCoordinates(grid, new Vector2(10.5f, 0.5f)));
            Assert.That(psionics.TryCast(ent, "WGPsionicGate", null, null), "Gate with a Seam was refused.");
            Assert.That(ent.Comp.Holds, Is.Zero);
            ent.Comp.Attention = 0f;
            walker = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(8.5f, 0.5f)));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(Local(entMan, mob).X, Is.GreaterThan(9f), "the psion was carried off by their own rift as it opened.");
            xforms.SetCoordinates(walker, new EntityCoordinates(grid, new Vector2(10.5f, 0.5f)));
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            var at = Local(entMan, walker);
            Assert.That(Vector2.Distance(at, new Vector2(1.5f, 0.5f)), Is.LessThan(0.6f), $"who walked in arrived at {at}, not at the Seam.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GateGoesByTheInterferenceAtBothEnds()
    {
        var (pair, map) = await Start(12);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var psionics = server.System<WGPsionicsSystem>();
        var fold = server.System<WGPsionicFoldSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var grid = map.Grid.Owner;
        var perception = server.System<WGFieldPerceptionSystem>();
        EntityUid mob = default, seam = default, generator = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
            psionics.MakePsion(mob, 6, Fold);
            seam = fold.PressSeam(mob);
            xforms.SetCoordinates(mob, new EntityCoordinates(grid, new Vector2(10.5f, 0.5f)));
            Assert.That(perception.Interference(mob), Is.LessThan(50));
            Assert.That(perception.Interference(seam), Is.LessThan(50));
            generator = entMan.SpawnAttachedTo("WGPsionicWhiteNoiseGenerator", new EntityCoordinates(grid, new Vector2(5.5f, 0.5f)));
            xforms.AnchorEntity(generator);
            server.System<SharedPowerReceiverSystem>().SetNeedsPower(generator, false);
        });

        await pair.RunTicksSync((int) (server.Timing.TickRate * 2f));
        await server.WaitAssertion(() =>
        {
            var rating = perception.Interference(seam);
            Assert.That(rating, Is.GreaterThanOrEqualTo(50), "white noise doesn't show on the meter.");
            Assert.That(perception.Interference(mob), Is.GreaterThanOrEqualTo(50));
            Assert.That(fold.OpenGate(mob, TimeSpan.FromSeconds(20), false, out var refusal), Is.False, "a Gate opened onto a loud hull.");
            Assert.That(refusal, Does.Contain(perception.Interference(mob).ToString()), "It should say how much there is.");
            Assert.That(entMan.Count<WGPsionicRiftComponent>(), Is.Zero, "a refused Gate left a rift.");

            // Just under the limit it opens: only the number counts.
            Assert.That(fold.OpenGate(mob, TimeSpan.FromSeconds(20), false, out var _, Math.Max(rating, perception.Interference(mob)) + 1));
            entMan.DeleteEntity(mob);
            entMan.DeleteEntity(generator);
        });

        await pair.CleanReturnAsync();
    }
}

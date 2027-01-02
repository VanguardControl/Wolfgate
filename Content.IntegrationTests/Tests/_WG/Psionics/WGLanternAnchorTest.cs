using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Lantern;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Construction;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lantern;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.Research.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The Lantern anchor: Espers Still on its seals hold it, it lets go after the grace, and each fault drops it.</summary>
[TestFixture]
[TestOf(typeof(WGLanternAnchorSystem))]
public sealed class WGLanternAnchorTest
{
    private static async Task<(TestMapData Map, EntityUid Anchor)> Rig(TestPair pair, bool research)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid anchor = default;
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -6; x <= 6; x++)
            for (var y = -6; y <= 6; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));
            var gravity = server.EntMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            gravity.Enabled = true;
            gravity.Inherent = true;
            server.EntMan.Dirty(map.Grid.Owner, gravity);
            // Air, so nothing hurts the Espers out of their stillness.
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());

            anchor = server.EntMan.SpawnAttachedTo("WGAsfLanternAnchor", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var lantern = server.EntMan.GetComponent<WGLanternAnchorComponent>(anchor);
            lantern.NeedsResearch = research;
            lantern.Fuel = 600f;
        });
        return (map, anchor);
    }

    /// <summary>Puts a fresh Esper on each of the first seals and has them Be Still.</summary>
    private static List<Entity<WGPsionComponent>> Hold(TestPair pair, EntityUid anchor, int count)
    {
        var server = pair.Server;
        var psionics = server.System<WGPsionicsSystem>();
        var lantern = server.EntMan.GetComponent<WGLanternAnchorComponent>(anchor);
        var held = new List<Entity<WGPsionComponent>>();
        for (var i = 0; i < count; i++)
        {
            var at = server.EntMan.GetComponent<TransformComponent>(lantern.Seals[i]).Coordinates;
            var mob = server.EntMan.SpawnAttachedTo("MobHuman", at);
            var psion = psionics.MakePsion(mob, 1, "WGPsionicKinesis").Value;
            held.Add(psion);
        }

        return held;
    }

    private static void BeStill(TestPair pair, List<Entity<WGPsionComponent>> espers)
    {
        var psionics = pair.Server.System<WGPsionicsSystem>();
        foreach (var esper in espers)
        {
            Assert.That(psionics.BeginStill(esper), $"{esper.Owner} couldn't Be Still on a seal.");
        }
    }

    [Test]
    public async Task ThreeStillEspersHoldItAndItLetsGoAfterTheGrace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (_, anchor) = await Rig(pair, false);
        List<Entity<WGPsionComponent>> espers = default!;
        await server.WaitAssertion(() =>
        {
            var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
            Assert.That(lantern.Seals, Has.Count.EqualTo(6), "The anchor didn't project its six seals.");
            Assert.That(entities.GetComponent<WGLatticeAnchorComponent>(anchor).Haven, "The anchor isn't a haven.");
            espers = Hold(pair, anchor, 3);
        });
        // Let them land on the seals before they go Still.
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() => BeStill(pair, espers));
        await pair.RunTicksSync((int) server.Timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
            var well = entities.GetComponent<WGLatticeAnchorComponent>(anchor);
            Assert.That(lantern.Held, Is.EqualTo(3));
            Assert.That(lantern.Faults, Is.EqualTo(WGLanternFault.None));
            Assert.That(well.Active, "Three Still Espers didn't wake the anchor.");
            Assert.That(well.Strength, Is.EqualTo(lantern.Strengths[0]));
            Assert.That(well.Ward, Is.EqualTo(lantern.Wards[0]));
            Assert.That(lantern.Fuel, Is.LessThan(600f), "Holding burned no exotic matter.");
            Assert.That(server.System<SharedAppearanceSystem>().TryGetData<WGLanternMode>(anchor, WGLanternVisuals.Mode, out var mode));
            Assert.That(mode, Is.EqualTo(WGLanternMode.Awake));

            server.System<WGPsionicsSystem>().EndStill(espers[0]);
        });
        // Inside the grace the seal still counts, so a relief can step in.
        await pair.RunTicksSync((int) server.Timing.TickRate * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGLatticeAnchorComponent>(anchor).Active, "The anchor let go inside the grace.");
        });
        await pair.RunTicksSync((int) server.Timing.TickRate * 5);
        await server.WaitAssertion(() =>
        {
            var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
            Assert.That(lantern.Held, Is.EqualTo(2));
            Assert.That(entities.GetComponent<WGLatticeAnchorComponent>(anchor).Active, Is.False, "Two Espers held the anchor.");
            Assert.That(server.System<SharedAppearanceSystem>().TryGetData<WGLanternMode>(anchor, WGLanternVisuals.Mode, out var mode));
            Assert.That(mode, Is.EqualTo(WGLanternMode.Listening));

            var seals = lantern.Seals.ToList();
            entities.DeleteEntity(anchor);
            Assert.That(seals.All(s => entities.Deleted(s) || entities.IsQueuedForDeletion(s)), "The seals outlived their anchor.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChangingSealsCannotProvideYourOwnRelief()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (_, anchor) = await Rig(pair, false);
        var psionics = server.System<WGPsionicsSystem>();
        var transforms = server.System<SharedTransformSystem>();
        List<Entity<WGPsionComponent>> espers = default!;
        await server.WaitAssertion(() => espers = Hold(pair, anchor, 2));
        var second = (int) server.Timing.TickRate;
        await pair.RunTicksSync(second);
        await server.WaitAssertion(() => BeStill(pair, espers));
        await pair.RunTicksSync(second);
        foreach (var next in new[] { 5, 0 })
        {
            await server.WaitAssertion(() =>
            {
                var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
                var at = entities.GetComponent<TransformComponent>(lantern.Seals[next]).Coordinates;
                psionics.EndStill(espers[0]);
                transforms.SetCoordinates(espers[0], at);
            });
            await pair.RunTicksSync(second);
            await server.WaitAssertion(() => Assert.That(psionics.BeginStill(espers[0])));
            await pair.RunTicksSync(second);
            await server.WaitAssertion(() =>
            {
                var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
                Assert.That(lantern.Held, Is.EqualTo(2));
                Assert.That(entities.GetComponent<WGLanternSealComponent>(lantern.Seals[next]).Holder, Is.EqualTo(espers[0].Owner));
                Assert.That(entities.GetComponent<WGLatticeAnchorComponent>(anchor).Active, Is.False);
                Assert.That(lantern.Fuel, Is.EqualTo(600f));
            });
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EachFaultDropsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (map, anchor) = await Rig(pair, true);
        List<Entity<WGPsionComponent>> espers = default!;
        EntityUid rd = default;
        await server.WaitAssertion(() => espers = Hold(pair, anchor, 4));
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() => BeStill(pair, espers));
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
            Assert.That(lantern.Faults, Is.EqualTo(WGLanternFault.Research), "It held with no research behind it.");
            Assert.That(entities.GetComponent<WGLatticeAnchorComponent>(anchor).Active, Is.False);
            Assert.That(server.System<SharedAppearanceSystem>().TryGetData<WGLanternMode>(anchor, WGLanternVisuals.Mode, out var mode));
            Assert.That(mode, Is.EqualTo(WGLanternMode.Failure));

            rd = entities.SpawnAttachedTo("WGAsfResearchServer", new EntityCoordinates(map.Grid.Owner, -4.5f, -4.5f));
            server.System<PowerReceiverSystem>().SetNeedsPower(rd, false);
            server.System<ResearchSystem>().AddTechnology(rd, lantern.Technology.Id);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
            var well = entities.GetComponent<WGLatticeAnchorComponent>(anchor);
            Assert.That(lantern.Faults, Is.EqualTo(WGLanternFault.None));
            Assert.That(well.Active, "Four Espers with research behind them didn't hold it.");
            Assert.That(well.Ward, Is.EqualTo(lantern.Wards[1]), "A fourth Esper didn't widen the ward.");

            lantern.Fuel = 0f;
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
            Assert.That(lantern.Faults, Is.EqualTo(WGLanternFault.Supply), "A spent crystal still held.");
            Assert.That(entities.GetComponent<WGLatticeAnchorComponent>(anchor).Active, Is.False);
            lantern.Fuel = 600f;

            var blunt = server.ProtoMan.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(anchor, new DamageSpecifier(blunt, lantern.FaultDamage + 10),
                ignoreResistances: true, ignoreGlobalModifiers: true);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate);
        await server.WaitAssertion(() =>
        {
            var lantern = entities.GetComponent<WGLanternAnchorComponent>(anchor);
            Assert.That(lantern.Faults, Is.EqualTo(WGLanternFault.Engineering), "A broken frame still held.");
            Assert.That(entities.GetComponent<WGLatticeAnchorComponent>(anchor).Active, Is.False);
            entities.DeleteEntity(anchor);
            entities.DeleteEntity(rd);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ItStandsOnlyWhereTheMapperPutItAndOnlyOnceResearched()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var research = server.System<ResearchSystem>();
        var map = await pair.CreateTestMap();
        var second = (int) server.Timing.TickRate;
        EntityUid rd = default;

        await server.WaitAssertion(() =>
        {
            entities.SpawnAttachedTo("WGAsfLanternAnchorSite", map.GridCoords);
            rd = entities.SpawnAttachedTo("WGAsfResearchServer", map.GridCoords);
            Assert.That(entities.GetComponent<TechnologyDatabaseComponent>(rd).SupportedDisciplines, Does.Not.Contain("WGAsfLantern"),
                "The Lantern anchor is offered where there is nowhere to build it.");
        });
        await pair.RunTicksSync(second * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<TechnologyDatabaseComponent>(rd).SupportedDisciplines, Does.Contain("WGAsfLantern"));
            Assert.That(Stages(), Is.Empty, "The footing showed before anybody researched it.");
            research.AddTechnology(rd, "WGAsfLanternAnchor");
        });

        await pair.RunTicksSync(second * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stages(), Is.EqualTo(new[] { "WGAsfLanternAnchorPlan" }));
            var plan = Anchor();
            Assert.That(entities.GetComponent<WGLanternAnchorComponent>(plan).Seals, Has.Count.EqualTo(6), "It doesn't show where they'll stand.");
            Assert.That(server.System<ConstructionSystem>().ChangeNode(plan, null, "foundation"));
        });

        await pair.RunTicksSync(second * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stages(), Is.EqualTo(new[] { "WGAsfLanternAnchorFoundation" }), "It laid a second footing under the first.");
            entities.DeleteEntity(Anchor());
        });

        await pair.RunTicksSync(second * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Stages(), Is.EqualTo(new[] { "WGAsfLanternAnchorPlan" }), "Once it was destroyed, nobody could build it again.");

            // Nothing makes one that could be set down elsewhere, and nothing lets one be moved.
            foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.TryComp<FlatpackComponent>(out var flat, entities.ComponentFactory) && flat.Entity is { } packed)
                    Assert.That(packed.Id, Does.Not.StartWith("WGAsfLanternAnchor"), $"{proto.ID} carries it anywhere.");
                if (proto.TryComp<WGLanternAnchorComponent>(out _, entities.ComponentFactory))
                    Assert.That(proto.TryComp<AnchorableComponent>(out _, entities.ComponentFactory), Is.False, $"{proto.ID} can be unbolted.");
            }
        });
        await pair.CleanReturnAsync();
        return;

        EntityUid Anchor()
        {
            var query = entities.EntityQueryEnumerator<WGLanternAnchorComponent>();
            return query.MoveNext(out var uid, out _) ? uid : default;
        }

        List<string> Stages()
        {
            var stages = new List<string>();
            var query = entities.EntityQueryEnumerator<WGLanternAnchorComponent, MetaDataComponent>();
            while (query.MoveNext(out _, out _, out var meta))
            {
                stages.Add(meta.EntityPrototype?.ID ?? "nothing");
            }

            return stages;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Cuffs;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean's own abilities, worn or not: shots, the whip, the decoy, the hostile cell and the fetching blob.</summary>
[TestFixture]
[TestOf(typeof(WGProteanAbilitiesSystem))]
public sealed class ProteanAbilitiesTest
{
    private const string Protean = "MobWGProtean";

    private sealed record Rig(EntityUid Mob, EntityUid Host, TestMapData Map);

    /// <summary>A Protean and the human who wears it on a breathable plating floor, both in godmode, with a full load of mass.</summary>
    private static async Task<Rig> Spawn(Pair.TestPair pair, bool wear = true)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid mob = default, host = default;
        await server.WaitPost(() =>
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            entities.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            var maps = entities.System<SharedMapSystem>();
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -3; x <= 8; x++)
            for (var y = -3; y <= 3; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));

            mob = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(mob);
            godmode.EnableGodmode(host);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            if (wear)
                Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host), "the Protean wouldn't go on");
        });
        return new Rig(mob, host, map);
    }

    /// <summary>The granted action of this prototype, for raising its event by hand.</summary>
    private static Entity<BaseActionComponent> Action(IEntityManager entities, EntityUid mob, string proto)
    {
        // What a wheel holds isn't on the bar.
        var worn = entities.TryGetComponent(mob, out WGProteanWornComponent comp) ? comp.Actions : new List<EntityUid>();
        var action = entities.System<SharedActionsSystem>().GetActions(mob).Select(a => a.Id).Union(worn)
            .Single(a => entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == proto);
        Assert.That(entities.System<SharedActionsSystem>().TryGetActionData(action, out var data), $"{proto} has no action data");
        return (action, data!);
    }

    private static int Count<T>(IEntityManager entities) where T : IComponent
    {
        return entities.EntityQuery<T>().Count();
    }

    /// <summary>Shots cost mass and wait for their cooldown; the spray fires several globs at once.</summary>
    [Test]
    public async Task ShotTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, map) = await Spawn(pair);
        var nanomass = entities.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var target = map.GridCoords.Offset(new Vector2(5.5f, 0.5f));
            var before = nanomass.GetMass(mob);
            var shot = new WGProteanShotActionEvent { Performer = mob, Target = target, Action = Action(entities, mob, "ActionWGProteanShot") };
            entities.EventBus.RaiseLocalEvent(mob, shot);
            Assert.That(shot.Handled, "a steady shot should fire");
            Assert.That(before - nanomass.GetMass(mob), Is.EqualTo(2f).Within(0.01f), "a steady shot costs 2");

            var again = new WGProteanShotActionEvent { Performer = mob, Target = target, Action = Action(entities, mob, "ActionWGProteanShot") };
            entities.EventBus.RaiseLocalEvent(mob, again);
            Assert.That(again.Handled, Is.False, "a second shot inside the cooldown should not fire");

            var abilities = entities.GetComponent<WGProteanAbilitiesComponent>(mob);
            entities.EventBus.RaiseLocalEvent(mob, new WGProteanShotModeActionEvent { Performer = mob });
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Caustic));
            entities.EventBus.RaiseLocalEvent(mob, new WGProteanShotModeActionEvent { Performer = mob });
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Heavy), "standard plates can't charge a stun shot");
            entities.EventBus.RaiseLocalEvent(mob, new WGProteanShotModeActionEvent { Performer = mob });
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Spray));
        });

        // Past the steady shot's cooldown, which the spray shares as the same action.
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            var globs = entities.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "WGProteanShotSpray");
            var spray = new WGProteanShotActionEvent
            {
                Performer = mob,
                Target = map.GridCoords.Offset(new Vector2(5.5f, 0.5f)),
                Action = Action(entities, mob, "ActionWGProteanShot"),
            };
            entities.EventBus.RaiseLocalEvent(mob, spray);
            Assert.That(spray.Handled, "the spray should fire");
            Assert.That(entities.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "WGProteanShotSpray") - globs,
                Is.EqualTo(4), "a spray fires four globs");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The whip grows into the host's hand, can't be let go, and goes when the Protean leaves.</summary>
    [Test]
    public async Task WhipTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, _) = await Spawn(pair);
        EntityUid whip = default;

        await server.WaitAssertion(() =>
        {
            var ev = new WGProteanWhipActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanWhip") };
            entities.EventBus.RaiseLocalEvent(mob, ev);
            Assert.That(ev.Handled, "the whip should grow");
            whip = entities.GetComponent<WGProteanAbilitiesComponent>(mob).GrownWhip!.Value;
            Assert.That(entities.System<SharedHandsSystem>().IsHolding(host, whip), "the host should hold the whip");
            Assert.That(entities.HasComponent<UnremoveableComponent>(whip), "the whip can't be let go");

            entities.System<WGProteanWornSystem>().Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(whip) || entities.IsQueuedForDeletion(whip), "the whip should go with the Protean");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A decoy copies the host; a hostile cell is set on a creature and leaves the host alone.</summary>
    [Test]
    public async Task DecoyAndCellTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, map) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var decoys = Count<WGHoloDecoyComponent>(entities);
            var decoy = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, decoy);
            Assert.That(decoy.Handled, "the decoy should split off");
            Assert.That(Count<WGHoloDecoyComponent>(entities), Is.EqualTo(decoys + 1));
            Assert.That(entities.EntityQuery<WGHoloDecoyComponent>().Any(d => d.Source == host), "the decoy should copy the host");

            var victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            var refused = new WGProteanCellActionEvent { Performer = mob, Target = host, Action = Action(entities, mob, "ActionWGProteanCell") };
            entities.EventBus.RaiseLocalEvent(mob, refused);
            Assert.That(refused.Handled, Is.False, "a cell must not be set on the host");

            var cell = new WGProteanCellActionEvent { Performer = mob, Target = victim, Action = Action(entities, mob, "ActionWGProteanCell") };
            entities.EventBus.RaiseLocalEvent(mob, cell);
            Assert.That(cell.Handled, "the cell should go after the target");
            Assert.That(entities.EntityQuery<WGProteanCellComponent>().Any(c => c.Host == host), "the cell should know its host");
        });

        await pair.CleanReturnAsync();
    }

    private static string[] Bar(IEntityManager entities, EntityUid mob)
    {
        return entities.System<SharedActionsSystem>().GetActions(mob)
            .Select(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID ?? "")
            .ToArray();
    }

    /// <summary>With nobody wearing it, the shot, whip, decoy and cell come out of the Protean itself, at the same cost.</summary>
    [Test]
    public async Task OwnBodyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _, map) = await Spawn(pair, wear: false);
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid whip = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(Bar(entities, mob).Any(id => id is "ActionWGProteanFetch" or "ActionWGProteanKnit" or "ActionWGProteanDraw"), Is.False,
                "what only works worn shouldn't sit on the bar");

            var before = nanomass.GetMass(mob);
            var shot = new WGProteanShotActionEvent
            {
                Performer = mob,
                Target = map.GridCoords.Offset(new Vector2(5.5f, 0.5f)),
                Action = Action(entities, mob, "ActionWGProteanOwnShot"),
            };
            entities.EventBus.RaiseLocalEvent(mob, shot);
            Assert.That(shot.Handled, "a steady shot should fire");
            Assert.That(before - nanomass.GetMass(mob), Is.EqualTo(2f).Within(0.01f), "a steady shot costs 2");
            Assert.That(entities.EntityQuery<ProjectileComponent>().Any(p => p.Shooter == mob), "the Protean should be the shooter");

            var grow = new WGProteanWhipActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanOwnWhip") };
            entities.EventBus.RaiseLocalEvent(mob, grow);
            Assert.That(grow.Handled, "the whip should grow");
            whip = entities.GetComponent<WGProteanAbilitiesComponent>(mob).GrownWhip!.Value;
            Assert.That(entities.System<SharedHandsSystem>().IsHolding(mob, whip), "the Protean should hold its own whip");

            var decoy = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanOwnDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, decoy);
            Assert.That(entities.EntityQuery<WGHoloDecoyComponent>().Any(d => d.Source == mob), "the decoy should copy the Protean");

            var refused = new WGProteanCellActionEvent { Performer = mob, Target = mob, Action = Action(entities, mob, "ActionWGProteanOwnCell") };
            entities.EventBus.RaiseLocalEvent(mob, refused);
            Assert.That(refused.Handled, Is.False, "a cell must not be set on its own Protean");

            var victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            var set = new WGProteanCellActionEvent { Performer = mob, Target = victim, Action = Action(entities, mob, "ActionWGProteanOwnCell") };
            entities.EventBus.RaiseLocalEvent(mob, set);
            Assert.That(set.Handled, "the cell should go after the target");
            var cell = entities.AllEntities<WGProteanCellComponent>().Single(c => c.Comp.Host == mob).Owner;
            Assert.That(entities.System<NpcFactionSystem>().IsIgnored(cell, mob), "the cell should ignore its Protean");
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(whip), Is.False, "the whip should last in its own hand");
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob), "it should collapse");
            nanomass.SetMass(mob, 30f);
            entities.GetComponent<WGProteanAbilitiesComponent>(mob).Ready.Clear();
            var dormant = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanOwnDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, dormant);
            Assert.That(dormant.Handled, Is.False, "a collapsed Protean has no body to act from");
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(entities.Deleted(whip), "the whip should go with its shape"));
        await pair.CleanReturnAsync();
    }

    /// <summary>In the shape of an object, none of it works.</summary>
    [Test]
    public async Task OwnBodyMimicTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _, map) = await Spawn(pair, wear: false);

        await server.WaitAssertion(() =>
        {
            var wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            Assert.That(entities.System<WGProteanFormsSystem>().TryMimic((mob, entities.GetComponent<WGProteanFormsComponent>(mob)), wrench), "it should copy the wrench");
            var decoy = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanOwnDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, decoy);
            Assert.That(decoy.Handled, Is.False, "an object can't split off a decoy");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Putting it on and letting go swap the actions over with their cooldowns, and leave a shot it can make.</summary>
    [Test]
    public async Task WornAndOwnTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, _) = await Spawn(pair, wear: false);
        var worn = entities.System<WGProteanWornSystem>();

        await server.WaitAssertion(() =>
        {
            var decoy = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanOwnDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, decoy);
            Assert.That(decoy.Handled, "the decoy should split off");

            Assert.That(worn.TryWear(mob, host), "the Protean wouldn't go on");
            Assert.That(Bar(entities, mob).Any(id => id.StartsWith("ActionWGProteanOwn")), Is.False, "its own actions should give way to the worn ones");
            var again = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
            Assert.That(again.Action.Comp.Cooldown, Is.Not.Null, "the cooldown should carry over");
            entities.EventBus.RaiseLocalEvent(mob, again);
            Assert.That(again.Handled, Is.False, "being put on shouldn't reset the cooldown");

            var abilities = entities.GetComponent<WGProteanAbilitiesComponent>(mob);
            for (var i = 0; i < 4 && abilities.Shot != WGProteanShot.Heavy; i++)
                entities.EventBus.RaiseLocalEvent(mob, new WGProteanShotModeActionEvent { Performer = mob });
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Heavy), "worn, heavy shots should come round");

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Steady), "a heavy shot needs a host");
            entities.EventBus.RaiseLocalEvent(mob, new WGProteanShotModeActionEvent { Performer = mob });
            Assert.That(abilities.OwnShots, Does.Contain(abilities.Shot), "unworn, only its own shots come round");

            var bar = Bar(entities, mob);
            Assert.That(bar, Does.Not.Contain("ActionWGProteanFetch").And.Not.Contain("ActionWGProteanShotMode"));
            Assert.That(bar.Count(id => id == "ActionWGProteanOwnDecoy"), Is.EqualTo(1));
            Assert.That(Action(entities, mob, "ActionWGProteanOwnDecoy").Comp.Cooldown, Is.Not.Null, "the cooldown should carry back");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With its host's plates out, a Protean keeps 20 mass back from shots but not from knitting; with them in, it doesn't.</summary>
    [Test]
    public async Task PlateReserveTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _, map) = await Spawn(pair);
        var nanomass = entities.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value;
            var suit = (harness.Owner, harness.Comp2);
            var modSuit = entities.System<ModSuitSystem>();
            Assert.That(modSuit.TryDeployPart(suit, "head", null, silent: true), "the test needs a plate out");

            WGProteanShotActionEvent Shoot()
            {
                var shot = new WGProteanShotActionEvent
                {
                    Performer = mob,
                    Target = map.GridCoords.Offset(new Vector2(5.5f, 0.5f)),
                    Action = Action(entities, mob, "ActionWGProteanShot"),
                };
                entities.EventBus.RaiseLocalEvent(mob, shot);
                return shot;
            }

            nanomass.SetMass(mob, 21f);
            Assert.That(Shoot().Handled, Is.False, "a shot down to 19 would endanger the plates");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(21f).Within(0.01f), "a refused shot costs nothing");

            var knit = new WGProteanKnitActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanKnit") };
            entities.EventBus.RaiseLocalEvent(mob, knit);
            Assert.That(knit.Handled, "tending the host keeps no reserve");

            nanomass.SetMass(mob, 22f);
            Assert.That(Shoot().Handled, "a shot down to 20 is fine");
            entities.GetComponent<WGProteanAbilitiesComponent>(mob).Ready.Clear();

            modSuit.RetractAll(suit);
            nanomass.SetMass(mob, 10f);
            Assert.That(Shoot().Handled, "with the plates in only the cost matters");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Killing or cuffing a host stops their rider's shots, whip, double and biter, for nothing; it can still fetch.</summary>
    [Test]
    public async Task HostDownStopsAttacksTest([Values] bool cuffed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, map) = await Spawn(pair);
        var nanomass = entities.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            var wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            if (cuffed)
            {
                var cuffs = entities.SpawnAttachedTo("Handcuffs", entities.GetComponent<TransformComponent>(host).Coordinates);
                Assert.That(entities.System<SharedCuffableSystem>().TryAddNewCuffs(host, victim, cuffs), "the test needs a cuffed host");
            }
            else
            {
                entities.System<MobStateSystem>().ChangeMobState(host, MobState.Dead);
            }

            var before = nanomass.GetMass(mob);
            Assert.Multiple(() =>
            {
                foreach (var ev in Attacks(entities, mob, victim, map.GridCoords.Offset(new Vector2(5.5f, 0.5f))))
                {
                    entities.EventBus.RaiseLocalEvent(mob, (object) ev);
                    Assert.That(ev.Handled, Is.False, $"{ev.GetType().Name} went through");
                }

                Assert.That(nanomass.GetMass(mob), Is.EqualTo(before).Within(0.01f), "a refused attack costs nothing");
            });

            var fetch = new WGProteanFetchActionEvent { Performer = mob, Target = wrench, Action = Action(entities, mob, "ActionWGProteanFetch") };
            entities.EventBus.RaiseLocalEvent(mob, fetch);
            Assert.That(fetch.Handled, "fetching hurts nobody");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every way a Protean fights with its own mass.</summary>
    private static IEnumerable<BaseActionEvent> Attacks(IEntityManager entities, EntityUid mob, EntityUid victim, EntityCoordinates at)
    {
        yield return new WGProteanShotActionEvent { Performer = mob, Target = at, Action = Action(entities, mob, "ActionWGProteanShot") };
        yield return new WGProteanWhipActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanWhip") };
        yield return new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
        yield return new WGProteanCellActionEvent { Performer = mob, Target = victim, Action = Action(entities, mob, "ActionWGProteanCell") };
    }
    /// <summary>A fifth of the mass rolls off, fetches an item to the host and rejoins with its mass.</summary>
    [Test]
    public async Task FetchTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, map) = await Spawn(pair);
        var nanomass = entities.System<WGNanomassSystem>();
        EntityUid item = default;
        var before = 0f;

        await server.WaitAssertion(() =>
        {
            item = entities.SpawnAttachedTo("Wrench", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            before = nanomass.GetMass(mob);
            var ev = new WGProteanFetchActionEvent { Performer = mob, Target = item, Action = Action(entities, mob, "ActionWGProteanFetch") };
            entities.EventBus.RaiseLocalEvent(mob, ev);
            Assert.That(ev.Handled, "the blob should roll off");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(before * 0.8f).Within(0.5f), "the blob takes a fifth of the mass");
        });

        await pair.RunSeconds(12f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<SharedHandsSystem>().IsHolding(host, item), "the host should be holding the fetched item");
            Assert.That(Count<WGProteanFetchComponent>(entities), Is.Zero, "the blob should have rejoined");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(before).Within(2f), "the blob's mass should come back");
        });

        await pair.CleanReturnAsync();
    }
}

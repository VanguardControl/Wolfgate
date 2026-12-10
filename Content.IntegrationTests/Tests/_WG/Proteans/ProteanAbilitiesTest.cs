using System.Linq;
using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Proteans;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A worn Protean's own abilities: shots, the whip, the decoy, the hostile cell and the fetching blob.</summary>
[TestFixture]
[TestOf(typeof(WGProteanAbilitiesSystem))]
public sealed class ProteanAbilitiesTest
{
    private const string Protean = "MobWGProtean";

    private sealed record Rig(EntityUid Mob, EntityUid Host, TestMapData Map);

    /// <summary>A Protean worn by a human on a breathable plating floor, both in godmode, with a full load of mass.</summary>
    private static async Task<Rig> Spawn(Pair.TestPair pair)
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

            mob = entities.SpawnEntity(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            host = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(mob);
            godmode.EnableGodmode(host);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host), "the Protean wouldn't go on");
        });
        return new Rig(mob, host, map);
    }

    /// <summary>The granted action of this prototype, for raising its event by hand.</summary>
    private static Entity<BaseActionComponent> Action(IEntityManager entities, EntityUid mob, string proto)
    {
        var action = entities.GetComponent<WGProteanWornComponent>(mob).Actions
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

            var victim = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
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
            item = entities.SpawnEntity("Wrench", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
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

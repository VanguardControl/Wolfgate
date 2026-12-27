using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A Protean's own abilities, worn or not: shots, the whip, the double, the biter, the fetching blob and tending.</summary>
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
        var action = entities.System<SharedActionsSystem>().GetActions(mob).Select(a => a.Id)
            .Single(a => entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == proto);
        Assert.That(entities.System<SharedActionsSystem>().TryGetActionData(action, out var data), $"{proto} has no action data");
        return (action, data!);
    }

    private static int Count<T>(IEntityManager entities) where T : IComponent
    {
        return entities.EntityQuery<T>().Count();
    }

    private static WGProteanShotActionEvent Shoot(IEntityManager entities, EntityUid mob, WGProteanShot shot, EntityCoordinates at)
    {
        var action = shot switch
        {
            WGProteanShot.Caustic => "ActionWGProteanShotCaustic",
            WGProteanShot.Plate => "ActionWGProteanShotPlate",
            _ => "ActionWGProteanShot",
        };
        var ev = new WGProteanShotActionEvent { Performer = mob, Target = at, Shot = shot, Action = Action(entities, mob, action) };
        entities.EventBus.RaiseLocalEvent(mob, ev);
        return ev;
    }

    /// <summary>Spitting and caustic shots are two buttons, each with its own cost and wait.</summary>
    [Test]
    public async Task ShotTest([Values] bool wear)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _, map) = await Spawn(pair, wear);
        var nanomass = entities.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var target = map.GridCoords.Offset(new Vector2(5.5f, 0.5f));
            foreach (var (shot, cost) in new[] { (WGProteanShot.Steady, 2f), (WGProteanShot.Caustic, 5f) })
            {
                var before = nanomass.GetMass(mob);
                Assert.That(Shoot(entities, mob, shot, target).Handled, $"a {shot} shot should fire");
                Assert.That(before - nanomass.GetMass(mob), Is.EqualTo(cost).Within(0.01f), $"a {shot} shot costs {cost}");
                Assert.That(Shoot(entities, mob, shot, target).Handled, Is.False, "a second shot inside the cooldown should not fire");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Used from the bar, an action shows the wait it is on.</summary>
    [Test]
    public async Task CooldownShowsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, _, _) = await Spawn(pair, wear: false);

        await server.WaitAssertion(() =>
        {
            var action = Action(entities, mob, "ActionWGProteanDecoy");
            entities.System<SharedActionsSystem>().PerformAction(mob, null, action, action.Comp, action.Comp.BaseEvent, server.Timing.CurTime, false);
            Assert.That(action.Comp.Cooldown?.End, Is.EqualTo(server.Timing.CurTime + TimeSpan.FromSeconds(45)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The plate shot needs plates out, on its own body or its host's, and each faction's plates make their own of it; the
    /// button says what.
    /// </summary>
    [TestCase("", "WGProteanShotPlate", 1, "wg-protean-plate-shot-stick", true)]
    [TestCase("WGPatternVolta", "WGProteanShotSuperheated", 1, "wg-protean-plate-shot-hot", false)]
    [TestCase("WGPatternRogue", "WGProteanShotScatter", 6, "wg-protean-plate-shot-scatter", true)]
    [TestCase("WGPatternSecurity", "WGProteanShotStun", 1, "wg-protean-plate-shot-charged", false)]
    public async Task PlateShotTest(string plates, string projectile, int count, string does, bool wear)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, map) = await Spawn(pair, false);
        var nanomass = entities.System<WGNanomassSystem>();
        var modSuit = entities.System<ModSuitSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value;
            var suit = (harness.Owner, harness.Comp2);
            if (plates != "")
                Assert.That(modSuit.TryReplate(suit, plates, out var refusal), $"the harness wouldn't take {plates}: {refusal}");

            var button = Action(entities, mob, "ActionWGProteanShotPlate");
            Assert.That(entities.GetComponent<MetaDataComponent>(button).EntityDescription, Does.Contain(loc.GetString(does)), "the button should say what these plates do");

            if (wear)
                Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host), "the Protean wouldn't go on");

            var target = map.GridCoords.Offset(new Vector2(5.5f, 0.5f));
            Assert.That(Shoot(entities, mob, WGProteanShot.Plate, target).Handled, Is.False, "there is no plate out to throw");

            Assert.That(modSuit.TryDeployPart(suit, "head", null, silent: true), "the test needs a plate out");
            var before = nanomass.GetMass(mob);
            Assert.That(Shoot(entities, mob, WGProteanShot.Plate, target).Handled, "a plate should be thrown");
            Assert.That(before - nanomass.GetMass(mob), Is.EqualTo(8f).Within(0.01f), "it costs 8");
            Assert.That(entities.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == projectile), Is.EqualTo(count));
            Assert.That(Shoot(entities, mob, WGProteanShot.Plate, target).Handled, Is.False, "it should wait for its cooldown");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A slug of plate sticks whoever it hits: they move at 40% for four seconds.</summary>
    [Test]
    public async Task PlateShotSticksTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, map) = await Spawn(pair, false);
        EntityUid victim = default;

        await server.WaitAssertion(() =>
        {
            entities.System<SharedTransformSystem>().SetCoordinates(host, map.GridCoords.Offset(new Vector2(0.5f, -2.5f))); // Out of the line of fire.
            victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(3.5f, 0.5f)));
            var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value;
            Assert.That(entities.System<ModSuitSystem>().TryDeployPart((harness.Owner, harness.Comp2), "head", null, silent: true), "the test needs a plate out");
            Assert.That(Shoot(entities, mob, WGProteanShot.Plate, entities.GetComponent<TransformComponent>(victim).Coordinates).Handled);
        });

        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.TryGetComponent(victim, out SlowedDownComponent slowed), "the slug should stick them to the floor");
            Assert.That(slowed!.SprintSpeedModifier, Is.EqualTo(0.4f).Within(0.01f));
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() => Assert.That(entities.HasComponent<SlowedDownComponent>(victim), Is.False, "it should let go after four seconds"));
        await pair.CleanReturnAsync();
    }

    /// <summary>A whip's hit drags someone in, or takes what they hold if they are close already, and then waits five seconds.</summary>
    [Test]
    public async Task WhipCatchesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var hands = entities.System<SharedHandsSystem>();
        var transform = entities.System<SharedTransformSystem>();
        var (mob, host, map) = await Spawn(pair, false);
        EntityUid whip = default, far = default, near = default, wrench = default;

        void Hit(EntityUid target)
        {
            entities.EventBus.RaiseLocalEvent(whip, new MeleeHitEvent(new List<EntityUid> { target }, mob, whip, new DamageSpecifier(), null));
        }

        float Away(EntityUid uid) => (transform.GetWorldPosition(uid) - transform.GetWorldPosition(mob)).Length();

        await server.WaitAssertion(() =>
        {
            // With no weight they would slide on past whoever pulled them.
            var gravity = entities.EnsureComponent<GravityComponent>(map.Grid.Owner);
            gravity.Enabled = true;
            gravity.Inherent = true;
            transform.SetCoordinates(host, map.GridCoords.Offset(new Vector2(0.5f, -2.5f))); // Two mobs on one spot push apart.
            whip = entities.SpawnAttachedTo("WGProteanAlloyWhip", map.GridCoords);
            far = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            near = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 1.5f)));
            wrench = entities.SpawnAttachedTo("Wrench", map.GridCoords.Offset(new Vector2(0.5f, 1.5f)));
            Assert.That(hands.TryPickupAnyHand(near, wrench));
            Hit(far);
            Hit(near);
            Assert.That(hands.IsHolding(near, wrench), "one catch in five seconds");
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(Away(far), Is.InRange(1f, 3.2f), "they should have been dragged a tile or two");
            entities.GetComponent<WGProteanWhipComponent>(whip).NextCatch = TimeSpan.Zero;
            Assert.That(Away(near), Is.LessThan(1.5f), "the test needs someone close");
            Hit(near);
            Assert.That(hands.IsHolding(near, wrench), Is.False, "what they held should be on the floor");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Tending closes wounds, draws out and eats what is lodged, and refuses for nothing when there is neither.
    /// </summary>
    [Test]
    public async Task TendTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var wounds = entities.System<WoundSystem>();
        var (mob, host, _) = await Spawn(pair);

        bool Tend()
        {
            var ev = new WGProteanTendActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanTend") };
            entities.EventBus.RaiseLocalEvent(mob, ev);
            return ev.Handled;
        }

        Entity<WoundComponent>[] Wounds() => entities.System<SharedBodySystem>().GetBodyChildren(host)
            .SelectMany(part => wounds.GetWounds(part.Id)).ToArray();

        await server.WaitAssertion(() =>
        {
            entities.System<SharedGodmodeSystem>().DisableGodmode(host);
            nanomass.SetMass(mob, 60f);
            Assert.That(Tend(), Is.False, "there is nothing to tend");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(60f).Within(0.01f), "a refusal costs nothing");

            var slash = server.ProtoMan.Index<DamageTypePrototype>("Slash");
            entities.System<DamageableSystem>().TryChangeDamage(host, new DamageSpecifier(slash, 20)); // A deeper cut opens an artery, which has to stop bleeding first.
            var hurt = Wounds().Sum(w => w.Comp.Severity.Float());
            Assert.That(hurt, Is.GreaterThan(0f), "the test needs a wounded host");
            Assert.That(Tend(), "there are wounds to close");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(45f).Within(0.01f), "closing wounds costs 15");
            Assert.That(Wounds().Sum(w => w.Comp.Severity.Float()), Is.LessThan(hurt));
            Assert.That(Tend(), Is.False, "and waits for its cooldown");

            // Something lodged, on a Protean too thin to close wounds as well.
            var lodged = Wounds().First();
            entities.System<WolfmedEmbeddedObjectSystem>().Add(lodged, "WGWolfmedShrapnelFragment", 1, 1);
            entities.GetComponent<WGProteanAbilitiesComponent>(mob).Ready.Clear();
            nanomass.SetMass(mob, 10f);
            Assert.That(Tend(), "there is something to draw");
            Assert.That(entities.HasComponent<WolfmedEmbeddedObjectComponent>(lodged), Is.False, "it should come out");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(6f).Within(0.01f), "drawing costs 5, and the shard is worth 1");
            Assert.That(entities.AllEntities<MetaDataComponent>().Where(m => m.Comp.EntityPrototype?.ID == "WGWolfmedShrapnelFragment")
                .All(m => entities.IsQueuedForDeletion(m.Owner)), "it should be eaten");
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
            Assert.That(Bar(entities, mob).Any(id => id is "ActionWGProteanFetch" or "ActionWGProteanTend" or "ActionWGProteanConsole"), Is.False,
                "what only works worn shouldn't sit on the bar");

            var before = nanomass.GetMass(mob);
            Assert.That(Shoot(entities, mob, WGProteanShot.Steady, map.GridCoords.Offset(new Vector2(5.5f, 0.5f))).Handled, "a steady shot should fire");
            Assert.That(before - nanomass.GetMass(mob), Is.EqualTo(2f).Within(0.01f), "a steady shot costs 2");
            Assert.That(entities.EntityQuery<ProjectileComponent>().Any(p => p.Shooter == mob), "the Protean should be the shooter");

            var grow = new WGProteanWhipActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanWhip") };
            entities.EventBus.RaiseLocalEvent(mob, grow);
            Assert.That(grow.Handled, "the whip should grow");
            whip = entities.GetComponent<WGProteanAbilitiesComponent>(mob).GrownWhip!.Value;
            Assert.That(entities.System<SharedHandsSystem>().IsHolding(mob, whip), "the Protean should hold its own whip");

            var decoy = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, decoy);
            Assert.That(entities.EntityQuery<WGHoloDecoyComponent>().Any(d => d.Source == mob), "the decoy should copy the Protean");

            var refused = new WGProteanCellActionEvent { Performer = mob, Target = mob, Action = Action(entities, mob, "ActionWGProteanCell") };
            entities.EventBus.RaiseLocalEvent(mob, refused);
            Assert.That(refused.Handled, Is.False, "a cell must not be set on its own Protean");

            var victim = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
            var set = new WGProteanCellActionEvent { Performer = mob, Target = victim, Action = Action(entities, mob, "ActionWGProteanCell") };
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
            var dormant = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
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
            var decoy = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, decoy);
            Assert.That(decoy.Handled, Is.False, "an object can't split off a decoy");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Its attack buttons are the same ones in the same places on a host's back and off it, waits and all; only what they ask of its body changes.</summary>
    [Test]
    public async Task BarStaysTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, _) = await Spawn(pair, wear: false);
        var worn = entities.System<WGProteanWornSystem>();
        var actions = entities.System<SharedActionsSystem>();
        var abilities = entities.GetComponent<WGProteanAbilitiesComponent>(mob);

        await server.WaitAssertion(() =>
        {
            var before = actions.GetActions(mob).Select(a => a.Id).ToArray();
            var own = abilities.ActionEntities.ToArray();
            Assert.That(own, Has.Length.EqualTo(6));
            Assert.That(before.Intersect(own), Is.EquivalentTo(own));

            var decoy = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
            entities.EventBus.RaiseLocalEvent(mob, decoy);
            Assert.That(decoy.Handled, "the double should walk off");
            Assert.That(decoy.Action.Comp.CheckCanInteract, "its own hands have to be free");

            Assert.That(worn.TryWear(mob, host), "the Protean wouldn't go on");
            Assert.That(own.All(a => actions.GetActions(mob).Any(b => b.Id == a)), "being put on shouldn't take an attack button away");
            var again = new WGProteanDecoyActionEvent { Performer = mob, Action = Action(entities, mob, "ActionWGProteanDecoy") };
            Assert.That(again.Action.Owner, Is.EqualTo(decoy.Action.Owner));
            Assert.That(again.Action.Comp.CheckCanInteract, Is.False, "in the harness it has no hands to free");
            entities.EventBus.RaiseLocalEvent(mob, again);
            Assert.That(again.Handled, Is.False, "being put on shouldn't reset the cooldown");

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(actions.GetActions(mob).Select(a => a.Id), Is.EquivalentTo(before), "coming off should leave the bar as it was");
            Assert.That(decoy.Action.Comp.CheckCanInteract);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With its host's plates out, a Protean keeps 20 mass back from its attacks; with them in, it doesn't.</summary>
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

            WGProteanShotActionEvent Spit() => Shoot(entities, mob, WGProteanShot.Steady, map.GridCoords.Offset(new Vector2(5.5f, 0.5f)));

            nanomass.SetMass(mob, 21f);
            Assert.That(Spit().Handled, Is.False, "a shot down to 19 would endanger the plates");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(21f).Within(0.01f), "a refused shot costs nothing");

            nanomass.SetMass(mob, 22f);
            Assert.That(Spit().Handled, "a shot down to 20 is fine");
            entities.GetComponent<WGProteanAbilitiesComponent>(mob).Ready.Clear();

            modSuit.RetractAll(suit);
            nanomass.SetMass(mob, 10f);
            Assert.That(Spit().Handled, "with the plates in only the cost matters");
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
        yield return new WGProteanShotActionEvent { Performer = mob, Target = at, Shot = WGProteanShot.Steady, Action = Action(entities, mob, "ActionWGProteanShot") };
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
